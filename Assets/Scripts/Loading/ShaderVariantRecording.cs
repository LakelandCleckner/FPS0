namespace Combat.Loading
{
    // True during a recording run: Performance Live's Record shader variants in the editor, or a pipeline state
    // recording build. The warm-up then makes and shows every enemy, effect, status and weapon in the project,
    // not just the scene's own, and warms nothing ahead.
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
        public static bool Active => PipelineStateWarmup.Recording;
#endif
    }
}
