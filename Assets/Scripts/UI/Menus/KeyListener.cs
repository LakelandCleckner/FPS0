using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Combat.UI
{
    // Waits for the next key or mouse button for a key setting, or controller button for a button setting. The page takes no input meanwhile.
    public sealed class KeyListener
    {
        // A controller has no button left to cancel with, so waiting for one ends by itself
        private const float ButtonWait = 6f;

        private CanvasGroup page;
        private GameObject cover;
        private SettingRow row;
        private int slot, openedFrame;
        private float openedAt;
        private bool done;
        private ButtonControl taken;

        public bool IsOpen => cover != null;

        public void Open(RectTransform root, CanvasGroup page, SettingRow row, int slot)
        {
            if (IsOpen) return;
            this.page = page;
            this.row = row;
            this.slot = slot;
            openedFrame = Time.frameCount;
            openedAt = Time.unscaledTime;
            done = false;
            taken = null;
            MenuParts.ClearFocus();
            page.interactable = false;
            var image = UIKit.Solid(root, "Cover", Color.clear);
            image.raycastTarget = true;
            UIKit.Stretch(image.rectTransform);
            cover = image.gameObject;
            row.Listening = slot;
        }

        public void Close()
        {
            if (!IsOpen) return;
            row.Listening = -1;
            cover.SetActive(false);
            UIKit.Destroy(cover);
            cover = null;
            if (page != null) page.interactable = true;
            MenuParts.Focus(row);
        }

        public void Tick()
        {
            // The press that opened it doesn't count
            if (Time.frameCount == openedFrame) return;
            if (done)
            {
                // Let go first, or the new key would also work the menu
                if (taken == null || !taken.isPressed) Close();
                return;
            }

            if (row.Setting is ButtonSetting button) TickButton(button);
            else TickKey((KeySetting)row.Setting);
        }

        private void TickKey(KeySetting setting)
        {
            var keys = Keyboard.current;
            var pad = Gamepad.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame && !setting.IsPause) Finish(keys.escapeKey);
            else if (pad != null && pad.buttonEast.wasPressedThisFrame) Finish(pad.buttonEast);
            else if (pad != null && pad.startButton.wasPressedThisFrame) Finish(pad.startButton);
            else if (keys != null && keys.deleteKey.wasPressedThisFrame)
            {
                setting.ClearKey(slot);
                Finish(keys.deleteKey);
            }
            else if (Pressed(setting, out string path, out var control))
            {
                setting.SetKey(slot, path);
                Finish(control);
            }
        }

        private void TickButton(ButtonSetting setting)
        {
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) Finish(keys.escapeKey);
            else if (keys != null && keys.deleteKey.wasPressedThisFrame)
            {
                setting.Value = "";
                Finish(keys.deleteKey);
            }
            else if (ButtonPressed(out string path, out var control))
            {
                setting.Value = path;
                Finish(control);
            }
            else if (Time.unscaledTime - openedAt > ButtonWait) Finish(null);
        }

        private void Finish(ButtonControl control)
        {
            taken = control;
            done = true;
            row.Listening = -1;
        }

        private static bool ButtonPressed(out string path, out ButtonControl control)
        {
            foreach (var pad in Gamepad.all)
                foreach (var p in ButtonNames.Paths)
                {
                    control = pad.TryGetChildControl<ButtonControl>(ButtonNames.ControlOf(p));
                    if (control == null || !control.wasPressedThisFrame) continue;
                    path = p;
                    return true;
                }
            path = null;
            control = null;
            return false;
        }

        private static bool Pressed(KeySetting setting, out string path, out ButtonControl control)
        {
            path = null;
            control = null;
            var keys = Keyboard.current;
            if (keys != null)
                foreach (var key in keys.allKeys)
                {
                    // The Windows keys belong to Windows
                    if (key == null || !key.wasPressedThisFrame || key == keys.leftMetaKey || key == keys.rightMetaKey) continue;
                    path = "<Keyboard>/" + key.name;
                    control = key;
                    return true;
                }

            var mouse = Mouse.current;
            if (mouse == null) return false;
            foreach (var button in new[] { mouse.leftButton, mouse.rightButton, mouse.middleButton, mouse.backButton, mouse.forwardButton })
            {
                if (!button.wasPressedThisFrame) continue;
                path = "<Mouse>/" + button.name;
                control = button;
                return true;
            }

            // In menus the wheel scrolls
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel == 0f || setting.When != KeyTime.Playing) return false;
            path = wheel > 0f ? "<Mouse>/scroll/up" : "<Mouse>/scroll/down";
            return true;
        }
    }
}
