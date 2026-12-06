using System.Collections.Generic;
using System.Text;
using Combat.Armor;
using Combat.Loadout;
using Combat.Perks;
using Combat.Stats;
using Combat.Weapons;

namespace Combat.UI
{
    // Display strings for owned items and their perks.
    public static class ItemText
    {
        public static string Name(object item)
        {
            if (item is WeaponInstance w && w.Definition != null) return Pick(w.Definition.displayName, w.Definition.name);
            if (item is ArmorInstance a && a.Definition != null) return Pick(a.Definition.displayName, a.Definition.name);
            return "";
        }

        public static string Kind(object item)
        {
            if (item is WeaponInstance w && w.Definition != null)
            {
                var arch = w.Definition.archetype;
                var type = arch != null ? arch.weaponType : null;
                string t = type != null ? Pick(type.displayName, type.name) : "Weapon";
                string a = arch != null ? Pick(arch.displayName, arch.name) : "";
                return string.IsNullOrEmpty(a) ? t : t + "  /  " + a;
            }
            if (item is ArmorInstance ar && ar.Slot != null) return Pick(ar.Slot.displayName, ar.Slot.name) + " armor";
            return "";
        }

        // Rarity of an owned item, null for anything else.
        public static Rarity? RarityOf(object item)
        {
            if (item is WeaponInstance w) return w.Rarity;
            if (item is ArmorInstance a) return a.Rarity;
            return null;
        }

        // Item level of an owned item, null for anything else.
        public static int? LevelOf(object item)
        {
            if (item is WeaponInstance w) return w.ItemLevel;
            if (item is ArmorInstance a) return a.ItemLevel;
            return null;
        }

        // Item names take their rarity colour; Common keeps the given colour.
        public static UnityEngine.Color NameColor(UIStyleSO s, object item, UnityEngine.Color normal)
        {
            var r = RarityOf(item);
            return r.HasValue && r.Value != Rarity.Common ? s.RarityColor(r.Value) : normal;
        }

        public static UnityEngine.Color BorderColor(UIStyleSO s, object item)
        {
            var r = RarityOf(item);
            if (!r.HasValue || r.Value == Rarity.Common) return s.tileBorder;
            var c = s.RarityColor(r.Value);
            c.a = r.Value == Rarity.Mythic ? 1f : s.rarityBorderAlpha;
            return c;
        }

        public static string SlotName(ArmorSlotSO slot) => slot != null ? Pick(slot.displayName, slot.name) : "";

        public static string Element(WeaponInstance w)
        {
            var t = w != null && w.Definition != null ? w.Definition.baseDamageType : null;
            return t != null ? Pick(t.displayName, t.name) : "";
        }

        // The weapon's damage type, or null.
        public static Combat.Core.DamageTypeSO ElementType(WeaponInstance w)
            => w != null && w.Definition != null ? w.Definition.baseDamageType : null;

        // First element a perk deals or applies; false for element-free perks.
        public static bool PerkElement(PerkSO perk, out Combat.Core.DamageTypeSO type)
        {
            type = null;
            if (perk == null) return false;
            perkElements.Clear();
            perk.CollectElements(perkElements);
            for (int i = 0; i < perkElements.Count; i++)
                if (perkElements[i] != null) { type = perkElements[i]; return true; }
            return false;
        }

        // The weapon's damage type colour, else the fallback.
        public static UnityEngine.Color ElementColor(WeaponInstance w, UnityEngine.Color fallback)
        {
            var t = w != null && w.Definition != null ? w.Definition.baseDamageType : null;
            return t != null ? t.color : fallback;
        }

        private static readonly List<Combat.Core.DamageTypeSO> perkElements = new List<Combat.Core.DamageTypeSO>(4);

        // The colour of the first element a perk deals or applies; false for element-free perks.
        public static bool PerkElementColor(PerkSO perk, out UnityEngine.Color color)
        {
            color = default;
            if (perk == null) return false;
            perkElements.Clear();
            perk.CollectElements(perkElements);
            for (int i = 0; i < perkElements.Count; i++)
                if (perkElements[i] != null) { color = perkElements[i].color; return true; }
            return false;
        }

        // Two or three letters for a tile with no icon art yet.
        public static string Monogram(object item)
        {
            string n = Name(item);
            var sb = new StringBuilder(3);
            foreach (var word in n.Split(' ', '_', '-'))
                if (word.Length > 0 && sb.Length < 3 && char.IsLetterOrDigit(word[0])) sb.Append(char.ToUpperInvariant(word[0]));
            if (sb.Length == 1 && n.Length > 1) sb.Append(char.ToUpperInvariant(n[1]));
            return sb.ToString();
        }

        public static string PerkName(PerkSO p) => p != null ? Pick(p.displayName, p.name) : "";

        // "+10% Move Speed", "+5 Handling", "x1.2 Reload Time".
        public static string Effect(ModifierEntry e) => Effect(e, true);

        // scoped = false leaves out the "(weapons)" / "while held" suffix, for lines already on a weapon.
        public static string Effect(ModifierEntry e, bool scoped)
        {
            if (e == null || e.stat == null) return "";
            string stat = StatName(e.stat);
            string amount = Amount(e);

            string scope = "";
            if (!scoped) return amount + " " + stat;
            if (e.target == ModifierTarget.Weapons)
            {
                if (e.weaponTypes != null && e.weaponTypes.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var t in e.weaponTypes) if (t != null) names.Add(Pick(t.displayName, t.name));
                    scope = "  (" + string.Join(", ", names) + ")";
                }
                else scope = "  (weapons)";
            }
            if (e.scope == ActivityScope.InHands && e.target == ModifierTarget.Weapons) scope += "  while held";
            return amount + " " + stat + scope;
        }

        // "+10%", "+5", "x1.2": the effect's amount without the stat name.
        public static string Amount(ModifierEntry e)
        {
            if (e == null || e.stat == null) return "";
            switch (e.bucket)
            {
                case ModifierBucket.Additive:
                    return e.stat.resolutionMode == StatResolutionMode.ScaledBase
                        ? Signed(e.value * 100f, "0.#") + "%"
                        : SignedStat(e.stat, e.value);
                case ModifierBucket.Multiplicative:
                    return "x" + (1f + e.value).ToString("0.##");
                default:
                    return SignedStat(e.stat, e.value);
            }
        }

        public static string StatName(StatDefinitionSO stat) => stat != null ? Pick(stat.displayName, stat.name) : "";

        // Does this effect help? Uses the stat's lower-is-better flag.
        public static bool IsGood(ModifierEntry e)
            => e != null && (e.value >= 0f) != (e.stat != null && e.stat.lowerIsBetter);

        private static string SignedStat(StatDefinitionSO stat, float v)
        {
            string s = StatFormat.Value(stat, UnityEngine.Mathf.Abs(v));
            return (v < 0f ? "-" : "+") + s;
        }

        private static string Signed(float v, string format) => (v < 0f ? "-" : "+") + UnityEngine.Mathf.Abs(v).ToString(format);

        private static string Pick(string preferred, string fallback) => string.IsNullOrWhiteSpace(preferred) ? fallback : preferred;
    }
}
