using System;

// In the editor some player settings change the project's own assets. This puts those back, so they never reach a commit.
public static class ProjectValues
{
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public static void PutBackAfterPlay(Action putBack)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged += state =>
        {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode) putBack();
        };
        // Scripts recompiled while playing: nothing here is left afterwards to do it
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += () => putBack();
#endif
    }
}
