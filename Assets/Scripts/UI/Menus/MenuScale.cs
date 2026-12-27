using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Combat.UI
{
    // Makes a menu's canvas follow the player's menu size, and its text the text size.
    public class MenuScale : MonoBehaviour
    {
        private CanvasScaler scaler;
        private Vector2 normalResolution;
        private float largest;
        private float shown = 100f;

        // largest = the size in percent past which this menu no longer fits.
        public static void Follow(CanvasScaler scaler, float largest = float.MaxValue)
        {
            var scale = scaler.gameObject.AddComponent<MenuScale>();
            scale.scaler = scaler;
            scale.normalResolution = scaler.referenceResolution;
            scale.largest = largest;
            scale.Show();
            MenuText.Follow(scaler.gameObject);
        }

        private void Update()
        {
            // The slider would move away from the pointer while it is dragged
            if (Mouse.current != null && Mouse.current.leftButton.isPressed) return;
            Show();
        }

        private void Show()
        {
            float size = Mathf.Min(GameSettings.MenuSize.Value, largest);
            if (size == shown) return;
            shown = size;
            scaler.referenceResolution = normalResolution * (100f / size);
        }
    }
}
