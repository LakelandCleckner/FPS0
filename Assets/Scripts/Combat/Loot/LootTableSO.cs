using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using Combat.Armor;
using Combat.Perks;
using Combat.Progression;
using Combat.Weapons;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Combat.Loot
{
    // What a source can drop, how often, and at which rarity.
    [CreateAssetMenu(fileName = "LootTable", menuName = "Combat/Loot/Loot Table")]
    public class LootTableSO : ScriptableObject
    {
        [Header("Drop")]
        [Tooltip("Chance per death that anything drops.")]
        [Range(0f, 1f)] public float dropChance = 0.3f;
        [Tooltip("Prefab spawned in the world for each drop.")]
        public ItemDrop dropPrefab;
        [Tooltip("What drops land on. Leave enemy and corpse layers out.")]
        public LayerMask groundMask = ~0;

        [Header("Type")]
        [Min(0)] public int weaponWeight = 1;
        [Min(0)] public int armorWeight = 1;

        [Header("Roll")]
        public RollMode rollMode = RollMode.Random;
        [Tooltip("Odds when the table has no rarity bands. Mythic drops a hand-made Mythic from the pools; other rarities never pick one.")]
        public RarityWeights rarity = RarityWeights.Default;
        [Tooltip("Tier drops roll for: item level from tier - 2 to tier, rarer drops toward the top. 0 = the current tier.")]
        [Min(0)] public int tier = 0;

        [Header("Rarity bands")]
        [Tooltip("Rarity bands by tier; they replace the weights above. Empty = the weights above at every tier.")]
        public LootProgressionSO progression;
        [Tooltip("Multiplier per rarity on the bands (0 = never drops from this table).")]
        public RarityScale bandScale = RarityScale.One;
        [Tooltip("Multiplier on the best rarity that can drop at the tier (reward chests). 1 = none.")]
        [Min(0f)] public float topRarityBoost = 1f;
        [Tooltip("Bands read this many tiers higher (reward chests). Item level stays at the tier.")]
        [Min(0)] public int gateTierBonus = 0;

        [Header("Pools")]
        [Tooltip("Empty in the editor = every weapon in the project.")]
        public List<WeaponSO> weapons = new List<WeaponSO>();
        [Tooltip("Empty in the editor = every armor piece in the project.")]
        public List<ArmorSO> armor = new List<ArmorSO>();

        private const float GroundProbe = 6f;
        private bool warnedNoMythic;

        private static readonly ProfilerMarker RollMarker = new ProfilerMarker("Combat.LootRoll");

        // Pools split by mythic, rebuilt when the table is edited or (in the editor) the project changes
        private static int poolVersion;
        private int resolvedAt = -1;
        private readonly List<WeaponSO> plainWeapons = new List<WeaponSO>();
        private readonly List<WeaponSO> mythicWeapons = new List<WeaponSO>();
        private readonly List<ArmorSO> plainArmor = new List<ArmorSO>();
        private readonly List<ArmorSO> mythicArmor = new List<ArmorSO>();

        private void OnValidate() => resolvedAt = -1;

        // Rolls and spawns one drop at the position. Null when nothing drops.
        public ItemDrop SpawnDrop(Vector3 position, bool ignoreChance = false)
        {
            using var _ = RollMarker.Auto();
            if (dropPrefab == null) { Debug.LogWarning($"[Loot] {name} has no drop prefab."); return null; }
            if (!ignoreChance && Random.value >= dropChance) return null;
            if (!Roll(out var weapon, out var piece)) return null;

            var drop = PickupPool.Get(dropPrefab, Ground(position), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            if (weapon != null) drop.Init(weapon);
            else drop.Init(piece);
            return drop;
        }

        // One rolled weapon or armor piece; false when both pools are empty.
        public bool Roll(out WeaponInstance weapon, out ArmorInstance piece)
        {
            weapon = null;
            piece = null;

            RefreshPools();
            int atTier = RollTier;
            var r = RollRarity(atTier);

            bool mythic = r == Rarity.Mythic;
            var w = mythic ? mythicWeapons : plainWeapons;
            var a = mythic ? mythicArmor : plainArmor;

            // No hand-made Mythic to give: the best unlocked rarity below it instead.
            if (mythic && w.Count == 0 && a.Count == 0)
            {
                if (!warnedNoMythic) { warnedNoMythic = true; Debug.LogWarning($"[Loot] {name} rolled Mythic but has no Mythic items; dropping the best rarity below it."); }
                r = MythicFallback(atTier);
                w = plainWeapons;
                a = plainArmor;
            }

            int ww = w.Count > 0 ? weaponWeight : 0;
            int aw = a.Count > 0 ? armorWeight : 0;
            if (ww + aw <= 0) return false;

            if (Random.Range(0, ww + aw) < ww)
                weapon = new WeaponInstance(w[Random.Range(0, w.Count)], rollMode, r, RollLevel(r));
            else
                piece = new ArmorInstance(a[Random.Range(0, a.Count)], rollMode, r, RollLevel(r));
            return true;
        }

        // The table's tier, else the current one.
        public int RollTier => tier > 0 ? tier : Tier.Current;

        // Tier the rarity bands read: the roll tier plus the chest bonus.
        public int GateTier(int atTier) => atTier + gateTierBonus;

        // Rarity for a drop at a tier, from the bands when the table has them.
        public Rarity RollRarity(int atTier)
            => progression != null ? progression.Roll(bandScale, GateTier(atTier), topRarityBoost) : rarity.Roll();

        // What a Mythic roll drops when the pools have no Mythic items.
        public Rarity MythicFallback(int atTier)
            => progression != null ? progression.HighestUnlocked(GateTier(atTier), Rarity.Legendary) : Rarity.Legendary;

        // Resolves the pools ahead of the first roll, so an empty table's project scan happens at scene start.
        public void WarmPools() => RefreshPools();

        public bool HasMythicItems()
        {
            RefreshPools();
            return mythicWeapons.Count > 0 || mythicArmor.Count > 0;
        }

        // Drop odds per rarity at a tier (0 to 1), Common to Mythic.
        public void Odds(int atTier, float[] into)
        {
            if (progression != null) { progression.Odds(bandScale, GateTier(atTier), into, topRarityBoost); return; }
            float total = rarity.common + rarity.uncommon + rarity.rare + rarity.legendary + rarity.mythic;
            into[0] = rarity.common; into[1] = rarity.uncommon; into[2] = rarity.rare; into[3] = rarity.legendary; into[4] = rarity.mythic;
            for (int i = 0; i < into.Length; i++) into[i] = total > 0f ? into[i] / total : 0f;
            if (total <= 0f) into[0] = 1f;
        }

        // Levels below the tier: Common and Uncommon roll evenly, Rare takes the better of two, Legendary and up are at the tier.
        public int RollLevel(Rarity r) => RollLevel(r, RollTier);

        // Same roll at a given tier, for tools that simulate drops.
        public int RollLevel(Rarity r, int atTier)
        {
            int below = Random.Range(0, LevelBand + 1);
            if (r == Rarity.Rare) below = Mathf.Min(below, Random.Range(0, LevelBand + 1));
            else if (r > Rarity.Rare) below = 0;
            return ItemScaling.Clamp(atTier - below);
        }

        // Item levels a drop can roll below its tier.
        public const int LevelBand = 2;

        private Vector3 Ground(Vector3 p)
        {
            var origin = p + Vector3.up * 1f;
            return Physics.Raycast(origin, Vector3.down, out var hit, GroundProbe, groundMask, QueryTriggerInteraction.Ignore)
                ? hit.point : p;
        }

        private void RefreshPools()
        {
            if (resolvedAt == poolVersion) return;
            resolvedAt = poolVersion;
            plainWeapons.Clear();
            mythicWeapons.Clear();
            plainArmor.Clear();
            mythicArmor.Clear();
            foreach (var d in Resolve(weapons)) (d.mythic ? mythicWeapons : plainWeapons).Add(d);
            foreach (var d in Resolve(armor)) (d.mythic ? mythicArmor : plainArmor).Add(d);
        }

        private static List<T> Resolve<T>(List<T> pool) where T : ScriptableObject
        {
            var list = new List<T>();
            foreach (var x in pool) if (x != null) list.Add(x);
#if UNITY_EDITOR
            if (list.Count == 0) list = FindAll<T>();
#endif
            return list;
        }

#if UNITY_EDITOR
        // Empty pools scan the project once, not on every roll
        [InitializeOnLoadMethod]
        private static void HookProjectChanged() => EditorApplication.projectChanged += () => poolVersion++;

        private static List<T> FindAll<T>() where T : ScriptableObject
        {
            var list = new List<T>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) list.Add(a);
            }
            return list;
        }

        // Bakes every weapon and armor asset into the pools, for builds that can't scan the project.
        [ContextMenu("Fill Pools From Project")]
        private void FillPools()
        {
            Undo.RecordObject(this, "Fill Pools");
            weapons = FindAll<WeaponSO>();
            armor = FindAll<ArmorSO>();
            resolvedAt = -1;
            EditorUtility.SetDirty(this);
        }
#endif
    }
}
