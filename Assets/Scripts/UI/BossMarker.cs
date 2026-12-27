using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Combat.AI;
using Combat.Enemies;
using Combat.Runs;

namespace Combat.UI
{
    // Points to a boss waiting at its boss point: the boss icon over it with the distance, held at the screen edge when it is out of view.
    // The run HUD makes it; hidden once the fight starts.
    [RequireComponent(typeof(RectTransform))]
    public class BossMarker : MonoBehaviour
    {
        private const float IconSize = 30f;
        private const float TextWidth = 90f;
        // Kept this far from the screen edges, in canvas units; the top clears the messages and the boss bar
        private const float SideMargin = 60f;
        private const float BottomMargin = 90f;
        private const float TopMargin = 110f;
        // How much of it is left while fully aimed
        private const float AimingAlpha = 0.2f;

        private RunManager run;
        private UIStyleSO style;
        private Image icon;
        private PlayerAim aim;
        private Canvas canvas;
        private RectTransform rect;
        private RectTransform root;
        private CanvasGroup group;
        private TMP_Text distanceLabel;
        private int shownMetres = -1;

        public static BossMarker Create(Transform parent, UIStyleSO style, RunManager run)
        {
            var node = UIKit.Stretch(UIKit.Node(parent, "Boss Marker"));
            var marker = node.gameObject.AddComponent<BossMarker>();
            marker.run = run;
            marker.aim = FindFirstObjectByType<PlayerAim>();
            marker.rect = node;
            marker.canvas = parent.GetComponentInParent<Canvas>();
            marker.style = style;
            marker.Build();
            return marker;
        }

        private void OnEnable()
        {
            ColorSets.Watch(ShowColor);
            ShowColor();
        }

        private void OnDisable() => ColorSets.Unwatch(ShowColor);

        private void ShowColor()
        {
            if (icon != null) icon.color = style.RankColor(EnemyRank.Boss);
        }

        private void Build()
        {
            root = UIKit.Node(rect, "Marker");
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(IconSize, IconSize);
            // Own canvas, so moving it doesn't rebuild the rest of the HUD
            root.gameObject.AddComponent<Canvas>();
            group = root.gameObject.AddComponent<CanvasGroup>();

            var sprite = style.RankIcon(EnemyRank.Boss);
            icon = UIKit.Solid(root, "Icon", style.RankColor(EnemyRank.Boss));
            icon.raycastTarget = false;
            UIKit.Stretch(icon.rectTransform);
            if (sprite != null)
            {
                icon.sprite = sprite;
                icon.preserveAspect = true;
            }
            else icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            distanceLabel = UIKit.Text(root, "Distance", style, "", style.bodySize, style.text, TextAlignmentOptions.Top, role: TextRole.Number);
            distanceLabel.raycastTarget = false;
            float half = (TextWidth - IconSize) * 0.5f;
            UIKit.Anchor(distanceLabel.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(-half, -30f), new Vector2(half, -4f));
            root.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            Vector3 at = Vector3.zero;
            bool show = GameSettings.BossMarker.Value && cam != null && run != null && run.Current == RunManager.State.Running
                        && run.Space != null && run.Space.TryGetBossWaypoint(out at);
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            Place(cam, at);
            float aiming = aim != null && GameSettings.FadeBossMarkerWhileAiming.Value ? aim.Blend : 0f;
            group.alpha = Mathf.Lerp(1f, AimingAlpha, aiming);
            Vector3 flat = at - AITargets.FeetOf(AITargets.Player);
            flat.y = 0f;
            int metres = Mathf.RoundToInt(flat.magnitude);
            if (metres == shownMetres) return;
            shownMetres = metres;
            distanceLabel.text = metres + " m";
        }

        private void Place(Camera cam, Vector3 at)
        {
            float px = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
            var min = new Vector2(SideMargin, BottomMargin) * px;
            var max = new Vector2(Screen.width - SideMargin * px, Screen.height - TopMargin * px);
            Vector3 screen = cam.WorldToScreenPoint(at);
            var p = new Vector2(screen.x, screen.y);

            bool inView = screen.z > 0f && p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y;
            if (!inView)
            {
                // From the camera's own axes, so it stays steady when the boss is behind
                Vector3 local = cam.transform.InverseTransformPoint(at);
                var dir = new Vector2(local.x, local.y);
                // Behind: along the bottom edge, on the side to turn to
                if (local.z < 0f) dir.y = -Mathf.Max(Mathf.Abs(local.y), -local.z);
                if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
                Vector2 centre = (min + max) * 0.5f;
                Vector2 half = (max - min) * 0.5f;
                float reach = Mathf.Min(half.x / Mathf.Max(0.0001f, Mathf.Abs(dir.x)), half.y / Mathf.Max(0.0001f, Mathf.Abs(dir.y)));
                p = centre + dir * reach;
            }

            var uiCam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, p, uiCam, out var spot)) root.localPosition = spot;
        }
    }
}
