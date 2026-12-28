using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.UI;

namespace Combat.Loading
{
    // Dark cover over everything, with a progress bar and a line saying what is loading, in the look of the menus. Made by SceneLoader.
    public class LoadingScreen : MonoBehaviour
    {
        private const string PrefabPath = "Menus/LoadingScreen";
        // Along the bottom, on the same side margin as the menus
        private const float Side = 120f;
        private const float Bottom = 90f;
        private const float BarHeight = 4f;

        [Tooltip("Plain black and white without one.")]
        [SerializeField] private UIStyleSO style;

        private CanvasGroup cover;
        private GameObject panel;
        private RectTransform fill;
        private TextMeshProUGUI label;

        public static LoadingScreen Create(Transform parent)
        {
            var prefab = Resources.Load<LoadingScreen>(PrefabPath);
            if (prefab != null) return Instantiate(prefab, parent);
            Debug.LogWarning($"[LoadingScreen] No prefab at Resources/{PrefabPath}; using plain black and white.");
            var go = new GameObject("LoadingScreen");
            go.transform.SetParent(parent, false);
            return go.AddComponent<LoadingScreen>();
        }

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            cover = gameObject.AddComponent<CanvasGroup>();

            var dark = style != null ? style.backdrop : Color.black;
            Stretch(Box("Cover", transform, new Color(dark.r, dark.g, dark.b, 1f)));

            panel = new GameObject("Progress", typeof(RectTransform));
            var p = (RectTransform)panel.transform;
            p.SetParent(transform, false);
            p.anchorMin = Vector2.zero;
            p.anchorMax = new Vector2(1f, 0f);
            p.offsetMin = new Vector2(Side, Bottom);
            p.offsetMax = new Vector2(-Side, Bottom + BarHeight);

            Stretch(Box("Track", p, style != null ? style.barTrack : new Color(1f, 1f, 1f, 0.15f)));
            fill = Box("Fill", p, style != null ? style.accent : Color.white);
            Stretch(fill);

            label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(p, false);
            if (style != null) label.font = style.BodyFont;
            label.fontSize = MenuParts.TextSize;
            label.color = style != null ? style.text : new Color(1f, 1f, 1f, 0.8f);
            label.alignment = TextAlignmentOptions.BottomLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            var l = label.rectTransform;
            l.anchorMin = new Vector2(0f, 1f);
            l.anchorMax = Vector2.one;
            l.pivot = new Vector2(0.5f, 0f);
            l.anchoredPosition = new Vector2(0f, 10f);
            l.sizeDelta = new Vector2(0f, 32f);

            MenuScale.Follow(scaler);
            Hide();
            SetCover(0f);
        }

        private static RectTransform Box(string name, Transform parent, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            return image.rectTransform;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // Progress 0 to 1
        public void Show(string text, float progress)
        {
            if (!panel.activeSelf) panel.SetActive(true);
            label.text = text;
            fill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        }

        public void Hide() => panel.SetActive(false);

        public IEnumerator Fade(float to, float duration)
        {
            float from = cover.alpha;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                SetCover(Mathf.Lerp(from, to, t / duration));
                yield return null;
            }
            SetCover(to);
        }

        public void SetCover(float alpha)
        {
            cover.alpha = alpha;
            cover.blocksRaycasts = alpha > 0f;
        }
    }
}
