using TMPro;
using UnityEngine;
using Combat.Interaction;

namespace Combat.UI
{
    // "[F] Choose tier" under the crosshair while the player looks at something usable.
    [RequireComponent(typeof(RectTransform))]
    public class InteractPrompt : MonoBehaviour
    {
        [SerializeField] private UIStyleSO style;
        [Tooltip("Found in the scene if empty.")]
        [SerializeField] private Interactor interactor;

        [Header("Layout")]
        [SerializeField] private float height = 36f;
        [SerializeField] private float sidePadding = 18f;
        [Tooltip("Distance below the crosshair.")]
        [SerializeField] private float drop = 90f;

        private RectTransform root;
        private TMP_Text label;
        private Interactable shown;

        private void Start()
        {
            if (interactor == null) interactor = FindFirstObjectByType<Interactor>();
            Build();
        }

        private void OnEnable() => ActiveDevice.Changed += ShowAgain;
        private void OnDisable() => ActiveDevice.Changed -= ShowAgain;

        // The key has another name now.
        private void ShowAgain()
        {
            if (root == null) return;
            shown = null;
            root.gameObject.SetActive(false);
        }

        private void Build()
        {
            if (style == null) return;
            var box = UIKit.Box(transform, "Prompt", style, style.panel, true, style.panelBorder, small: true);
            root = box.rectTransform;
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = new Vector2(0f, -drop);
            label = UIKit.Text(root, "Text", style, "", style.bodySize, style.text, TextAlignmentOptions.Center);
            label.enableAutoSizing = false;
            UIKit.Stretch(label.rectTransform);
            root.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (root == null) return;
            var target = interactor != null ? interactor.Target : null;
            if (target == shown) return;
            shown = target;
            root.gameObject.SetActive(target != null);
            if (target == null) return;

            string key = ColorUtility.ToHtmlStringRGB(style.accent);
            label.text = $"<color=#{key}>[{interactor.KeyName}]</color> {target.Prompt}";
            root.sizeDelta = new Vector2(label.GetPreferredValues(label.text).x + sidePadding * 2f, height);
        }
    }
}
