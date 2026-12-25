using System;
using UnityEngine;

namespace Combat.UI
{
    // Confirm card in the middle of a full-screen menu. The page behind it is dimmed and off until it closes.
    public sealed class MenuDialog
    {
        private GameObject cover;
        private CanvasGroup page;
        private Component returnTo;

        public bool IsOpen => cover != null;
        // Cancel, so Enter pressed twice doesn't confirm.
        public UITile First { get; private set; }

        public void Show(RectTransform root, CanvasGroup page, UIStyleSO style, string title, string body, string confirm, Color color,
                         Action onConfirm, Component returnTo, string cancel = "Cancel", string other = null, Action onOther = null)
        {
            if (IsOpen) return;
            this.page = page;
            this.returnTo = returnTo;
            page.interactable = false;

            var dim = UIKit.Solid(root, "Cover", new Color(0f, 0f, 0f, 0.65f));
            dim.raycastTarget = true;
            UIKit.Stretch(dim.rectTransform);
            cover = dim.gameObject;

            var card = UIDialog.Confirm(dim.rectTransform, style, title, body, confirm, color, () => { Close(); onConfirm(); }, Close, 620f,
                                        cancel, other, () => { Close(); onOther(); });
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            First = card.GetComponentInChildren<UITile>();
            MenuParts.Focus(First);
        }

        public void Close()
        {
            if (!IsOpen) return;
            MenuParts.ClearFocus();
            cover.SetActive(false);
            UIKit.Destroy(cover);
            cover = null;
            First = null;
            if (page != null) page.interactable = true;
            MenuParts.Focus(returnTo);
        }
    }
}
