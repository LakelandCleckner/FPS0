using System;
using System.Collections.Generic;

namespace Combat.Saving
{
    public interface IVersioned { int Version { get; } }

    // One save slot's contents, written as JSON. Assets are stored by stable id.
    [Serializable]
    public class SaveData : IVersioned
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string slot = "";
        [UnityEngine.Tooltip("UTC, round-trip format.")]
        public string savedAt = "";
        [UnityEngine.Tooltip("The profile's name. Empty = Profile and the slot's number.")]
        public string name = "";
        [UnityEngine.Tooltip("Seconds played, without pauses and loading.")]
        public double playSeconds;

        public PlayerData player = new PlayerData();
        public List<AttributeData> attributes = new List<AttributeData>();
        public List<TrackData> mastery = new List<TrackData>();
        public LoadoutData loadout = new LoadoutData();

        public List<WeaponData> carriedWeapons = new List<WeaponData>();
        public List<ArmorData> carriedArmor = new List<ArmorData>();
        public List<AmountData> ammo = new List<AmountData>();

        public List<WeaponData> vaultWeapons = new List<WeaponData>();
        public List<ArmorData> vaultArmor = new List<ArmorData>();

        [UnityEngine.Tooltip("Wallet amounts by currency id.")]
        public List<AmountData> currencies = new List<AmountData>();

        public RunData runs = new RunData();

        // Items that didn't load (missing assets), kept as saved so they come back once the assets do.
        public List<WeaponData> orphanWeapons = new List<WeaponData>();
        public List<ArmorData> orphanArmor = new List<ArmorData>();

        public int Version => version;

        // A new save sharing this one's sections; replace a section to change it, never edit it in place.
        public SaveData ShallowCopy() => (SaveData)MemberwiseClone();
    }

    [Serializable]
    public class PlayerData
    {
        public int level = 1;
        public float xp;
        public int attributePoints;
        public int talentPoints;
        public int nonCombatPoints;
    }

    // Attribute points by the attribute's stat id.
    [Serializable]
    public class AttributeData
    {
        public string id = "";
        public int points;
    }

    // A level and XP counter by its owner's id (mastery: the weapon archetype).
    [Serializable]
    public class TrackData
    {
        public string id = "";
        public int level = 1;
        public float xp;
    }

    [Serializable]
    public class LoadoutData
    {
        public List<WeaponSlotData> weapons = new List<WeaponSlotData>();
        public List<ArmorSlotData> armor = new List<ArmorSlotData>();
    }

    [Serializable]
    public class WeaponSlotData
    {
        public int slot;
        public WeaponData weapon = new WeaponData();
    }

    // Equipped armor by armor slot id.
    [Serializable]
    public class ArmorSlotData
    {
        public string slot = "";
        public ArmorData piece = new ArmorData();
    }

    [Serializable]
    public class AmountData
    {
        public string id = "";
        public int amount;
    }

    [Serializable]
    public class RunData
    {
        public int highestCleared;
    }

    [Serializable]
    public class AffixData
    {
        public string id = "";
        public bool greater;
    }

    // Rarity by name so reordering the enum can't change saved items.
    [Serializable]
    public class WeaponData
    {
        public string uid = "";
        public string definition = "";
        public string rarity = "";
        public int itemLevel = 1;
        public float itemXp;
        [UnityEngine.Tooltip("Rolled perks by column; empty string = nothing rolled there.")]
        public List<string> perks = new List<string>();
        public List<AffixData> affixes = new List<AffixData>();
        public int magazine = -1;
        public int reserves = -1;
        [UnityEngine.Tooltip("Orphans only: where the item was (equipped slot, carried or vault).")]
        public string location = "";
    }

    [Serializable]
    public class ArmorData
    {
        public string uid = "";
        public string definition = "";
        public string rarity = "";
        public int itemLevel = 1;
        public float itemXp;
        [UnityEngine.Tooltip("Rolled perks by column; empty string = nothing rolled there.")]
        public List<string> perks = new List<string>();
        public List<AffixData> affixes = new List<AffixData>();
        [UnityEngine.Tooltip("Orphans only: where the item was (equipped, carried or vault).")]
        public string location = "";
    }
}
