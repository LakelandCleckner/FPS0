using UnityEditor;
using UnityEngine;
using Combat.Core;

namespace Combat.Effects.EditorTools
{
    // Shock blast and hit effects from the PixPlays wind ones, with their mesh particle layers as static meshes. Safe to run again.
    public static class ShockVfxSetup
    {
        private const string Kit = "Assets/Imports/Kits/PixPlays/";
        private const string BlastSource = Kit + "ElementalBlastVFX/WindBlast/Version_BuiltIn/WindBlast.prefab";
        private const string HitSourcePath = Kit + "ElementalProjectiles/Windbullet/Version_BuiltIn/WindbulletHit/WindbulletHit.prefab";
        private const string OutDir = "Assets/Prefabs/VFX/Shock";
        private const string AssetDir = "Assets/Art/VFX/Shock";
        // Meshes made from kit meshes stay in the private kits repo
        private const string MeshDir = "Assets/Imports/Kits/FPS0/EffectMeshes";
        private const string TypePath = "Assets/Scripts/Combat/DamageTypes/Lightning.asset";
        private const string Tag = "[ShockVfxSetup] ";

        [MenuItem("FPS0/Art/Build Shock VFX", priority = 523)]
        public static void Run()
        {
            Folder(OutDir);
            Folder(AssetDir);
            Folder(MeshDir);
            var type = AssetDatabase.LoadAssetAtPath<DamageTypeSO>(TypePath);
            if (type == null) { Debug.LogWarning(Tag + "Missing " + TypePath); return; }

            var blast = Build(BlastSource, "ShockBlast");
            var hit = Build(HitSourcePath, "ShockHit");
            bool changed = false;
            // Only takes over from the kit effects, never from one picked by hand
            if (blast != null && Replaces(type.blastVfx, BlastSource)) { type.blastVfx = blast; changed = true; }
            if (hit != null && Replaces(type.hitVfx, HitSourcePath)) { type.hitVfx = hit; changed = true; }
            if (changed)
            {
                EditorUtility.SetDirty(type);
                Debug.Log(Tag + "Effects on " + type.name);
            }
            AssetDatabase.SaveAssets();
            Debug.Log(Tag + "Done.");
        }

        private static bool Replaces(GameObject current, string source) =>
            current == null || AssetDatabase.GetAssetPath(current) == source;

        private static GameObject Build(string source, string name)
        {
            string path = OutDir + "/" + name + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null) return existing;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (prefab == null) { Debug.LogWarning(Tag + "Missing " + source); return null; }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && mb.GetType().Namespace != null && mb.GetType().Namespace.StartsWith("PixPlays")) Object.DestroyImmediate(mb);

            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (MeshVfxBuilder.CanConvert(ps))
                {
                    string layer = "/" + name + "_" + ps.name;
                    MeshVfxBuilder.Convert(ps, MeshDir + layer + ".asset", AssetDir + layer + ".mat", Tag);
                }
                else if (!ps.emission.enabled) RemoveEmpty(ps);
            }

            var saved = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            Debug.Log(Tag + "Created " + path);
            return saved;
        }

        // Kit parents that only group the layers and never emit
        private static void RemoveEmpty(ParticleSystem ps)
        {
            var go = ps.gameObject;
            Object.DestroyImmediate(ps);
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (r != null) Object.DestroyImmediate(r);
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
