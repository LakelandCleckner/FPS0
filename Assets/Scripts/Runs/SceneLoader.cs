using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Loading;
using Combat.Saving;

namespace Combat.Runs
{
    // Scene changes behind the loading screen: saves, loads, then warms the new scene's pools. A failed save cancels the load.
    // Also loads map scenes next to the Dungeon for map runs. Made on first use and kept across loads.
    public class SceneLoader : MonoBehaviour
    {
        private const float FadeOut = 0.35f;
        private const float FadeIn = 0.35f;
        // Share of the bar the scene load takes; the warm-up fills the rest
        private const float LoadShare = 0.3f;

        private static SceneLoader instance;

        private LoadingScreen screen;
        private readonly object lockOwner = new object();

        public static bool Busy { get; private set; }

        // A single scene load is under way; it takes any map scene along.
        private static bool traveling;
        // Map scene left for the scene change to take along
        private static Scene leaving;
        private static int mapLoads;
        // A map scene is loading next to the current one.
        public static bool LoadingMap => mapLoads > 0;

        // False when a change is already going or the scene isn't in Build Settings.
        // cut = black at once instead of fading out.
        public static bool Travel(string scene, bool cut = false)
        {
            if (Busy) return false;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                string setup = scene == RunLaunch.MainMenuScene ? "FPS0/UI/Setup Main Menu" : "FPS0/Runs/Setup Hub";
                Debug.LogWarning($"[SceneLoader] Scene '{scene}' isn't in Build Settings; staying here. Run {setup}.");
                return false;
            }
            var loader = Instance();
            Busy = true;
            traveling = true;
            if (cut) loader.screen.SetCover(1f);
            loader.StartCoroutine(loader.Load(scene, cut));
            return true;
        }

        // What the loading screen calls a scene
        private static string LabelOf(string scene) => scene == RunLaunch.MainMenuScene ? "main menu" : scene;

        private static SceneLoader Instance()
        {
            if (instance != null) return instance;
            var go = new GameObject("[SceneLoader]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneLoader>();
            instance.screen = LoadingScreen.Create(go.transform);
            return instance;
        }

        private IEnumerator Load(string scene, bool cut)
        {
            var input = PlayerInputRouter.Local;
            if (input != null) input.PushLock(lockOwner);

            if (!cut) yield return screen.Fade(1f, FadeOut);
            screen.Show("Saving", 0f);
            yield return null;

            var save = SaveManager.Active;
            // A save that couldn't be read is never written, so it mustn't keep the player from the main menu
            bool leaveUnsaved = save != null && save.Blocked && scene == RunLaunch.MainMenuScene;
            if (save != null && !leaveUnsaved && !save.SaveNow())
            {
                Debug.LogWarning($"[SceneLoader] Save failed; not loading '{scene}' so nothing is lost.");
                RunLaunch.Clear();
                if (input != null) input.PopLock(lockOwner);
                screen.Hide();
                yield return screen.Fade(0f, FadeIn);
                Busy = false;
                traveling = false;
                UnloadMap(leaving);
                leaving = default;
                yield break;
            }

            SceneWarmup.Begin();
            var op = SceneManager.LoadSceneAsync(scene);
            while (!op.isDone)
            {
                // Unity reports 0.9 once loaded, then activates the scene in one go
                float p = Mathf.Clamp01(op.progress / 0.9f);
                screen.Show(p < 1f ? $"Loading {LabelOf(scene)} {p * 100f:0}%" : $"Starting {LabelOf(scene)}", p * LoadShare);
                yield return null;
            }
            traveling = false;
            leaving = default;
            yield return Warm(LoadShare);
        }

        // Played straight from a scene with something to warm (Dungeon, StressTest): no load, just the warm-up.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void WarmFirstScene()
        {
            if (SceneWarmup.Collect().Empty) { PoolStats.ResetCounts(); return; }
            var loader = Instance();
            Busy = true;
            SceneWarmup.Begin();
            loader.screen.SetCover(1f);
            loader.StartCoroutine(loader.Warm(0f));
        }

        // Warms the loaded scene with the player held still, then shows it.
        private IEnumerator Warm(float from)
        {
            var input = PlayerInputRouter.Local;
            if (input != null) input.PushLock(lockOwner);
            screen.Show("Starting " + LabelOf(SceneManager.GetActiveScene().name), from);
            // Every Start has run by the next frame, so the player's weapons are there to hand over their hit sounds
            yield return null;

            yield return SceneWarmup.Run(SceneWarmup.Collect(), screen, from);
            SceneWarmup.End();

            // A launched run starts once the warm-up ends; stay black through it, and through its map load.
            yield return null;
            yield return null;
            while (mapLoads > 0) yield return null;

            if (input != null) input.PopLock(lockOwner);
            Busy = false;
            screen.Hide();
            yield return screen.Fade(0f, FadeIn);
        }

        // Loads a map scene next to the current one behind the loading screen. 'arrived' gets the scene (invalid on a failure)
        // while the screen is still black. Inside a scene change the change's own screen covers it.
        public static IEnumerator LoadMap(string scenePath, Action<Scene> arrived)
        {
            if (SceneUtility.GetBuildIndexByScenePath(scenePath) < 0)
            {
                Debug.LogWarning($"[SceneLoader] Map scene '{scenePath}' isn't in Build Settings; add it from the map asset.");
                arrived?.Invoke(default);
                yield break;
            }
            var loader = Instance();
            string name = System.IO.Path.GetFileNameWithoutExtension(scenePath);
            bool own = !Busy;
            var input = PlayerInputRouter.Local;
            mapLoads++;
            if (own)
            {
                Busy = true;
                if (input != null) input.PushLock(loader.lockOwner);
                yield return loader.screen.Fade(1f, FadeOut);
            }

            var op = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive);
            while (op != null && !op.isDone)
            {
                float p = Mathf.Clamp01(op.progress / 0.9f);
                if (own) loader.screen.Show($"Loading {name} {p * 100f:0}%", p);
                yield return null;
            }

            try { arrived?.Invoke(SceneManager.GetSceneByPath(scenePath)); }
            catch (Exception e) { Debug.LogException(e); }
            mapLoads--;
            if (own) loader.StartCoroutine(loader.Reveal(input));
        }

        // Unloads a map scene; a scene change already under way takes it along instead.
        public static void UnloadMap(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            if (traveling) { leaving = scene; return; }
            SceneManager.UnloadSceneAsync(scene);
        }

        private IEnumerator Reveal(PlayerInputRouter input)
        {
            // One frame for the map's Start calls
            yield return null;
            if (input != null) input.PopLock(lockOwner);
            Busy = false;
            screen.Hide();
            yield return screen.Fade(0f, FadeIn);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            instance = null;
            Busy = false;
            traveling = false;
            leaving = default;
            mapLoads = 0;
        }
    }
}
