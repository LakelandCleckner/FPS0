using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.UI
{
    // Frames drawn each second, in the top left corner of every scene and menu. Made once and kept across scene loads.
    public class FrameRateCounter : MonoBehaviour
    {
        // Above the pause menu
        private const int SortingOrder = 1100;
        private const float RefreshSeconds = 0.5f;

        private Canvas canvas;
        private TMP_Text label;
        private float time, slowest;
        private int frames;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var go = new GameObject("Frame Rate Counter");
            DontDestroyOnLoad(go);
            go.AddComponent<FrameRateCounter>();
        }

        private void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            label = UIKit.Node(transform, "Text").gameObject.AddComponent<TextMeshProUGUI>();
            UIKit.Anchor(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -112f), new Vector2(316f, -12f));
            label.fontSize = 20f;
            label.alignment = TextAlignmentOptions.TopLeft;
            label.raycastTarget = false;
            GameSettings.FrameRateCounter.Changed += Show;
            Show();
        }

        private void OnDestroy() => GameSettings.FrameRateCounter.Changed -= Show;

        private void Show()
        {
            enabled = canvas.enabled = GameSettings.FrameRateCounter.Value != GameSettings.FrameRateCounterKind.Off;
            label.text = "";
            time = slowest = 0f;
            frames = 0;
        }

        private void Update()
        {
            float frame = Time.unscaledDeltaTime;
            time += frame;
            slowest = Mathf.Max(slowest, frame);
            frames++;
            if (time < RefreshSeconds) return;

            float average = time / frames;
            // SetText makes no garbage
            if (GameSettings.FrameRateCounter.Value == GameSettings.FrameRateCounterKind.Detailed)
                label.SetText("{0:0} FPS\n{1:1} ms average\n{2:1} ms slowest", 1f / average, average * 1000f, slowest * 1000f);
            else label.SetText("{0:0} FPS", 1f / average);
            time = slowest = 0f;
            frames = 0;
        }
    }
}
