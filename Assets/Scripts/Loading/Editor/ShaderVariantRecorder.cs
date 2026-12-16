using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Combat.Loading.EditorTools
{
    // One button: plays StressTest with everything in the project in its warm-up, then saves every shader variant
    // drawn to the list the loading screen warms, leaves play mode and reopens the scenes that were open.
    [InitializeOnLoad]
    public static class ShaderVariantRecorder
    {
        private const string SceneName = "StressTest";
        private const string PhaseKey = "FPS0.ShaderVariantRecorder.Phase";
        private const string RestoreKey = "FPS0.ShaderVariantRecorder.Restore";
        private const string ResultKey = "FPS0.ShaderVariantRecorder.Result";
        private const string FailedKey = "FPS0.ShaderVariantRecorder.Failed";
        // Frames after the warm-up ends, so anything still fading out is drawn too
        private const int SettleFrames = 30;
        // Seconds in play mode without the warm-up starting before giving up
        private const double StartTimeout = 30;

        private enum Phase { Idle, WaitingForWarmup, WarmingUp, Settling, Finished }

        private static double enteredAt;
        private static int settleUntil;

        static ShaderVariantRecorder()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Tick;
        }

        public static bool Recording => ShaderVariantRecording.Active;

        private static Phase Current
        {
            get => (Phase)SessionState.GetInt(PhaseKey, 0);
            set => SessionState.SetInt(PhaseKey, (int)value);
        }

        public static string Status => Current switch
        {
            Phase.WaitingForWarmup => "Recording: starting the scene",
            Phase.WarmingUp => "Recording: warming up and showing everything",
            Phase.Settling => "Recording: saving",
            _ => null
        };

        public static void Record()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Report("Leave play mode first, then press Record shader variants again.", true); return; }
            string scene = FindScene();
            if (scene == null) { Report("There is no scene named " + SceneName + " in the project, so nothing was recorded.", true); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            try { Clear(); }
            catch (Exception e) { Report(e.Message, true); return; }

            SessionState.SetString(RestoreKey, OpenScenes());
            if (SceneManager.sceneCount != 1 || SceneManager.GetActiveScene().path != scene)
                EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);

            ShaderVariantRecording.Active = true;
            Current = Phase.WaitingForWarmup;
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------ play mode

        private static void OnPlayMode(PlayModeStateChange change)
        {
            switch (change)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    if (!Recording) return;
                    enteredAt = EditorApplication.timeSinceStartup;
                    // Again, so nothing drawn while entering play mode is kept
                    try { Clear(); }
                    catch (Exception e) { Finish(e.Message, true); }
                    break;

                case PlayModeStateChange.ExitingPlayMode:
                    if (Recording) Finish("Play mode was stopped before the recording finished, so nothing was saved.", true, false);
                    break;

                case PlayModeStateChange.EnteredEditMode:
                    ShaderVariantRecording.Active = false;
                    if (Current == Phase.Idle) return;
                    Current = Phase.Idle;
                    RestoreScenes();
                    string result = SessionState.GetString(ResultKey, "");
                    bool failed = SessionState.GetBool(FailedKey, false);
                    SessionState.EraseString(ResultKey);
                    SessionState.EraseBool(FailedKey);
                    if (result.Length > 0)
                        EditorUtility.DisplayDialog(failed ? "Shader variants not recorded" : "Shader variants recorded", result, "OK");
                    break;
            }
        }

        private static void Tick()
        {
            if (!Recording || !EditorApplication.isPlaying) return;
            switch (Current)
            {
                case Phase.WaitingForWarmup:
                    if (SceneWarmup.Pending) Current = Phase.WarmingUp;
                    else if (enteredAt > 0 && EditorApplication.timeSinceStartup - enteredAt > StartTimeout)
                        Finish($"The warm-up didn't start within {StartTimeout:0} seconds of entering play mode, so nothing was saved. Check that {SceneName} has a warm-up source and an enemy spawner.", true);
                    break;

                case Phase.WarmingUp:
                    if (SceneWarmup.Pending) return;
                    settleUntil = Time.frameCount + SettleFrames;
                    Current = Phase.Settling;
                    break;

                case Phase.Settling:
                    if (Time.frameCount < settleUntil) return;
                    try { Finish(Save(), false); }
                    catch (Exception e) { Finish(e.Message, true); }
                    break;
            }
        }

        private static void Finish(string message, bool failed, bool leavePlayMode = true)
        {
            ShaderVariantRecording.Active = false;
            Current = Phase.Finished;
            SessionState.SetString(ResultKey, message);
            SessionState.SetBool(FailedKey, failed);
            if (failed) Debug.LogError("[Shader variants] " + message);
            else Debug.Log("[Shader variants] " + message);
            if (leavePlayMode) EditorApplication.ExitPlaymode();
        }

        // ------------------------------------------------------------------ scenes

        private static string FindScene()
        {
            foreach (var guid in AssetDatabase.FindAssets(SceneName + " t:Scene"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == SceneName) return path;
            }
            return null;
        }

        // Saved scenes open now, the active one first
        private static string OpenScenes()
        {
            string active = SceneManager.GetActiveScene().path;
            string list = active;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s.isLoaded && !string.IsNullOrEmpty(s.path) && s.path != active) list += "\n" + s.path;
            }
            return list;
        }

        private static void RestoreScenes()
        {
            string list = SessionState.GetString(RestoreKey, "");
            SessionState.EraseString(RestoreKey);
            var paths = list.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (paths.Length == 0) return;
            if (paths.Length == 1 && SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().path == paths[0]) return;
            try
            {
                var first = EditorSceneManager.OpenScene(paths[0], OpenSceneMode.Single);
                for (int i = 1; i < paths.Length; i++) EditorSceneManager.OpenScene(paths[i], OpenSceneMode.Additive);
                SceneManager.SetActiveScene(first);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        // ------------------------------------------------------------------ tracked variants

        // Unity tracks every shader variant drawn this editor session (the same calls Graphics settings uses)
        public static void Clear() => Call("ClearCurrentShaderVariantCollection");

        // Writes the tracked variants to the list the loading screen warms. Throws, with a message for people, if it can't.
        public static string Save()
        {
            string path = ShaderWarmup.AssetPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Call("SaveCurrentShaderVariantCollection", path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var saved = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(path);
            if (saved == null) throw new InvalidOperationException("Unity gave no error, but " + path + " wasn't written. Nothing was saved.");
            if (saved.variantCount == 0) throw new InvalidOperationException(path + " was saved with no variants in it. Check that the Game view was open and drawing while recording.");
            return $"Saved {saved.variantCount} variants in {saved.shaderCount} shaders to {path}. Commit that file so builds warm them.";
        }

        public static string TrackedVariants => Count("GetCurrentShaderVariantCollectionVariantCount");
        public static string TrackedShaders => Count("GetCurrentShaderVariantCollectionShaderCount");

        private static string Count(string method)
        {
            try { return Call(method)?.ToString() ?? "unknown"; }
            catch (Exception) { return "unknown"; }
        }

        // ShaderUtil keeps these internal, so a Unity upgrade can rename them: that fails loudly instead of looking saved
        private static object Call(string method, params object[] args)
        {
            var m = typeof(ShaderUtil).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) throw new MissingMethodException($"ShaderUtil.{method} isn't in this Unity version ({Application.unityVersion}), so tracked shader variants can't be cleared or saved. Nothing was saved.");
            try { return m.Invoke(null, args); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }

        private static void Report(string message, bool failed)
        {
            if (failed) Debug.LogError("[Shader variants] " + message);
            EditorUtility.DisplayDialog(failed ? "Shader variants not recorded" : "Shader variants recorded", message, "OK");
        }
    }
}
