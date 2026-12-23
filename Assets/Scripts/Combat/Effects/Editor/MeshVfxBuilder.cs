using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat.Effects.EditorTools
{
    // Turns a kit mesh particle layer into one static mesh; FPS0/MeshVfx works out each copy's age, size and fade.
    public static class MeshVfxBuilder
    {
        private const string ShaderName = "FPS0/MeshVfx";
        // Burst interval of a one-shot, long enough to never repeat
        private const float Never = 1000000f;

        public static bool CanConvert(ParticleSystem ps)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            return ps.customData.enabled && ps.emission.enabled && r != null && r.renderMode == ParticleSystemRenderMode.Mesh
                && r.mesh != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Disolve_With_UV_r");
        }

        // Copies alive from the steady rate, and copies per burst
        public static void Counts(ParticleSystem ps, out int slots, out int bursts)
        {
            var em = ps.emission;
            slots = Mathf.RoundToInt(em.rateOverTime.constant * ps.main.startLifetime.constant);
            bursts = 0;
            for (int i = 0; i < em.burstCount; i++) bursts += Mathf.RoundToInt(em.GetBurst(i).count.constant);
        }

        public static void Convert(ParticleSystem ps, string meshPath, string matPath, string tag)
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null) { Debug.LogWarning(tag + "Shader " + ShaderName + " not found"); return; }
            var main = ps.main;
            var old = ps.GetComponent<ParticleSystemRenderer>();
            Counts(ps, out int slots, out int bursts);
            Rotation(main, out var tilt, out var turn);
            float drift = Drift(ps, tilt, tag);

            var aspect = Vector3.one;
            if (main.startSize3D)
            {
                float x = Mathf.Max(1e-4f, main.startSizeX.constant);
                aspect = new Vector3(1f, main.startSizeY.constant / x, main.startSizeZ.constant / x);
            }
            float life = main.startLifetime.constant;
            float reach = Range(main.startSize).y * 1.3f;
            var mesh = BuildMesh(old.mesh, slots, bursts, Matrix4x4.TRS(Vector3.zero, turn, aspect), reach, Mathf.Abs(drift) * life + 0.25f, meshPath, tag);
            var mat = BuildMaterial(shader, ps, old, slots, drift, matPath, tag);
            int order = old.sortingOrder;
            float shown = main.loop ? 0f : (main.startDelay.constant + life) / Mathf.Max(0.01f, main.simulationSpeed);

            var layer = ps.gameObject;
            Object.DestroyImmediate(ps);
            old = layer.GetComponent<ParticleSystemRenderer>();
            if (old != null) Object.DestroyImmediate(old);
            layer.transform.localRotation *= tilt;
            layer.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = layer.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            layer.AddComponent<MeshVfx>().life = shown;
        }

        // The shader spins copies about local Y: tilt points Y along the random axis, turn is the fixed rotation left for the mesh
        private static void Rotation(ParticleSystem.MainModule main, out Quaternion tilt, out Quaternion turn)
        {
            tilt = Quaternion.identity;
            turn = Quaternion.identity;
            if (!main.startRotation3D) return;
            float x = Degrees(main.startRotationX), y = Degrees(main.startRotationY), z = Degrees(main.startRotationZ);
            if (Varies(main.startRotationX) && !Varies(main.startRotationY))
            {
                tilt = Quaternion.FromToRotation(Vector3.up, Quaternion.Euler(0f, y, 0f) * Vector3.right);
                turn = Quaternion.Inverse(tilt) * Quaternion.Euler(0f, y, z);
            }
            else turn = Quaternion.Euler(x, 0f, z);
        }

        private static bool Varies(ParticleSystem.MinMaxCurve c) =>
            c.mode == ParticleSystemCurveMode.TwoConstants && !Mathf.Approximately(c.constantMin, c.constantMax);

        private static float Degrees(ParticleSystem.MinMaxCurve c)
        {
            var r = Range(c);
            return (r.x + r.y) * 0.5f * Mathf.Rad2Deg;
        }

        // Speed along the layer's Y after the tilt; particles without a shape fly along Z
        private static float Drift(ParticleSystem ps, Quaternion tilt, string tag)
        {
            float drift = ps.velocityOverLifetime.enabled ? ps.velocityOverLifetime.y.constant : 0f;
            float speed = ps.main.startSpeed.constant;
            if (Mathf.Approximately(speed, 0f)) return drift;
            float along = (Quaternion.Inverse(tilt) * Vector3.forward).y;
            if (Mathf.Abs(along) < 0.99f) Debug.LogWarning(tag + ps.name + " flies across its spin axis; its travel is lost");
            return drift + speed * along;
        }

        // Copies of a mesh in one, with each copy's index and burst flag in the second UV
        private static Mesh BuildMesh(Mesh src, int slots, int bursts, Matrix4x4 bake, float reach, float extra, string path, string tag)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var slotUvs = new List<Vector2>();
            var tris = new List<int>();
            var normalBake = bake.inverse.transpose;
            float radius = 0f;
            // Kit meshes are imported without read access
            using (var data = MeshUtility.AcquireReadOnlyMeshData(src))
            {
                var d = data[0];
                int n = d.vertexCount;
                using var pos = new NativeArray<Vector3>(n, Allocator.TempJob);
                using var nor = new NativeArray<Vector3>(n, Allocator.TempJob);
                using var uv = new NativeArray<Vector2>(n, Allocator.TempJob);
                d.GetVertices(pos);
                d.GetNormals(nor);
                d.GetUVs(0, uv);

                for (int c = 0; c < slots + bursts; c++)
                {
                    bool burst = c >= slots;
                    var slot = new Vector2(burst ? c - slots : c, burst ? 1f : 0f);
                    int first = verts.Count;
                    for (int i = 0; i < n; i++)
                    {
                        var p = bake.MultiplyPoint3x4(pos[i]);
                        radius = Mathf.Max(radius, p.magnitude);
                        verts.Add(p);
                        normals.Add(normalBake.MultiplyVector(nor[i]).normalized);
                        uvs.Add(uv[i]);
                        slotUvs.Add(slot);
                    }
                    for (int sub = 0; sub < d.subMeshCount; sub++)
                    {
                        using var idx = new NativeArray<int>(d.GetSubMesh(sub).indexCount, Allocator.TempJob);
                        d.GetIndices(idx, sub);
                        for (int i = 0; i < idx.Length; i++) tris.Add(first + idx[i]);
                    }
                }
            }

            mesh = new Mesh();
            if (verts.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, slotUvs);
            mesh.SetTriangles(tris, 0);
            // Room for the size range, wobble and drift
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (radius * reach + extra) * 2f);
            AssetDatabase.CreateAsset(mesh, path);
            Debug.Log(tag + "Created " + path + " (" + verts.Count + " vertices)");
            return mesh;
        }

        // The kit material's look with the particle system's timing
        private static Material BuildMaterial(Shader shader, ParticleSystem ps, ParticleSystemRenderer r, int slots, float drift, string path, string tag)
        {
            var src = r.sharedMaterial;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(shader);

            // The kit shader with a wobble mask also colours by the dissolve source and samples the wobble by mesh UV
            bool masked = src.HasProperty("_Vertex_Offset_Mask");
            bool byTexture = src.GetFloat("_Disolve_Mask") < 0.5f;
            CopyTexture(src, "_Mask_1", m, "_Mask1");
            CopyTexture(src, "_Mask_2", m, "_Mask2");
            CopyTexture(src, "_Disolve_Texture", m, "_DissolveTex");
            CopyTexture(src, "_Vertex_Offset_Tex", m, "_WobbleTex");
            m.SetVector("_Mask1Remap", src.GetVector("_Mask1_Remap"));
            m.SetVector("_Mask2Remap", src.GetVector("_Mask2_Remap"));
            m.SetVector("_Mask1Move", Move(src, "_Mask1_Scroll", "_Mask_1_Rotate"));
            m.SetVector("_Mask2Move", Move(src, "_Mask2_Scroll", "_Mask_2_Rotate"));
            m.SetVector("_DissolveMove", Move(src, "_Disolve_Scroll", "_Disolve_Rotate"));
            m.SetFloat("_DissolveByTexture", byTexture ? 1f : 0f);
            m.SetFloat("_ColorByTexture", masked && byTexture ? 1f : 0f);
            m.SetFloat("_DissolveSmooth", src.GetFloat("_DisolveSmooth"));
            m.SetFloat("_ColorOffset", src.GetFloat("_Initial_Color_Offset"));
            m.SetFloat("_ColorSmooth", src.GetFloat("_Color_Smooth"));
            m.SetFloat("_AlphaBoost", src.GetFloat("_AlphaBoost"));
            m.SetFloat("_CustomIsHigh", src.GetFloat("_SwitchColors"));
            var remap = src.GetVector("_Fresnel_Remap");
            m.SetVector("_Fresnel", new Vector4(remap.x, remap.y, src.GetFloat("_Power"), src.GetFloat("_UseFresnel")));
            var wobble = src.GetVector("_Offset_Scroll");
            m.SetVector("_WobbleMove", new Vector4(wobble.x, wobble.y, masked ? 0f : 1f, 0f));
            m.SetFloat("_WobbleStrength", src.GetFloat("_Offset_Strength"));
            m.SetFloat("_Cull", src.GetFloat("_Cull"));

            var main = ps.main;
            var custom = ps.customData;
            const ParticleSystemCustomData one = ParticleSystemCustomData.Custom1;
            m.SetFloat("_Life", main.startLifetime.constant);
            m.SetFloat("_Rate", ps.emission.rateOverTime.constant);
            m.SetFloat("_Slots", slots);
            m.SetFloat("_Loop", main.loop ? main.duration : Never);
            m.SetFloat("_Speed", main.simulationSpeed);
            m.SetFloat("_Delay", main.startDelay.constant);
            m.SetVector("_SizeRange", Range(main.startSize));
            m.SetVector("_SizeCurve", ps.sizeOverLifetime.enabled ? Curve(ps.sizeOverLifetime.size, tag) : new Vector4(1f, 0f, 1f, 0f));

            var start = main.startColor.color;
            if (src.GetFloat("_UseParticleSystemColor") > 0.5f)
            {
                m.SetVector("_ParticleColor", start);
                m.SetFloat("_ParticleBoost", custom.GetVector(one, 3).constant);
                m.SetVector("_CustomColor", custom.GetColor(ParticleSystemCustomData.Custom2).color);
                m.SetFloat("_ConvertCustom", 0f);
            }
            else
            {
                // Coloured by the material; property blocks convert these to linear
                Vector4 near = src.GetVector("_Color_1");
                near.w = start.a;
                m.SetVector("_ParticleColor", near);
                m.SetFloat("_ParticleBoost", 1f);
                m.SetVector("_CustomColor", src.GetVector("_Color_2"));
                m.SetFloat("_ConvertCustom", 1f);
            }

            float dissolve = src.GetFloat("_Disolve");
            m.SetVector("_DissolveCurve", src.GetFloat("_Disolve_With_UV_r") > 0.5f ? Curve(custom.GetVector(one, 0), tag) : new Vector4(dissolve, 0f, dissolve, 0f));
            m.SetVector("_OffsetRange", src.GetFloat("_Disolve_Offset_with_UV_g") > 0.5f ? Range(custom.GetVector(one, 1)) : Vector4.zero);
            var fade = ps.colorOverLifetime;
            var keys = fade.enabled ? fade.color.gradient.alphaKeys : null;
            m.SetFloat("_FadePeak", keys != null && keys.Length == 3 ? keys[1].time : 0f);
            var spin = ps.rotationOverLifetime.enabled ? Range(ps.rotationOverLifetime.y) : Vector4.zero;
            m.SetFloat("_Spin", spin.x);
            m.SetFloat("_SpinVary", spin.y - spin.x);
            m.SetFloat("_Drift", drift);
            var limit = ps.limitVelocityOverLifetime;
            m.SetFloat("_Drag", limit.enabled && limit.multiplyDragByParticleVelocity ? limit.drag.constant : 0f);
            m.SetFloat("_OldestOnTop", r.sortMode == ParticleSystemSortMode.OldestInFront ? 1f : 0f);

            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            Debug.Log(tag + (created ? "Created " : "Updated ") + path);
            return m;
        }

        private static void CopyTexture(Material src, string from, Material m, string to)
        {
            m.SetTexture(to, src.GetTexture(from));
            m.SetTextureScale(to, src.GetTextureScale(from));
            m.SetTextureOffset(to, src.GetTextureOffset(from));
        }

        // Scroll in xy, half turns in z
        private static Vector4 Move(Material src, string scroll, string rotate)
        {
            var v = src.GetVector(scroll);
            return new Vector4(v.x, v.y, src.GetFloat(rotate) / 180f, 0f);
        }

        private static Vector4 Range(ParticleSystem.MinMaxCurve c) =>
            c.mode == ParticleSystemCurveMode.TwoConstants ? new Vector4(c.constantMin, c.constantMax) : new Vector4(c.constant, c.constant);

        // Two-key curve as start value and slope, end value and slope
        private static Vector4 Curve(ParticleSystem.MinMaxCurve c, string tag)
        {
            if (c.mode != ParticleSystemCurveMode.Curve) return new Vector4(c.constant, 0f, c.constant, 0f);
            var k = c.curve.keys;
            if (k.Length != 2) Debug.LogWarning(tag + "Curve with " + k.Length + " keys; only the first and last are used");
            var a = k[0];
            var b = k[k.Length - 1];
            return new Vector4(a.value, a.outTangent, b.value, b.inTangent) * c.curveMultiplier;
        }
    }
}
