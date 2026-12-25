using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Combat.UI
{
    // Reports where along its width it is pressed or dragged, 0 to 1.
    public class DragBar : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler
    {
        public event Action<float> Moved;

        public void OnPointerDown(PointerEventData e) => Report(e);
        public void OnDrag(PointerEventData e) => Report(e);
        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;

        private void Report(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var at)) return;
            Moved?.Invoke(Mathf.InverseLerp(rt.rect.xMin, rt.rect.xMax, at.x));
        }
    }
}
