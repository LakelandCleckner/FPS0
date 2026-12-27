using TMPro;
using UnityEngine;

namespace Combat.UI
{
    // Makes all text on a menu's canvas follow the player's text size.
    public class MenuText : MonoBehaviour
    {
        private float shown = 1f;

        public static void Follow(GameObject canvas) => canvas.AddComponent<MenuText>();

        // What text made under this parent is multiplied by; 1 outside menus.
        public static float Scale(Transform parent)
        {
            var menu = parent != null ? parent.GetComponentInParent<MenuText>(true) : null;
            return menu != null ? menu.shown : 1f;
        }

        private void Awake()
        {
            GameSettings.TextSize.Changed += Show;
            Show();
        }

        private void OnDestroy() => GameSettings.TextSize.Changed -= Show;

        private void Show()
        {
            float next = GameSettings.TextSize.Value / 100f;
            if (next == shown) return;
            float by = next / shown;
            shown = next;
            foreach (var text in GetComponentsInChildren<TMP_Text>(true))
            {
                // Smallest first when shrinking, so it never passes the largest
                if (by < 1f) text.fontSizeMin *= by;
                text.fontSizeMax *= by;
                if (by > 1f) text.fontSizeMin *= by;
                text.fontSize *= by;
            }
        }
    }
}
