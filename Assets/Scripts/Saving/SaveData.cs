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
        [UnityEngine.Tooltip("The player's body. Empty until one is made.")]
        public CharacterData character = new CharacterData();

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

    // The player's body as it was picked, before any size limits. Replaced as a whole, never edited.
    [Serializable]
    public class CharacterData
    {
        [UnityEngine.Tooltip("The body's id. Empty = no character made yet.")]
        public string body = "";
        public List<SliderData> sliders = new List<SliderData>();
        [UnityEngine.Tooltip("Hex color picked by hand. Empty = the skin sliders decide.")]
        public string skin = "";

        // Sliders this version doesn't know are taken over from the character before.
        public static CharacterData From(string body, BodyShape shape, CharacterData before)
        {
            var d = new CharacterData { body = body, skin = shape.OwnSkin ? "#" + UnityEngine.ColorUtility.ToHtmlStringRGB(shape.PickedSkin) : "" };
            foreach (var slider in BodyShape.All) d.sliders.Add(new SliderData { id = slider.Name, value = slider.Of(ref shape) });
            if (before != null)
                foreach (var s in before.sliders)
                    if (!d.sliders.Exists(x => x.id == s.id)) d.sliders.Add(s);
            return d;
        }

        // True if every slider of this version was saved.
        public bool Complete => Array.TrueForAll(BodyShape.All, slider => sliders.Exists(s => s.id == slider.Name));

        // Sliders that weren't saved keep the value they have in shape.
        public BodyShape ToShape(BodyShape shape)
        {
            foreach (var slider in BodyShape.All)
            {
                var saved = sliders.Find(s => s.id == slider.Name);
                if (saved != null) slider.Of(ref shape) = saved.value;
            }
            shape.OwnSkin = UnityEngine.ColorUtility.TryParseHtmlString(skin, out var color);
            if (shape.OwnSkin) shape.PickedSkin = color;
            return shape;
        }
    }

    // A body slider by its name in BodyShape.All.
    [Serializable]
    public class SliderData
    {
        public string id = "";
        public float value;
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
