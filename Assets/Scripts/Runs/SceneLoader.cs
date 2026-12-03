using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Combat.Saving;

namespace Combat.Runs
{
    // Scene changes behind a black fade. Saves right before loading; a failed save cancels the load.
    // Made on first use and kept across loads.
    public class SceneLoader : MonoBehaviour
    {
        private const float FadeOut = 0.35f;
        private const float FadeIn = 0.35f;

        private static SceneLoader instance;

        private CanvasGroup cover;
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
            if (cut) loader.SetCover(1f);
            loader.StartCoroutine(loader.Load(scene, cut));
            return true;
        }

        private static SceneLoader Instance()
        {
            if (instance != null) return instance;
            var go = new GameObject("[SceneLoader]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneLoader>();
            instance.Build();
            return instance;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var black = new GameObject("Black", typeof(RectTransform)).AddComponent<Image>();
            black.transform.SetParent(transform, false);
            black.color = Color.black;
            var rt = black.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            cover = gameObject.AddComponent<CanvasGroup>();
            SetCover(0f);
        }

        private IEnumerator Load(string scene, bool cut)
        {
            var input = PlayerInputRouter.Local;
            if (input != null) input.PushLock(lockOwner);

            if (cut) yield return null;
            else yield return Fade(1f, FadeOut);

            var save = SaveManager.Active;
            if (save != null && !save.SaveNow())
            {
                Debug.LogWarning($"[SceneLoader] Save failed; not loading '{scene}' so nothing is lost.");
                RunLaunch.Clear();
                if (input != null) input.PopLock(lockOwner);
                yield return Fade(0f, FadeIn);
                Busy = false;
                yield break;
            }

            var op = SceneManager.LoadSceneAsync(scene);
            while (!op.isDone) yield return null;
            // A launched run starts one frame after Start; stay black through it.
            yield return null;
            yield return null;

            Busy = false;
            yield return Fade(0f, FadeIn);
        }

        private IEnumerator Fade(float to, float duration)
        {
            float from = cover.alpha;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                SetCover(Mathf.Lerp(from, to, t / duration));
                yield return null;
            }
            SetCover(to);
        }

        private void SetCover(float alpha)
        {
            cover.alpha = alpha;
            cover.blocksRaycasts = alpha > 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            instance = null;
            Busy = false;
        }
    }
}
