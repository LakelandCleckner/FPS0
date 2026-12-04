using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Armor;
using Combat.Perks;
using Combat.Weapons;

namespace Combat.Loadout
{
    // The starter kit a new profile gets; a profile with a save loads its own items.
    [CreateAssetMenu(fileName = "StartingLoadout", menuName = "Combat/Loadout/Starting Loadout")]
    public class StartingLoadoutSO : ScriptableObject
    {
        [Serializable]
        public struct PoolAmount
        {
            public AmmoPoolSO pool;
            public int amount;
        }

        [Tooltip("How every item created from this loadout rolls its perks.")]
        public RollMode rollMode = RollMode.Random;

        [Header("Weapons")]
        [Tooltip("Weapons in slots 1-3. Empty entry = empty slot.")]
        public WeaponSO[] equipped = new WeaponSO[LoadoutSlots.Count];

        [Tooltip("Weapons carried but not equipped.")]
        public List<WeaponSO> carried = new List<WeaponSO>();

        [Tooltip("Starting reserves for shared ammo pools.")]
        public List<PoolAmount> ammoPools = new List<PoolAmount>();

        [Header("Armor")]
        [Tooltip("Armor equipped at start; each goes to its own slot. Extras for a filled slot are carried.")]
        public List<ArmorSO> equippedArmor = new List<ArmorSO>();

        [Tooltip("Armor carried but not equipped.")]
        public List<ArmorSO> carriedArmor = new List<ArmorSO>();

        [Header("Items")]
        [Tooltip("Rarity of every item created from this loadout. Not gated by tier.")]
        public Rarity rarity = Rarity.Common;
        [Tooltip("Item level of every item created from this loadout.")]
        [Range(1, 100)] public int itemLevel = 1;
    }
}