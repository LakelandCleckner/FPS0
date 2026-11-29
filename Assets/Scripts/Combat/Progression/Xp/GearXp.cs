using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Enemies;
using Combat.Loadout;
using Combat.Perks;
using Combat.Sources;
using Combat.Weapons;

namespace Combat.Progression
{
    // From each kill PlayerXp awards: item XP for the killing gun and every equipped armor piece (scaled by the tier gap),
    // and mastery XP for the killing gun's archetype.
    public class GearXp : MonoBehaviour
    {
        [Serializable]
        public class Mastery
        {
            public WeaponArchetypeSO archetype;
            public XpTrack track;
        }

        [Tooltip("Found on this object if empty.")]
        [SerializeField] private PlayerXp playerXp;
        [Tooltip("Found on this object or its parents if empty.")]
        [SerializeField] private PlayerLoadout loadout;
        [SerializeField] private List<Mastery> mastery = new List<Mastery>();

        private ArmorPerks armorPerks;

        public IReadOnlyList<Mastery> MasteryTracks => mastery;

        // The item (weapon or armor instance) and its new level.
        public event Action<object, int> ItemLevelledUp;
        public event Action<WeaponArchetypeSO, int> MasteryLevelledUp;

        private void Awake()
        {
            if (playerXp == null) playerXp = GetComponent<PlayerXp>();
            if (loadout == null) loadout = GetComponentInParent<PlayerLoadout>();
            armorPerks = loadout != null ? loadout.GetComponent<ArmorPerks>() : GetComponentInParent<ArmorPerks>();
            foreach (var m in mastery) Watch(m);
        }

        private void OnEnable() { if (playerXp != null) playerXp.KillAwarded += HandleKill; }
        private void OnDisable() { if (playerXp != null) playerXp.KillAwarded -= HandleKill; }

        private void HandleKill(EnemyRank rank, int tier, WeaponDamageSource weapon, float xp)
        {
            var s = playerXp.Settings;
            if (s == null) return;

            var gun = weapon != null ? weapon.Instance : null;
            if (gun != null && s.item != null)
            {
                float amount = xp * s.item.killShare * s.GapFactor(gun.ItemLevel, tier) * playerXp.Bonus(s.item);
                if (gun.AddXp(s.item, amount) > 0)
                {
                    RefreshWeapon(weapon);
                    ItemLevelledUp?.Invoke(gun, gun.ItemLevel);
                }
            }

            if (loadout != null && s.item != null)
                for (int i = 0; i < loadout.ArmorSlotCount; i++)
                {
                    var piece = loadout.GetArmor(i);
                    if (piece == null) continue;
                    float amount = xp * s.item.killShare * s.GapFactor(piece.ItemLevel, tier) * playerXp.Bonus(s.item);
                    if (piece.AddXp(s.item, amount) > 0)
                    {
                        if (armorPerks != null) armorPerks.Reattach(piece);
                        ItemLevelledUp?.Invoke(piece, piece.ItemLevel);
                    }
                }

            var arch = gun != null && gun.Definition != null ? gun.Definition.archetype : null;
            if (arch != null && s.mastery != null)
                Track(arch).Add(xp * s.mastery.killShare * playerXp.Bonus(s.mastery));
        }

        // The archetype's mastery track, created on first use.
        public XpTrack Track(WeaponArchetypeSO archetype)
        {
            foreach (var m in mastery)
                if (m.archetype == archetype) return m.track;
            var entry = new Mastery { archetype = archetype, track = new XpTrack(playerXp != null && playerXp.Settings != null ? playerXp.Settings.mastery : null) };
            mastery.Add(entry);
            Watch(entry);
            return entry.track;
        }

        private void Watch(Mastery m)
        {
            if (m == null || m.track == null) return;
            var arch = m.archetype;
            m.track.LevelledUp += (t, level) => MasteryLevelledUp?.Invoke(arch, level);
        }

        // Rebuilds a weapon's stats and re-registers its perks and affixes after its item level changes.
        public static void RefreshWeapon(WeaponDamageSource source)
        {
            if (source == null) return;
            source.Rebuild();
            var perks = source.GetComponent<WeaponPerks>();
            if (perks == null) perks = source.GetComponentInParent<WeaponPerks>();
            if (perks != null) perks.Reattach();
        }
    }
}
