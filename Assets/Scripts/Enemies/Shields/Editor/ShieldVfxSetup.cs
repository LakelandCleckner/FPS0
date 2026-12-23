using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Combat.Core;

namespace Combat.Enemies.EditorTools
{
    // Shield shells and hits from the PixPlays shields, URP materials, Shock/Ballistic shields and shield layers. Safe to run again.
    public static class ShieldVfxSetup
    {
        private const int Version = 3;
        private const string RimShader = "FPS0/ShieldRim";
        private const string BubbleShader = "FPS0/ShieldBubble";
        private const string PixDir = "Assets/Imports/Kits/PixPlays/ElementalShields/";
        private const string SpikePath = "Assets/Imports/Kits/PixPlays/Components/Meshes/Objects/spike_mesh.prefab";
        private const string OutDir = "Assets/Prefabs/VFX/Shields";
        private const string MatDir = "Assets/Art/VFX/Shields";
        // Meshes made from kit meshes stay in the private kits repo
        private const string MeshDir = "Assets/Imports/Kits/FPS0/EffectMeshes";
        private const string ModDir = "Assets/GameData/Enemies/Modifiers";
        private const string Tag = "[ShieldVfxSetup] ";

        private class Base
        {
            public string Name, Shell, Hit;
            public bool Uniform, Crystal, Rim, IceHit;
            public bool Bubble;   // particle bubble layers rebuilt as meshes
            public float PartSize = 1f;
            public Color RimColor;
        }

        private const string EarthShell = "EarthShield/Version_BuiltIn/EarthShield.prefab";
        private const string EarthHit = "EarthShield/Version_BuiltIn/EarthShieldHit.prefab";

        private static readonly Base Earth = new Base { Name = "Earth", Shell = EarthShell, Hit = EarthHit, Uniform = true, PartSize = 0.5f, Rim = true, RimColor = new Color(1.4f, 0.85f, 0.35f, 1f) };
        private static readonly Base Ice = new Base { Name = "Ice", Shell = EarthShell, Hit = EarthHit, Uniform = true, Crystal = true, IceHit = true, PartSize = 0.1f, Rim = true, RimColor = new Color(0.75f, 1.2f, 1.5f, 1f) };
        private static readonly Base Fire = new Base { Name = "Fire", Shell = "FireShield/Version_BuiltIn/FireShield.prefab", Hit = "FireShield/Version_BuiltIn/FireShieldHit.prefab", Bubble = true };
        private static readonly Base Water = new Base { Name = "Water", Shell = "WaterShield/Version_BuiltIn/WaterShield.prefab", Hit = "WaterShield/Version_BuiltIn/WaterShieldlHit.prefab" };
        private static readonly Base Wind = new Base { Name = "Wind", Shell = "WindShield/Version_BuiltIn/WindShield.prefab", Hit = "WindShield/Version_BuiltIn/WindShieldHit.prefab", Bubble = true };

        private class Entry
        {
            public string ElementId, Label, ShieldAsset;
            public Base Base;
            public bool Tint, Colorize;
            public Base Replaces;   // an older default this entry takes over from
        }

        private static readonly Entry[] Entries =
        {
            new Entry { ElementId = "physical", Label = "Ballistic", ShieldAsset = "BallisticShield", Base = Earth, Tint = false },
            new Entry { ElementId = "fire", Label = "Fire", ShieldAsset = "FireShield", Base = Fire, Tint = true },
            new Entry { ElementId = "ice", Label = "Frost", ShieldAsset = "IceShield", Base = Ice, Tint = true, Replaces = Water },
            new Entry { ElementId = "poison", Label = "Toxic", ShieldAsset = "PoisonShield", Base = Water, Tint = true },
            new Entry { ElementId = "lightning", Label = "Shock", ShieldAsset = "ShockShield", Base = Wind, Tint = true, Colorize = true },
        };

        [MenuItem("FPS0/Art/Build Shield VFX", priority = 522)]
        public static void Run()
        {
            Folder(OutDir);
            Folder(MatDir);
            Folder(MeshDir);
            var types = DamageTypes();
            var shells = new Dictionary<Base, GameObject>();
            var hits = new Dictionary<Base, GameObject>();

            foreach (var e in Entries)
            {
                if (!shells.ContainsKey(e.Base)) shells[e.Base] = Build(e.Base, true);
                if (!hits.ContainsKey(e.Base)) hits[e.Base] = Build(e.Base, false);

                types.TryGetValue(e.ElementId, out var element);
                if (element == null) { Debug.LogWarning(Tag + "No damage type with id '" + e.ElementId + "'"); continue; }

                var shield = ShieldAsset(e, element);
                if (shield == null) continue;
                Wire(shield, e, shells[e.Base], hits[e.Base]);
                ShieldLayer(e, shield);
            }

            AssetDatabase.SaveAssets();
            Debug.Log(Tag + "Done.");
        }

        // ------------------------------------------------------------------ prefabs

        private static string OutPath(Base b, bool shell) => OutDir + "/" + (shell ? "ShieldShell_" : "ShieldHit_") + b.Name + ".prefab";

        // New copy of a PixPlays prefab, or an upgrade of one built earlier.
        private static GameObject Build(Base b, bool shell)
        {
            if (!shell && b.IceHit) return IceHit(OutPath(b, false));
            string outPath = OutPath(b, shell);
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(outPath);
            if (existing != null)
            {
                var info = existing.GetComponent<ShieldShell>();
                bool stale = shell ? info == null || info.setupVersion < Version : HasBuiltIn(existing);
                bool bubbles = shell && b.Bubble && HasBubbleLayers(existing);
                if (!stale && !bubbles) return existing;
                var root = PrefabUtility.LoadPrefabContents(outPath);
                if (stale) Finish(root, b, shell);
                if (bubbles) Bubbles(root);
                PrefabUtility.SaveAsPrefabAsset(root, outPath);
                PrefabUtility.UnloadPrefabContents(root);
                Debug.Log(Tag + "Updated " + outPath);
                return AssetDatabase.LoadAssetAtPath<GameObject>(outPath);
            }

            string src = PixDir + (shell ? b.Shell : b.Hit);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(src);
            if (prefab == null) { Debug.LogWarning(Tag + "Missing " + src); return null; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            int slash = outPath.LastIndexOf('/') + 1;
            go.name = outPath.Substring(slash, outPath.Length - slash - ".prefab".Length);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;

            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && mb.GetType().Namespace != null && mb.GetType().Namespace.StartsWith("PixPlays")) Object.DestroyImmediate(mb);
            foreach (var j in go.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(j);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            Finish(go, b, shell);
            if (shell && b.Bubble) Bubbles(go);
            var saved = PrefabUtility.SaveAsPrefabAsset(go, outPath);
            Object.DestroyImmediate(go);
            Debug.Log(Tag + "Created " + outPath);
            return saved;
        }

        private static void Finish(GameObject go, Base b, bool shell)
        {
            ConvertMaterials(go);
            if (!shell) return;

            // The shell's own spawn animation scales and dissolves it, which fights the fade-in.
            foreach (var a in go.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(a);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.loop = true;
            }

            var parts = new List<Transform>();
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("shard")) { t.gameObject.SetActive(true); parts.Add(t); }
            if (b.Crystal) Crystalize(parts);

            var info = go.GetComponent<ShieldShell>();
            bool fresh = info == null || info.setupVersion < 2;
            if (info == null) info = go.AddComponent<ShieldShell>();
            if (parts.Count > 0) MeasureOrbit(parts, info);
            // A converted bubble keeps the size measured from its particles
            else if (go.GetComponentInChildren<ShieldBubble>(true) == null) Measure(go, info);
            info.uniformFit = b.Uniform;
            info.fixedParts = parts.ToArray();
            if (fresh) info.partSize = b.PartSize;
            if (b.Rim) AddRim(go, info, b);
            info.outer = Find(go.transform, "RotationOuter");
            info.inner = Find(go.transform, "RotationInner");
            info.setupVersion = Version;
        }

        // Size and height from the shell's meshes when it has any, else from its bubble emitters; always centred horizontally.
        private static void Measure(GameObject go, ShieldShell info)
        {
            bool any = false;
            Bounds b = default;
            void Add(Bounds x) { if (!any) { b = x; any = true; } else b.Encapsulate(x); }

            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                if (!IsGround(r.transform)) Add(r.bounds);

            if (!any)
            {
                var systems = new List<ParticleSystem>();
                foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                    if (!IsGround(ps.transform) && (ps.name.Contains("Side") || ps.name.Contains("Shield"))) systems.Add(ps);
                if (systems.Count == 0)
                    foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                        if (!IsGround(ps.transform)) systems.Add(ps);

                foreach (var ps in systems)
                {
                    var tr = ps.transform;
                    float scale = Mathf.Max(tr.lossyScale.x, tr.lossyScale.y, tr.lossyScale.z);
                    float size = ps.main.startSize.constantMax;
                    var pr = ps.GetComponent<ParticleSystemRenderer>();
                    float r = pr != null && pr.renderMode == ParticleSystemRenderMode.Mesh && pr.mesh != null
                        ? pr.mesh.bounds.extents.magnitude / 1.732f * size * scale
                        : size * 0.5f * scale;
                    var shape = ps.shape;
                    if (shape.enabled) r = Mathf.Max(r, shape.radius * scale);
                    Add(new Bounds(tr.position, Vector3.one * r * 2f));
                }
            }

            if (!any) { info.baseRadius = 1f; info.centerOffset = Vector3.zero; return; }
            info.centerOffset = new Vector3(0f, b.center.y, 0f);
            info.baseRadius = Mathf.Max(0.05f, Mathf.Max(b.extents.x, b.extents.y, b.extents.z));
            Debug.Log(Tag + go.name + ": radius " + info.baseRadius.ToString("F2") + ", height " + b.center.y.ToString("F2") + " (tune on ShieldShell)");
        }

        // Rim-glow sphere at the shell centre, sized to the shell.
        private static void AddRim(GameObject go, ShieldShell info, Base b)
        {
            var t = Find(go.transform, "Rim");
            if (t == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(tmp);
                t = new GameObject("Rim").transform;
                t.SetParent(go.transform, false);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = t.gameObject.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            var mr = t.GetComponent<MeshRenderer>();
            mr.sharedMaterial = RimMaterial(b);
            t.localPosition = info.centerOffset;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * info.baseRadius * 2f;
            info.rim = mr;
        }

        private static Material RimMaterial(Base b)
        {
            string path = MatDir + "/ShieldRim_" + b.Name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var shader = Shader.Find(RimShader);
            if (shader == null) { Debug.LogWarning(Tag + "Shader " + RimShader + " not found"); return null; }
            m = new Material(shader);
            m.SetColor("_Color", b.RimColor);
            AssetDatabase.CreateAsset(m, path);
            Debug.Log(Tag + "Created " + path);
            return m;
        }

        // Orbit shells: radius from where the parts sit, not their size, so big meshes don't inflate it.
        private static void MeasureOrbit(List<Transform> parts, ShieldShell info)
        {
            float y = 0f;
            foreach (var t in parts) y += t.position.y;
            y /= parts.Count;
            var centre = new Vector3(0f, y, 0f);
            float r = 0f;
            foreach (var t in parts) r = Mathf.Max(r, Vector3.Distance(t.position, centre));
            info.centerOffset = centre;
            info.baseRadius = Mathf.Max(0.05f, r + 0.15f);
            Debug.Log(Tag + info.name + ": orbit radius " + info.baseRadius.ToString("F2") + ", height " + y.ToString("F2") + " (tune on ShieldShell)");
        }

        private static bool IsGround(Transform t) => t.name.Contains("Ground");

        private static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        // Ice hit of our own: spike shards and a frosty puff. Rebuilds an old rock copy in place, keeping its GUID and references.
        private static GameObject IceHit(string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null && Find(existing.transform, "IceShards") != null) return existing;

            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            var shardsGo = new GameObject("IceShards");
            shardsGo.transform.SetParent(root.transform, false);
            var shards = HitBurst(shardsGo, IceMaterial(), 8);
            var main = shards.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.gravityModifier = 1f;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var sol = shards.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0f)));
            var spikeGo = AssetDatabase.LoadAssetAtPath<GameObject>(SpikePath);
            var spike = spikeGo != null ? spikeGo.GetComponentInChildren<MeshFilter>()?.sharedMesh : null;
            if (spike != null)
            {
                var r = shards.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = spike;
            }

            var frostGo = new GameObject("Frost");
            frostGo.transform.SetParent(root.transform, false);
            var mist = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/VFX/Status/Particle_Mist.mat");
            var frost = HitBurst(frostGo, mist, 6);
            main = frost.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startColor = new Color(0.8f, 0.95f, 1f, 0.5f);
            var col = frost.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            sol = frost.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 1.8f));

            var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            Debug.Log(Tag + (existing != null ? "Rebuilt " : "Created ") + path);
            return saved;
        }

        // One-shot burst in a cone off the surface; sizes are authored for the default 0.5 hit scale.
        private static ParticleSystem HitBurst(GameObject go, Material mat, int count)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.playOnAwake = true;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.05f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        // Rocks become ice spikes pointing out from the centre.
        private static void Crystalize(List<Transform> parts)
        {
            var spikeGo = AssetDatabase.LoadAssetAtPath<GameObject>(SpikePath);
            var spike = spikeGo != null ? spikeGo.GetComponentInChildren<MeshFilter>()?.sharedMesh : null;
            if (spike == null) { Debug.LogWarning(Tag + "No spike mesh at " + SpikePath + "; ice keeps the rock shapes."); }
            var mat = IceMaterial();

            Vector3 axis = Vector3.up;
            if (spike != null)
            {
                var e = spike.bounds.extents;
                axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.z >= e.y ? Vector3.forward : Vector3.up;
            }

            foreach (var t in parts)
            {
                var mf = t.GetComponent<MeshFilter>();
                var mr = t.GetComponent<MeshRenderer>();
                if (mf != null && spike != null) mf.sharedMesh = spike;
                if (mr != null) mr.sharedMaterial = mat;
                Vector3 dir = t.localPosition.sqrMagnitude > 1e-6f ? t.localPosition.normalized : Vector3.up;
                t.localRotation = Quaternion.FromToRotation(axis, dir);
            }
        }

        private static Material IceMaterial()
        {
            string path = MatDir + "/IceCrystal.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;

            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Set(m, "_Surface", 1f);
            Set(m, "_Blend", 0f);
            Set(m, "_SrcBlend", (float)BlendMode.SrcAlpha);
            Set(m, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            Set(m, "_ZWrite", 1f);
            Set(m, "_Smoothness", 0.95f);
            Set(m, "_Metallic", 0.1f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", new Color(0.72f, 0.9f, 1f, 0.6f));
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(0.15f, 0.45f, 0.7f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            AssetDatabase.CreateAsset(m, path);
            Debug.Log(Tag + "Created " + path);
            return m;
        }

        // ------------------------------------------------------------------ bubbles

        private static bool IsBubbleLayer(ParticleSystem ps)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            return ps.customData.enabled && r != null && r.renderMode == ParticleSystemRenderMode.Mesh && r.mesh != null
                && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Disolve_With_UV_r");
        }

        private static bool HasBubbleLayers(GameObject go)
        {
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                if (IsBubbleLayer(ps)) return true;
            return false;
        }

        // Mesh particle layers become one static mesh each; the shader works out every copy's age, size and fade.
        private static void Bubbles(GameObject go)
        {
            var shader = Shader.Find(BubbleShader);
            if (shader == null) { Debug.LogWarning(Tag + "Shader " + BubbleShader + " not found"); return; }
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!IsBubbleLayer(ps)) continue;
                var main = ps.main;
                var old = ps.GetComponent<ParticleSystemRenderer>();
                int slots = Mathf.Max(1, Mathf.RoundToInt(ps.emission.rateOverTime.constant * main.startLifetime.constant));
                int bursts = 0;
                for (int i = 0; i < ps.emission.burstCount; i++) bursts += Mathf.RoundToInt(ps.emission.GetBurst(i).count.constant);
                var mesh = BubbleMesh(old.mesh, slots, bursts);
                var mat = BubbleMaterial(shader, ps, old, slots);
                int order = old.sortingOrder;

                var layer = ps.gameObject;
                Object.DestroyImmediate(ps);
                old = layer.GetComponent<ParticleSystemRenderer>();
                if (old != null) Object.DestroyImmediate(old);
                layer.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = layer.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.sortingOrder = order;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                layer.AddComponent<ShieldBubble>();
            }
        }

        // Copies of a mesh in one, with each copy's index and burst flag in the second UV.
        private static Mesh BubbleMesh(Mesh src, int slots, int bursts)
        {
            string file = AssetDatabase.GetAssetPath(src);
            string name = file.StartsWith("Assets/") ? System.IO.Path.GetFileNameWithoutExtension(file) : src.name;
            string path = MeshDir + "/ShieldBubble_" + name + "_" + slots + "_" + bursts + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var slotUvs = new List<Vector2>();
            var tris = new List<int>();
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
                for (int i = 0; i < n; i++) radius = Mathf.Max(radius, pos[i].magnitude);

                for (int c = 0; c < slots + bursts; c++)
                {
                    bool burst = c >= slots;
                    var slot = new Vector2(burst ? c - slots : c, burst ? 1f : 0f);
                    int first = verts.Count;
                    for (int i = 0; i < n; i++)
                    {
                        verts.Add(pos[i]);
                        normals.Add(nor[i]);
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
            // Room for the wobble, size range and drift
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (radius * 1.3f + 0.25f) * 2f);
            AssetDatabase.CreateAsset(mesh, path);
            Debug.Log(Tag + "Created " + path + " (" + verts.Count + " vertices)");
            return mesh;
        }

        // Bubble material with the kit material's look and the particle system's timing.
        private static Material BubbleMaterial(Shader shader, ParticleSystem ps, ParticleSystemRenderer r, int slots)
        {
            var src = r.sharedMaterial;
            string path = MatDir + "/ShieldBubble_" + src.name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(shader);

            CopyTexture(src, "_Mask_1", m, "_Mask1");
            CopyTexture(src, "_Mask_2", m, "_Mask2");
            CopyTexture(src, "_Disolve_Texture", m, "_DissolveTex");
            CopyTexture(src, "_Vertex_Offset_Tex", m, "_WobbleTex");
            m.SetVector("_Mask1Remap", src.GetVector("_Mask1_Remap"));
            m.SetVector("_Mask2Remap", src.GetVector("_Mask2_Remap"));
            m.SetVector("_Mask1Move", Move(src, "_Mask1_Scroll", "_Mask_1_Rotate"));
            m.SetVector("_Mask2Move", Move(src, "_Mask2_Scroll", "_Mask_2_Rotate"));
            m.SetVector("_DissolveMove", Move(src, "_Disolve_Scroll", "_Disolve_Rotate"));
            m.SetFloat("_DissolveByTexture", src.GetFloat("_Disolve_Mask") > 0.5f ? 0f : 1f);
            m.SetFloat("_DissolveSmooth", src.GetFloat("_DisolveSmooth"));
            m.SetFloat("_ColorOffset", src.GetFloat("_Initial_Color_Offset"));
            m.SetFloat("_ColorSmooth", src.GetFloat("_Color_Smooth"));
            m.SetFloat("_AlphaBoost", src.GetFloat("_AlphaBoost"));
            m.SetFloat("_CustomIsHigh", src.GetFloat("_SwitchColors"));
            var remap = src.GetVector("_Fresnel_Remap");
            m.SetVector("_Fresnel", new Vector4(remap.x, remap.y, src.GetFloat("_Power"), src.GetFloat("_UseFresnel")));
            var wobble = src.GetVector("_Offset_Scroll");
            // Only the kit shader with a wobble mask samples the wobble by mesh UV
            m.SetVector("_WobbleMove", new Vector4(wobble.x, wobble.y, src.HasProperty("_Vertex_Offset_Mask") ? 0f : 1f, 0f));
            m.SetFloat("_WobbleStrength", src.GetFloat("_Offset_Strength"));
            m.SetFloat("_Cull", src.GetFloat("_Cull"));

            var main = ps.main;
            var custom = ps.customData;
            const ParticleSystemCustomData one = ParticleSystemCustomData.Custom1;
            m.SetFloat("_Life", main.startLifetime.constant);
            m.SetFloat("_Rate", ps.emission.rateOverTime.constant);
            m.SetFloat("_Slots", slots);
            m.SetFloat("_Loop", main.duration);
            m.SetFloat("_Speed", main.simulationSpeed);
            m.SetVector("_SizeRange", Range(main.startSize));
            m.SetVector("_SizeCurve", ps.sizeOverLifetime.enabled ? Curve(ps.sizeOverLifetime.size) : new Vector4(1f, 0f, 1f, 0f));
            m.SetVector("_ParticleColor", main.startColor.color);
            m.SetFloat("_ParticleBoost", custom.GetVector(one, 3).constant);
            m.SetVector("_CustomColor", custom.GetColor(ParticleSystemCustomData.Custom2).color);
            float dissolve = src.GetFloat("_Disolve");
            m.SetVector("_DissolveCurve", src.GetFloat("_Disolve_With_UV_r") > 0.5f ? Curve(custom.GetVector(one, 0)) : new Vector4(dissolve, 0f, dissolve, 0f));
            m.SetVector("_OffsetRange", src.GetFloat("_Disolve_Offset_with_UV_g") > 0.5f ? Range(custom.GetVector(one, 1)) : Vector4.zero);
            var fade = ps.colorOverLifetime;
            var keys = fade.enabled ? fade.color.gradient.alphaKeys : null;
            m.SetFloat("_FadePeak", keys != null && keys.Length == 3 ? keys[1].time : 0f);
            m.SetFloat("_Spin", ps.rotationOverLifetime.enabled ? ps.rotationOverLifetime.y.constant : 0f);
            m.SetFloat("_Drift", ps.velocityOverLifetime.enabled ? ps.velocityOverLifetime.y.constant : 0f);
            m.SetFloat("_OldestOnTop", r.sortMode == ParticleSystemSortMode.OldestInFront ? 1f : 0f);

            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            Debug.Log(Tag + (created ? "Created " : "Updated ") + path);
            return m;
        }

        private static void CopyTexture(Material src, string from, Material m, string to)
        {
            m.SetTexture(to, src.GetTexture(from));
            m.SetTextureScale(to, src.GetTextureScale(from));
            m.SetTextureOffset(to, src.GetTextureOffset(from));
        }

        // Scroll in xy, half turn in z
        private static Vector4 Move(Material src, string scroll, string rotate)
        {
            var v = src.GetVector(scroll);
            return new Vector4(v.x, v.y, Mathf.Approximately(src.GetFloat(rotate), 180f) ? 1f : 0f, 0f);
        }

        private static Vector4 Range(ParticleSystem.MinMaxCurve c) =>
            c.mode == ParticleSystemCurveMode.TwoConstants ? new Vector4(c.constantMin, c.constantMax) : new Vector4(c.constant, c.constant);

        // Two-key curve as start value and slope, end value and slope
        private static Vector4 Curve(ParticleSystem.MinMaxCurve c)
        {
            if (c.mode != ParticleSystemCurveMode.Curve) return new Vector4(c.constant, 0f, c.constant, 0f);
            var k = c.curve.keys;
            if (k.Length != 2) Debug.LogWarning(Tag + "Bubble curve with " + k.Length + " keys; only the first and last are used");
            var a = k[0];
            var b = k[k.Length - 1];
            return new Vector4(a.value, a.outTangent, b.value, b.inTangent) * c.curveMultiplier;
        }

        // ------------------------------------------------------------------ materials

        private static bool NeedsUrp(Material m)
        {
            if (m == null) return false;
            var sh = m.shader;
            if (sh == null || !sh.isSupported) return true;
            string n = sh.name;
            return n == "Standard" || n.StartsWith("Standard (") || n.StartsWith("Legacy Shaders/") || n == "Hidden/InternalErrorShader"
                || n.StartsWith("Particles/") || n.StartsWith("Mobile/");
        }

        private static bool HasBuiltIn(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (NeedsUrp(m)) return true;
            return false;
        }

        private static void ConvertMaterials(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!NeedsUrp(mats[i])) continue;
                    mats[i] = UrpCopy(mats[i], r is ParticleSystemRenderer);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        // URP copy with the texture, colour, normal map and smoothness carried over.
        private static Material UrpCopy(Material src, bool particle)
        {
            string path = MatDir + "/" + src.name + "_URP.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;

            m = new Material(Shader.Find(particle ? "Universal Render Pipeline/Particles/Unlit" : "Universal Render Pipeline/Lit"));
            if (src.HasProperty("_MainTex") && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
            if (src.HasProperty("_Color") && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", src.GetColor("_Color"));
            if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
                m.EnableKeyword("_NORMALMAP");
            }
            if (src.HasProperty("_Glossiness")) Set(m, "_Smoothness", src.GetFloat("_Glossiness"));
            if (src.HasProperty("_Metallic")) Set(m, "_Metallic", src.GetFloat("_Metallic"));
            AssetDatabase.CreateAsset(m, path);
            Debug.Log(Tag + "URP copy " + path);
            return m;
        }

        // ------------------------------------------------------------------ data

        private static Dictionary<string, DamageTypeSO> DamageTypes()
        {
            var map = new Dictionary<string, DamageTypeSO>();
            foreach (var guid in AssetDatabase.FindAssets("t:DamageTypeSO"))
            {
                var t = AssetDatabase.LoadAssetAtPath<DamageTypeSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (t != null && !string.IsNullOrEmpty(t.id)) map[t.id] = t;
            }
            return map;
        }

        // The element's shield, created from the Fire shield's numbers (no break effect) when missing.
        private static EnemyShieldSO ShieldAsset(Entry e, DamageTypeSO element)
        {
            string path = ModDir + "/" + e.ShieldAsset + ".asset";
            var so = AssetDatabase.LoadAssetAtPath<EnemyShieldSO>(path);
            if (so != null) return so;

            var template = AssetDatabase.LoadAssetAtPath<EnemyShieldSO>(ModDir + "/FireShield.asset");
            so = template != null ? Object.Instantiate(template) : ScriptableObject.CreateInstance<EnemyShieldSO>();
            so.element = element;
            so.breakEffect = null;
            so.shellVfx = null;
            so.hitVfx = null;
            AssetDatabase.CreateAsset(so, path);
            Debug.Log(Tag + "Created " + path);
            return so;
        }

        // Fills empty slots, and takes over slots still holding an older default.
        private static void Wire(EnemyShieldSO so, Entry e, GameObject shell, GameObject hit)
        {
            var oldShell = e.Replaces != null ? AssetDatabase.LoadAssetAtPath<GameObject>(OutPath(e.Replaces, true)) : null;
            var oldHit = e.Replaces != null ? AssetDatabase.LoadAssetAtPath<GameObject>(OutPath(e.Replaces, false)) : null;
            bool changed = false;
            if (shell != null && (so.shellVfx == null || (oldShell != null && so.shellVfx == oldShell)))
            {
                so.shellVfx = shell;
                so.tintVfx = e.Tint;
                so.colorizeVfx = e.Colorize;
                changed = true;
            }
            if (hit != null && (so.hitVfx == null || (oldHit != null && so.hitVfx == oldHit))) { so.hitVfx = hit; changed = true; }
            if (!changed) return;
            EditorUtility.SetDirty(so);
            Debug.Log(Tag + "VFX on " + so.name);
        }

        // A layer that only adds the shield: no look, behaviour, name or stats, so it fits on any enemy.
        private static void ShieldLayer(Entry e, EnemyShieldSO shield)
        {
            string path = ModDir + "/Shield_" + e.Label + ".asset";
            if (AssetDatabase.LoadAssetAtPath<EnemyModifierSO>(path) != null) return;
            var m = ScriptableObject.CreateInstance<EnemyModifierSO>();
            m.displayName = e.Label + " Shield";
            m.namePrefix = "";
            m.kind = EnemyModifierKind.Other;
            m.shield = shield;
            AssetDatabase.CreateAsset(m, path);
            Debug.Log(Tag + "Created " + path);
        }

        private static void Set(Material m, string prop, float v)
        {
            if (m.HasProperty(prop)) m.SetFloat(prop, v);
        }

        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            Folder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
