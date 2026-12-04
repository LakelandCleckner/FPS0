using System;
using System.Collections.Generic;
using UnityEngine;
using Combat.Affixes;
using Combat.Armor;
using Combat.Attributes;
using Combat.Economy;
using Combat.Perks;
using Combat.Progression;
using Combat.Weapons;

namespace Combat.Saving
{
    // Every asset a save can point at, found by its stable id. Built by Setup Save and before each player build.
    [CreateAssetMenu(fileName = "SaveRegistry", menuName = "Combat/Saving/Save Registry")]
    public class SaveRegistrySO : ScriptableObject
    {
        public List<WeaponSO> weapons = new List<WeaponSO>();
        public List<ArmorSO> armor = new List<ArmorSO>();
        public List<PerkSO> perks = new List<PerkSO>();
        public List<AffixSO> affixes = new List<AffixSO>();
        public List<ArmorSlotSO> armorSlots = new List<ArmorSlotSO>();
        public List<AmmoPoolSO> ammoPools = new List<AmmoPoolSO>();
        public List<WeaponArchetypeSO> archetypes = new List<WeaponArchetypeSO>();
        public List<XpTypeSO> xpTypes = new List<XpTypeSO>();
        [Tooltip("Keyed by the attribute's stat id.")]
        public List<AttributeSO> attributes = new List<AttributeSO>();
        public List<CurrencySO> currencies = new List<CurrencySO>();

        private Dictionary<string, WeaponSO> weaponIndex;
        private Dictionary<string, ArmorSO> armorIndex;
        private Dictionary<string, PerkSO> perkIndex;
        private Dictionary<string, AffixSO> affixIndex;
        private Dictionary<string, ArmorSlotSO> slotIndex;
        private Dictionary<string, AmmoPoolSO> poolIndex;
        private Dictionary<string, WeaponArchetypeSO> archetypeIndex;
        private Dictionary<string, XpTypeSO> xpTypeIndex;
        private Dictionary<string, AttributeSO> attributeIndex;
        private Dictionary<string, CurrencySO> currencyIndex;

        private void OnEnable() => Invalidate();
        private void OnValidate() => Invalidate();

        // Drops the lookup tables; they rebuild on the next lookup.
        public void Invalidate() => weaponIndex = null;

        // ------------------------------------------------------------------ ids

        public static string IdOf(WeaponSO x) => x != null ? x.id : null;
        public static string IdOf(ArmorSO x) => x != null ? x.id : null;
        public static string IdOf(PerkSO x) => x != null ? x.id : null;
        public static string IdOf(AffixSO x) => x != null ? x.id : null;
        public static string IdOf(ArmorSlotSO x) => x != null ? x.id : null;
        public static string IdOf(AmmoPoolSO x) => x != null ? x.id : null;
        public static string IdOf(WeaponArchetypeSO x) => x != null ? x.id : null;
        public static string IdOf(XpTypeSO x) => x != null ? x.id : null;
        public static string IdOf(AttributeSO x) => x != null && x.stat != null ? x.stat.id : null;
        public static string IdOf(CurrencySO x) => x != null ? x.id : null;

        // ------------------------------------------------------------------ lookups (null when missing)

        public WeaponSO Weapon(string id) => Get(Ensure().weaponIndex, id);
        public ArmorSO Armor(string id) => Get(Ensure().armorIndex, id);
        public PerkSO Perk(string id) => Get(Ensure().perkIndex, id);
        public AffixSO Affix(string id) => Get(Ensure().affixIndex, id);
        public ArmorSlotSO ArmorSlot(string id) => Get(Ensure().slotIndex, id);
        public AmmoPoolSO AmmoPool(string id) => Get(Ensure().poolIndex, id);
        public WeaponArchetypeSO Archetype(string id) => Get(Ensure().archetypeIndex, id);
        public XpTypeSO XpType(string id) => Get(Ensure().xpTypeIndex, id);
        public AttributeSO Attribute(string id) => Get(Ensure().attributeIndex, id);
        public CurrencySO Currency(string id) => Get(Ensure().currencyIndex, id);

        private static T Get<T>(Dictionary<string, T> index, string id) where T : class
            => !string.IsNullOrEmpty(id) && index.TryGetValue(id, out var x) ? x : null;

        private SaveRegistrySO Ensure()
        {
            if (weaponIndex != null) return this;
            armorIndex = Index(armor, IdOf);
            perkIndex = Index(perks, IdOf);
            affixIndex = Index(affixes, IdOf);
            slotIndex = Index(armorSlots, IdOf);
            poolIndex = Index(ammoPools, IdOf);
            archetypeIndex = Index(archetypes, IdOf);
            xpTypeIndex = Index(xpTypes, IdOf);
            attributeIndex = Index(attributes, IdOf);
            currencyIndex = Index(currencies, IdOf);
            weaponIndex = Index(weapons, IdOf);
            return this;
        }

        // First entry wins on a duplicate id; Validate reports it.
        private static Dictionary<string, T> Index<T>(List<T> list, Func<T, string> idOf) where T : class
        {
            var d = new Dictionary<string, T>();
            foreach (var x in list)
            {
                string id = idOf(x);
                if (!string.IsNullOrEmpty(id) && !d.ContainsKey(id)) d.Add(id, x);
            }
            return d;
        }

        // ------------------------------------------------------------------ validation

        // Empty entries, empty ids and duplicate ids, one line each. Empty list = clean.
        public List<string> Validate()
        {
            var issues = new List<string>();
            Check("Weapon", weapons, IdOf, issues);
            Check("Armor", armor, IdOf, issues);
            Check("Perk", perks, IdOf, issues);
            Check("Affix", affixes, IdOf, issues);
            Check("Armor slot", armorSlots, IdOf, issues);
            Check("Ammo pool", ammoPools, IdOf, issues);
            Check("Archetype", archetypes, IdOf, issues);
            Check("XP type", xpTypes, IdOf, issues);
            Check("Attribute", attributes, IdOf, issues);
            Check("Currency", currencies, IdOf, issues);
            return issues;
        }

        private static void Check<T>(string kind, List<T> list, Func<T, string> idOf, List<string> issues) where T : UnityEngine.Object
        {
            var seen = new Dictionary<string, T>();
            int empty = 0;
            foreach (var x in list)
            {
                if (x == null) { empty++; continue; }
                string id = idOf(x);
                if (string.IsNullOrWhiteSpace(id)) issues.Add($"{kind} '{x.name}' has no id.");
                else if (seen.TryGetValue(id, out var first)) issues.Add($"{kind} id '{id}' is used by '{first.name}' and '{x.name}'.");
                else seen.Add(id, x);
            }
            if (empty > 0) issues.Add($"{kind} list has {empty} empty entries.");
        }
    }
}
