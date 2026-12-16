namespace Combat.Loading
{
    // True while Performance Live's Record shader variants button runs: the warm-up then makes and shows
    // every enemy, effect, status and weapon in the project, not just the scene's own. Always false in builds.
    public static class ShaderVariantRecording
    {
#if UNITY_EDITOR
        // Kept for the editor session, so it survives the reload on entering play mode
        private const string Key = "FPS0.RecordingShaderVariants";

        public static bool Active
        {
            get => UnityEditor.SessionState.GetBool(Key, false);
            set => UnityEditor.SessionState.SetBool(Key, value);
        }
#else
        public static bool Active => false;
#endif
    }
}
