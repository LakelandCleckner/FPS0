using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Combat.UI
{
    // One slider of the color picker, drawn over the colors it goes through. Left and right move it.
    public class ColorBar : UITile
    {
        public const float Height = 52f;
        public const float LabelShare = 0.28f;
        private const float NumberWidth = 84f;
        private const float KnobWidth = 10f;

        private readonly HeldSteps steps = new HeldSteps();
        private UIGradient[] parts;
        private RectTransform knob;
        private TMP_Text number;
        private float max, value;
        private string unit;
        private bool wraps;

        public event Action<float> Moved;

        // parts = how many stretches between two colors it has. Wraps: past one end comes the other.
        public static ColorBar Make(Transform parent, UIStyleSO s, string label, float max, string unit, int parts, bool wraps = false)
        {
            var fill = UIKit.Solid(parent, "Bar_" + label, s.tile);
            UIKit.Size(fill, height: Height);
            var mark = UIKit.Solid(fill.transform, "Mark", s.accent);
            UIKit.Anchor(mark.rectTransform, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(3f, 0f));

            var bar = fill.gameObject.AddComponent<ColorBar>();
            bar.max = max;
            bar.unit = unit;
            bar.wraps = wraps;
            bar.Setup(fill, null, mark, s.tile, s.tileHover, s.accent, s.accent);
            bar.Build(s, label, parts);
            return bar;
        }

        // One color more than it has parts, from left to right.
        public void Show(float value, params Color[] colors)
        {
            this.value = value;
            number.text = Mathf.RoundToInt(value) + unit;
            knob.anchorMin = knob.anchorMax = new Vector2(value / max, 0.5f);
            for (int i = 0; i < parts.Length; i++) parts[i].Set(colors[i], colors[i + 1], true);
        }

        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Left) Step(-1);
            else if (e.moveDir == MoveDirection.Right) Step(1);
            else base.OnMove(e);
        }

        private void Step(int by)
        {
            float next = Mathf.Round(value) + by * steps.Next();
            Moved?.Invoke(wraps ? Mathf.Repeat(next, max) : Mathf.Clamp(next, 0f, max));
        }

        private void Build(UIStyleSO s, string label, int count)
        {
            var name = UIKit.Text(transform, "Name", s, label, MenuParts.TextSize, s.text);
            UIKit.Anchor(name.rectTransform, Vector2.zero, new Vector2(LabelShare, 1f), new Vector2(20f, 0f), Vector2.zero);

            var hit = UIKit.Solid(transform, "Bar", Color.clear);
            hit.raycastTarget = true;
            UIKit.Anchor(hit.rectTransform, new Vector2(LabelShare, 0f), Vector2.one, new Vector2(KnobWidth, 0f), new Vector2(-NumberWidth - KnobWidth, 0f));
            hit.gameObject.AddComponent<DragBar>().Moved += t => Moved?.Invoke(Mathf.Round(t * max));

            parts = new UIGradient[count];
            for (int i = 0; i < count; i++)
            {
                var part = UIKit.Solid(hit.transform, "Part_" + i, Color.white);
                UIKit.Anchor(part.rectTransform, new Vector2((float)i / count, 0.5f), new Vector2((i + 1f) / count, 0.5f), new Vector2(0f, -10f), new Vector2(0f, 10f));
                parts[i] = UIKit.Gradient(part, Color.white, Color.white, true);
            }

            // Dark around light, so it shows on every color
            var edge = UIKit.Solid(hit.transform, "Knob", new Color(0f, 0f, 0f, 0.85f));
            knob = edge.rectTransform;
            UIKit.Anchor(knob, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-KnobWidth * 0.5f, -17f), new Vector2(KnobWidth * 0.5f, 17f));
            UIKit.Stretch(UIKit.Solid(knob, "Middle", Color.white).rectTransform, 2f, 2f, 2f, 2f);

            number = UIKit.Text(transform, "Number", s, "", MenuParts.TextSize, s.text, TextAlignmentOptions.Center, role: TextRole.Number);
            UIKit.Anchor(number.rectTransform, new Vector2(1f, 0f), Vector2.one, new Vector2(-NumberWidth, 0f), Vector2.zero);
        }
    }
}
