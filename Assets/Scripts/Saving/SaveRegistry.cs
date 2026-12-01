namespace Combat.Saving
{
    // The active save registry, set by the save manager. In the editor it falls back to the registry asset.
    public static class SaveRegistry
    {
        public const string AssetPath = "Assets/GameData/Saving/SaveRegistry.asset";

        private static SaveRegistrySO active;

        public static SaveRegistrySO Active
        {
            get
            {
#if UNITY_EDITOR
                if (active == null) active = UnityEditor.AssetDatabase.LoadAssetAtPath<SaveRegistrySO>(AssetPath);
#endif
                return active;
            }
            set => active = value;
        }
    }
}
