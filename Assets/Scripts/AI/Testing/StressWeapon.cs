#if UNITY_EDITOR || STATUS_DEBUG
using UnityEngine;
using Combat.AI;
using Combat.Loadout;
using Combat.Perks;
using Combat.Saving;
using Combat.Weapons;

namespace Combat.Testing
{
    // Puts a test weapon in the held slot for stress runs and puts the player's own gun back after.
    public static class StressWeapon
    {
        private static PlayerLoadout loadout;
        private static int slot = -1;
        private static WeaponInstance original, test;

        public static bool Equipped => test != null && loadout != null;
        public static string EquippedName => Equipped ? test.Definition.name : "";
        public static WeaponSO EquippedDef => Equipped ? test.Definition : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            loadout = null;
            slot = -1;
            original = test = null;
        }

        // No perks or affixes, so every run fires the same gun; refused where a SaveManager would save it
        public static bool TryEquip(WeaponSO def, out string reason)
        {
            reason = null;
            if (def == null) { reason = "No stress weapon set."; return false; }
            if (Equipped)
            {
                // Test gun to test gun: the player's own stays put away
                if (test.Definition == def) return true;
                var next = new WeaponInstance(null, def, Rarity.Common, 1, 0f, null, null, -1, -1);
                if (!loadout.TryEquip(slot, next, out reason)) return false;
                if (loadout.Inventory != null) loadout.Inventory.RemoveWeapon(test);
                test = next;
                return true;
            }
            if (SaveManager.Active != null) { reason = "This scene saves the loadout; the stress weapon is only swapped in where nothing saves."; return false; }

            var player = AITargets.Player;
            loadout = player != null ? player.GetComponentInChildren<PlayerLoadout>(true) : Object.FindFirstObjectByType<PlayerLoadout>();
            if (loadout == null) { reason = "No PlayerLoadout found."; return false; }
            var held = loadout.GetComponentInChildren<WeaponLoadout>(true);
            if (held == null && player != null) held = player.GetComponentInChildren<WeaponLoadout>(true);
            slot = held != null && held.ActiveIndex >= 0 ? held.ActiveIndex : 0;

            var weapon = new WeaponInstance(null, def, Rarity.Common, 1, 0f, null, null, -1, -1);
            var before = loadout.GetWeapon(slot);
            if (!loadout.TryEquip(slot, weapon, out reason)) { loadout = null; return false; }
            original = before;
            test = weapon;
            return true;
        }

        // The player's gun back in its slot; the test weapon leaves the inventory
        public static void Restore()
        {
            if (!Equipped) return;
            if (original != null) loadout.TryEquip(slot, original, out _);
            else loadout.TryClear(slot, out _);
            if (loadout.Inventory != null) loadout.Inventory.RemoveWeapon(test);
            ResetStatics();
        }
    }
}
#endif
