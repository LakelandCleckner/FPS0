namespace Combat.Audio
{
    // One volume slider each, and one limit on how many sounds play at once. Saved by number: add at the end, never reorder.
    public enum SoundGroup
    {
        Music = 0,
        Ambience = 1,
        YourWeapons = 2,
        EnemyWeapons = 3,
        Enemies = 4,
        ExplosionsAndElements = 5,
        HitsAndKills = 6,
        YourCharacter = 7,
        PickupsAndWorld = 8,
        Interface = 9
    }

    public static class SoundGroups
    {
        // Same order as the enum; also the group names inside the mixer
        private static readonly string[] labels =
        {
            "Music", "Ambience", "Your weapons", "Enemy weapons", "Enemies", "Explosions and elements",
            "Hit and kill sounds", "Your character", "Pickups and world", "Interface"
        };

        public static int Count => labels.Length;
        public static string Label(SoundGroup group) => labels[(int)group];
    }
}
