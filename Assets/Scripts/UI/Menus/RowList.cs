using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Combat.UI
{
    // One row of a RowList. It is used again for other items while the list scrolls, so Show has to set everything.
    public abstract class ListRow : MonoBehaviour
    {
        // -1 while it shows nothing
        public int Index { get; set; } = -1;
        public abstract void Show(int index, bool picked);
    }

    // A scrolling list of any length that only has the rows on screen. The list holds the focus itself and marks one row as picked,
    // which the move keys, Page Up, Page Down, Home, End and the pointer change.
    public sealed class RowList : Selectable, ISubmitHandler
    {
        private const float BarWidth = 4f;
        private const float ShortestBar = 40f;
        // Room for the bar
        private const float RightSide = 18f;

        private float rowHeight, step;
        private Func<Transform, ListRow> make;
        private ScrollRect scroll;
        private RectTransform view, content, bar;
        private Image barImage;
        private ListRow[] rows = new ListRow[0];
        private bool stale;
        private bool showPicked = true;

        public int Count { get; private set; }
        // -1 when the list is empty
        public int Picked { get; private set; } = -1;

        // Off while something outside the list is lit instead.
        public bool ShowPicked
        {
            get => showPicked;
            set { stale |= showPicked != value; showPicked = value; }
        }

        // Submit on the picked row.
        public event Action<int> Submitted;
        // The pointer moved over a row.
        public event Action Pointed;

        public static RowList Make(RectTransform area, UIStyleSO style, float rowHeight, float gap, Func<Transform, ListRow> make)
        {
            var list = area.gameObject.AddComponent<RowList>();
            list.transition = Transition.None;
            list.rowHeight = rowHeight;
            list.step = rowHeight + gap;
            list.make = make;

            list.view = UIKit.Stretch(UIKit.Node(area, "Viewport"), right: RightSide);
            list.view.gameObject.AddComponent<RectMask2D>();
            // Takes the wheel between rows too
            list.view.gameObject.AddComponent<Image>().color = Color.clear;
            list.content = UIKit.Node(list.view, "Content");
            list.content.pivot = new Vector2(0.5f, 1f);
            UIKit.Anchor(list.content, new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
            list.scroll = area.gameObject.AddComponent<ScrollRect>();
            list.scroll.viewport = list.view;
            list.scroll.content = list.content;
            list.scroll.horizontal = false;
            list.scroll.movementType = ScrollRect.MovementType.Clamped;
            list.scroll.scrollSensitivity = 30f;

            list.barImage = UIKit.Solid(area, "Bar", style.textFaint);
            list.bar = list.barImage.rectTransform;
            list.bar.anchorMin = list.bar.anchorMax = list.bar.pivot = Vector2.one;
            return list;
        }

        // New contents. The scroll position stays where it can.
        public void Fill(int count, int picked)
        {
            Count = count;
            Picked = count == 0 ? -1 : Mathf.Clamp(picked, 0, count - 1);
            content.sizeDelta = new Vector2(0f, Mathf.Max(0f, count * step - (step - rowHeight)));
            KeepInside();
            stale = true;
        }

        public void Pick(int index, bool show = true)
        {
            if (Count == 0) return;
            index = Mathf.Clamp(index, 0, Count - 1);
            if (index != Picked) stale = true;
            Picked = index;
            if (show) ScrollTo(index);
        }

        // Call while the list may take keys.
        public void Tick()
        {
            var keys = Keyboard.current;
            if (keys == null || Count == 0) return;
            int page = Mathf.Max(1, Mathf.FloorToInt(view.rect.height / step));
            if (keys.pageDownKey.wasPressedThisFrame) Jump(Picked + page);
            else if (keys.pageUpKey.wasPressedThisFrame) Jump(Picked - page);
            else if (keys.homeKey.wasPressedThisFrame) Jump(0);
            else if (keys.endKey.wasPressedThisFrame) Jump(Count - 1);
        }

        private void Jump(int index)
        {
            Pick(index);
            MenuParts.Focus(this);
        }

        // Up from the first row leaves the list, through the navigation the screen gave it.
        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Down && Picked >= 0) { Pick(Picked + 1); e.Use(); }
            else if (e.moveDir == MoveDirection.Up && Picked > 0) { Pick(Picked - 1); e.Use(); }
            else base.OnMove(e);
        }

        public override void OnSelect(BaseEventData e)
        {
            base.OnSelect(e);
            stale = true;
            // A click picks through the pointer; don't move the row away from under it
            if (Picked >= 0 && !(e is PointerEventData)) ScrollTo(Picked);
        }

        public override void OnDeselect(BaseEventData e)
        {
            base.OnDeselect(e);
            stale = true;
        }

        public void OnSubmit(BaseEventData e)
        {
            if (IsInteractable() && Picked >= 0) Submitted?.Invoke(Picked);
        }

        // ------------------------------------------------------------------ rows

        private void LateUpdate()
        {
            if (content == null) return;
            FollowPointer();
            ShowRows();
            ShowBar();
        }

        // Only when the pointer or the wheel moved, so scrolling with the keys doesn't pick what happens to be under it.
        private void FollowPointer()
        {
            var mouse = Mouse.current;
            if (mouse == null || Count == 0 || !IsInteractable()) return;
            if (mouse.delta.ReadValue() == Vector2.zero && mouse.scroll.ReadValue() == Vector2.zero) return;
            Vector2 at = mouse.position.ReadValue();
            if (!RectTransformUtility.RectangleContainsScreenPoint(view, at)) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(content, at, null, out var local);
            float down = -local.y;
            int index = Mathf.FloorToInt(down / step);
            // Not in the gap between two rows, or under the last one
            if (index < 0 || index >= Count || down - index * step > rowHeight) return;
            Pick(index, show: false);
            Pointed?.Invoke();
        }

        private void ShowRows()
        {
            int needed = Mathf.CeilToInt(view.rect.height / step) + 1;
            if (rows.Length < needed) AddRows(needed);

            // Rows show only while they are on screen; a row keeps its item until another one needs it
            int first = Mathf.Max(0, Mathf.FloorToInt(content.anchoredPosition.y / step));
            for (int i = first; i < first + rows.Length; i++)
            {
                var row = rows[i % rows.Length];
                bool used = i < Count;
                if (row.gameObject.activeSelf != used) row.gameObject.SetActive(used);
                if (!used) { row.Index = -1; continue; }
                if (row.Index == i && !stale) continue;
                row.Index = i;
                ((RectTransform)row.transform).anchoredPosition = new Vector2(0f, -i * step);
                row.Show(i, showPicked && i == Picked);
            }
            stale = false;
        }

        private void AddRows(int needed)
        {
            int had = rows.Length;
            Array.Resize(ref rows, needed);
            for (int i = had; i < needed; i++)
            {
                rows[i] = make(content);
                var rt = (RectTransform)rows[i].transform;
                rt.pivot = new Vector2(0.5f, 1f);
                UIKit.Anchor(rt, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -rowHeight), Vector2.zero);
            }
            stale = true;
        }

        // ------------------------------------------------------------------ scrolling

        private float Hidden => Mathf.Max(0f, content.rect.height - view.rect.height);

        private void ScrollTo(int index)
        {
            float top = index * step, y = content.anchoredPosition.y;
            if (top < y) y = top;
            else if (top + rowHeight > y + view.rect.height) y = top + rowHeight - view.rect.height;
            MoveTo(y);
        }

        private void KeepInside() => MoveTo(content.anchoredPosition.y);

        private void MoveTo(float y)
        {
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, Hidden));
            scroll.velocity = Vector2.zero;
        }

        private void ShowBar()
        {
            float height = view.rect.height;
            barImage.enabled = Hidden > 0f;
            if (!barImage.enabled) return;
            float length = Mathf.Max(ShortestBar, height * height / content.rect.height);
            bar.sizeDelta = new Vector2(BarWidth, length);
            bar.anchoredPosition = new Vector2(0f, -(height - length) * Mathf.Clamp01(content.anchoredPosition.y / Hidden));
        }
    }
}
