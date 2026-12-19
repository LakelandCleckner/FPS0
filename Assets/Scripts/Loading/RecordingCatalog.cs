using System.Collections.Generic;
using UnityEngine;
using Combat.Core;
using Combat.Enemies;
using Combat.Status;
using Combat.Weapons;

namespace Combat.Loading
{
    // Every enemy, preset, modifier, status, damage type and weapon in the project, for recording runs.
    // The editor fills it from the project; a pipeline state recording build carries a copy in Resources,
    // which exists only while that build is made.
    public class RecordingCatalog : ScriptableObject
    {
        public const string ResourcePath = "Warmup/RecordingCatalog";
        public const string AssetPath = "Assets/Resources/" + ResourcePath + ".asset";

        public List<EnemyArchetypeSO> archetypes = new List<EnemyArchetypeSO>();
        public List<EnemyVariantSO> variants = new List<EnemyVariantSO>();
        public List<EnemyModifierSO> modifiers = new List<EnemyModifierSO>();
        public List<StatusSO> statuses = new List<StatusSO>();
        public List<DamageTypeSO> damageTypes = new List<DamageTypeSO>();
        public List<WeaponSO> weapons = new List<WeaponSO>();

        // Editor: searched from the project. Builds: the copy a recording build carries (none in normal builds).
        public static RecordingCatalog Get()
        {
#if UNITY_EDITOR
            return FromProject();
#else
            return Resources.Load<RecordingCatalog>(ResourcePath);
#endif
        }

#if UNITY_EDITOR
        public static RecordingCatalog FromProject()
        {
            var c = CreateInstance<RecordingCatalog>();
            c.archetypes = LoadAll<EnemyArchetypeSO>();
            c.variants = LoadAll<EnemyVariantSO>();
            c.modifiers = LoadAll<EnemyModifierSO>();
            c.statuses = LoadAll<StatusSO>();
            c.damageTypes = LoadAll<DamageTypeSO>();
            c.weapons = LoadAll<WeaponSO>();
            return c;
        }

        private static List<T> LoadAll<T>() where T : Object
        {
            var list = new List<T>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null && !list.Contains(asset)) list.Add(asset);
            }
            return list;
        }
#endif
    }
}
