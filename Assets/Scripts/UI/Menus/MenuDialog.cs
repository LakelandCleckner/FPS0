using System;
using TMPro;
using UnityEngine;

namespace Combat.UI
{
    // Confirm card in the middle of a full-screen menu. The page behind it is dimmed and off until it closes.
    public sealed class MenuDialog
    {
        private GameObject cover;
        private CanvasGroup page;
        private Component returnTo;
        private Action onCancel;
        private TMP_Text bodyText;

        public bool IsOpen => cover != null;
        // Cancel, so Enter pressed twice doesn't confirm.
        public UITile First { get; private set; }
        public string Body { set => bodyText.text = value; }

        public void Show(RectTransform root, CanvasGroup page, UIStyleSO style, string title, string body, string confirm, Color color,
                         Action onConfirm, Component returnTo, string cancel = "Cancel", string other = null, Action onOther = null, Action onCancel = null)
        {
            if (IsOpen) return;
            this.page = page;
            this.returnTo = returnTo;
            this.onCancel = onCancel;
            page.interactable = false;

            var dim = UIKit.Solid(root, "Cover", new Color(0f, 0f, 0f, 0.65f));
            dim.raycastTarget = true;
            UIKit.Stretch(dim.rectTransform);
            cover = dim.gameObject;

            var card = UIDialog.Confirm(dim.rectTransform, style, title, body, confirm, color, () => { Close(); onConfirm(); }, Cancel, 620f,
                                        cancel, other, () => { Close(); onOther(); });
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            bodyText = card.Find("Body").GetComponent<TMP_Text>();
            First = card.GetComponentInChildren<UITile>();
            MenuParts.Focus(First);
        }

        // What the cancel button does.
        public void Cancel()
        {
            var then = onCancel;
            Close();
            then?.Invoke();
        }

        public void Close()
        {
            if (!IsOpen) return;
            MenuParts.ClearFocus();
            cover.SetActive(false);
            UIKit.Destroy(cover);
            cover = null;
            onCancel = null;
            First = null;
            if (page != null) page.interactable = true;
            MenuParts.Focus(returnTo);
        }
    }
}
