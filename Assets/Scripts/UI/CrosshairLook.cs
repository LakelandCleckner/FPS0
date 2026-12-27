using UnityEngine;
using UnityEngine.UI;

namespace Combat.UI
{
    // Gives the crosshair the player's shape, size, color and opacity. The settings screen's preview uses it too.
    [RequireComponent(typeof(RawImage))]
    public class CrosshairLook : MonoBehaviour
    {
        private const int Pixels = 128;
        // The crosshair's size on its own canvas, and that canvas's width
        private const float NormalSize = 25f;
        private const float CanvasWidth = 800f;

        // The game's own cross, taken from the crosshair in the scene
        private static Texture cross;
        private static Texture2D drawnCross, dot, circle;

        private RawImage image;

        private static GameSetting[] Settings => new GameSetting[] { GameSettings.Crosshair, GameSettings.CrosshairSize, GameSettings.CrosshairColor, GameSettings.CrosshairOpacity };

        // True for settings the preview shows.
        public static bool InPreview(GameSetting setting) => System.Array.IndexOf(Settings, setting) >= 0;

        private void Awake()
        {
            image = GetComponent<RawImage>();
            if (image.texture != null) cross = image.texture;
        }

        private void OnEnable()
        {
            foreach (var s in Settings) s.Changed += Show;
            Show();
        }

        private void OnDisable()
        {
            foreach (var s in Settings) s.Changed -= Show;
        }

        private void Show()
        {
            var shape = GameSettings.Crosshair.Value;
            image.enabled = shape != GameSettings.CrosshairShape.Off;
            image.texture = Picture(shape);
            var color = ColorOf(GameSettings.CrosshairColor.Value);
            color.a = GameSettings.CrosshairOpacity.Value / 100f;
            image.color = color;
            transform.localScale = Vector3.one * (GameSettings.CrosshairSize.Value / 100f);
        }

        // The crosshair as large as in the game, over a dark and a light half.
        public static void Preview(Transform parent, float height)
        {
            var box = UIKit.Node(parent, "Crosshair Preview");
            UIKit.Size(box, height: height);
            box.gameObject.AddComponent<RectMask2D>();
            var dark = UIKit.Solid(box, "Dark", new Color(0.13f, 0.13f, 0.14f, 1f));
            UIKit.Anchor(dark.rectTransform, Vector2.zero, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            var light = UIKit.Solid(box, "Light", new Color(0.7f, 0.68f, 0.64f, 1f));
            UIKit.Anchor(light.rectTransform, new Vector2(0.5f, 0f), Vector2.one, Vector2.zero, Vector2.zero);

            var canvas = parent.GetComponentInParent<Canvas>().rootCanvas;
            float size = NormalSize * Screen.width / CanvasWidth / canvas.scaleFactor;
            for (int i = 0; i < 2; i++)
            {
                var spot = UIKit.Node(box, "Crosshair");
                spot.anchorMin = spot.anchorMax = new Vector2(0.25f + 0.5f * i, 0.5f);
                spot.sizeDelta = new Vector2(size, size);
                spot.gameObject.AddComponent<RawImage>().raycastTarget = false;
                spot.gameObject.AddComponent<CrosshairLook>();
                var edge = spot.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(0f, 0f, 0f, 0.5f);
            }
        }

        private static Color ColorOf(GameSettings.CrosshairColorChoice color)
        {
            switch (color)
            {
                case GameSettings.CrosshairColorChoice.Green: return new Color(0.42f, 1f, 0.49f);
                case GameSettings.CrosshairColorChoice.Cyan: return new Color(0.42f, 0.91f, 1f);
                case GameSettings.CrosshairColorChoice.Yellow: return new Color(1f, 0.91f, 0.36f);
                case GameSettings.CrosshairColorChoice.Red: return new Color(1f, 0.35f, 0.3f);
                case GameSettings.CrosshairColorChoice.Pink: return new Color(1f, 0.56f, 0.85f);
                default: return Color.white;
            }
        }

        // ------------------------------------------------------------------ shapes

        private static Texture Picture(GameSettings.CrosshairShape shape)
        {
            switch (shape)
            {
                case GameSettings.CrosshairShape.Dot: return dot != null ? dot : dot = Draw(p => p.magnitude - 0.07f);
                case GameSettings.CrosshairShape.Circle: return circle != null ? circle : circle = Draw(p => Mathf.Abs(p.magnitude - 0.3f) - 0.025f);
                default:
                    if (cross != null) return cross;
                    // Only where no crosshair has been in a scene yet, such as the main menu
                    return drawnCross != null ? drawnCross : drawnCross = Draw(p =>
                    {
                        float along = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)), across = Mathf.Min(Mathf.Abs(p.x), Mathf.Abs(p.y));
                        return Mathf.Max(across - 0.025f, Mathf.Abs(along - 0.27f) - 0.15f);
                    });
            }
        }

        // White where the distance to the shape's edge is negative. The picture is 1 wide, with 0 in the middle.
        private static Texture2D Draw(System.Func<Vector2, float> distance)
        {
            var texture = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Crosshair" };
            var pixels = new Color32[Pixels * Pixels];
            for (int y = 0; y < Pixels; y++)
                for (int x = 0; x < Pixels; x++)
                {
                    var p = new Vector2((x + 0.5f) / Pixels - 0.5f, (y + 0.5f) / Pixels - 0.5f);
                    float alpha = Mathf.Clamp01(0.5f - distance(p) * Pixels);
                    pixels[y * Pixels + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
