using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Loading;
using Combat.Saving;

namespace Combat.Runs
{
    // Scene changes behind the loading screen: saves, loads, then warms the new scene's pools. A failed save cancels the load.
    // Made on first use and kept across loads.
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

        // False when a change is already going or the scene isn't in Build Settings.
        // cut = black at once instead of fading out.
        public static bool Travel(string scene, bool cut = false)
        {
            if (Busy) return false;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning($"[SceneLoader] Scene '{scene}' isn't in Build Settings; staying here. Run FPS0/Runs/Setup Hub.");
                return false;
            }
            var loader = Instance();
            Busy = true;
            if (cut) loader.screen.SetCover(1f);
            loader.StartCoroutine(loader.Load(scene, cut));
            return true;
        }

        private static SceneLoader Instance()
        {
            if (instance != null) return instance;
            var go = new GameObject("[SceneLoader]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneLoader>();
            instance.screen = go.AddComponent<LoadingScreen>();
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
            if (save != null && !save.SaveNow())
            {
                Debug.LogWarning($"[SceneLoader] Save failed; not loading '{scene}' so nothing is lost.");
                RunLaunch.Clear();
                if (input != null) input.PopLock(lockOwner);
                screen.Hide();
                yield return screen.Fade(0f, FadeIn);
                Busy = false;
                yield break;
            }

            SceneWarmup.Begin();
            var op = SceneManager.LoadSceneAsync(scene);
            while (!op.isDone)
            {
                // Unity reports 0.9 once loaded, then activates the scene in one go
                float p = Mathf.Clamp01(op.progress / 0.9f);
                screen.Show(p < 1f ? $"Loading {scene} {p * 100f:0}%" : $"Starting {scene}", p * LoadShare);
                yield return null;
            }
            yield return Warm(null, LoadShare);
        }

        // Played straight from a scene with something to warm (Dungeon, StressTest): no load, just the warm-up.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void WarmFirstScene()
        {
            var plan = SceneWarmup.Collect();
            if (plan.Empty) { PoolStats.ResetCounts(); return; }
            var loader = Instance();
            Busy = true;
            SceneWarmup.Begin();
            loader.screen.SetCover(1f);
            loader.StartCoroutine(loader.Warm(plan, 0f));
        }

        // Warms the loaded scene with the player held still, then shows it. Null plan = collect it here.
        private IEnumerator Warm(WarmupPlan plan, float from)
        {
            var input = PlayerInputRouter.Local;
            if (input != null) input.PushLock(lockOwner);
            screen.Show("Starting " + SceneManager.GetActiveScene().name, from);
            // Every Start has run by the next frame
            yield return null;

            yield return SceneWarmup.Run(plan ?? SceneWarmup.Collect(), screen, from);
            SceneWarmup.End();

            // A launched run starts once the warm-up ends; stay black through it.
            yield return null;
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
        }
    }
}
