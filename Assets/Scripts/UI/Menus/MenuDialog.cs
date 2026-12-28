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
        private Action confirmNow;

        public bool IsOpen => cover != null;
        // Cancel, so Enter pressed twice doesn't confirm.
        public UITile First { get; private set; }
        public string Body { set => bodyText.text = value; }

        public void Show(RectTransform root, CanvasGroup page, UIStyleSO style, string title, string body, string confirm, Color color,
                         Action onConfirm, Component returnTo, string cancel = "Cancel", string other = null, Action onOther = null, Action onCancel = null, Func<bool> ready = null)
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

            // Not ready: the dialog stays up
            confirmNow = () => { if (ready == null || ready()) { Close(); onConfirm(); } };
            var card = UIDialog.Confirm(dim.rectTransform, style, title, body, confirm, color, confirmNow, Cancel, 620f,
                                        cancel, other, () => { Close(); onOther(); });
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            bodyText = card.Find("Body").GetComponent<TMP_Text>();
            First = card.GetComponentInChildren<UITile>();
            MenuParts.Focus(First);
        }

        // Asks for a name instead, starting from the one given. Enter confirms, and an empty name is not taken.
        public void ShowName(RectTransform root, CanvasGroup page, UIStyleSO style, string title, string name, int longest, Func<char, bool> allowed,
                             string confirm, Component returnTo, Action<string> onConfirm)
        {
            if (IsOpen) return;
            TMP_InputField field = null;
            string typed = null;
            int openedFrame = Time.frameCount;
            Show(root, page, style, title, "", confirm, style.accent, () => onConfirm(typed), returnTo, ready: () =>
            {
                typed = field.text.Trim();
                // The Enter that opened the dialog doesn't count
                if (typed.Length > 0 && Time.frameCount > openedFrame + 1) return true;
                field.ActivateInputField();
                return false;
            });

            var body = bodyText.transform;
            field = MenuParts.Field(body.parent, style, "Name", TextAlignmentOptions.MidlineLeft);
            field.transform.SetSiblingIndex(body.GetSiblingIndex() + 1);
            body.gameObject.SetActive(false);
            UIKit.Size(field, height: 50f).layoutPriority = 2;
            field.characterLimit = longest;
            field.richText = false;
            field.onValidateInput = (_, _, c) => allowed(c) ? c : '\0';
            field.text = name;
            field.onSubmit.AddListener(_ => confirmNow());
            MenuParts.Focus(field);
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
            confirmNow = null;
            First = null;
            if (page != null) page.interactable = true;
            MenuParts.Focus(returnTo);
        }
    }
}
