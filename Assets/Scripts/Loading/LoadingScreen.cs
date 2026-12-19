using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.Loading
{
    // Black cover over everything, with a progress bar and a line saying what is loading. Built in code by SceneLoader.
    public class LoadingScreen : MonoBehaviour
    {
        private const float BarWidth = 640f;
        private const float BarHeight = 6f;

        private CanvasGroup cover;
        private GameObject panel;
        private RectTransform fill;
        private TextMeshProUGUI label;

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

            Stretch(Box("Black", transform, Color.black));

            panel = new GameObject("Progress", typeof(RectTransform));
            var p = (RectTransform)panel.transform;
            p.SetParent(transform, false);
            p.anchorMin = p.anchorMax = new Vector2(0.5f, 0.15f);
            p.sizeDelta = new Vector2(BarWidth, BarHeight);

            Stretch(Box("Track", p, new Color(1f, 1f, 1f, 0.15f)));
            fill = Box("Fill", p, Color.white);
            Stretch(fill);

            label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(p, false);
            label.fontSize = 22f;
            label.color = new Color(1f, 1f, 1f, 0.8f);
            label.alignment = TextAlignmentOptions.BottomLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            var l = label.rectTransform;
            l.anchorMin = new Vector2(0f, 1f);
            l.anchorMax = Vector2.one;
            l.pivot = new Vector2(0.5f, 0f);
            l.anchoredPosition = new Vector2(0f, 10f);
            l.sizeDelta = new Vector2(0f, 32f);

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
