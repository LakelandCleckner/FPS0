using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.UI
{
    // Every tick of a bar in one mesh. Positions are measured from the rect's left edge; minor ticks hang from the top.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BarTicks : MaskableGraphic
    {
        private struct Tick
        {
            public float X, Width;
            public bool Major;
        }

        private readonly List<Tick> ticks = new List<Tick>();
        private float minorHeight = 0.5f;
        private int shown;

        private BarTicks()
        {
            useLegacyMeshGeneration = false;
        }

        // How many to draw, counted from the left
        public int Shown
        {
            get => shown;
            set
            {
                if (shown == value) return;
                shown = value;
                SetVerticesDirty();
            }
        }

        public void Clear(float minorHeight)
        {
            this.minorHeight = minorHeight;
            ticks.Clear();
            SetVerticesDirty();
        }

        // Add in left to right order
        public void Add(float x, float width, bool major) => ticks.Add(new Tick { X = x, Width = width, Major = major });

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            Color32 c = color;
            int count = Mathf.Min(shown, ticks.Count);
            for (int i = 0; i < count; i++)
            {
                var t = ticks[i];
                float x0 = r.xMin + t.X;
                float x1 = x0 + t.Width;
                float y0 = t.Major ? r.yMin : r.yMax - r.height * minorHeight;
                int v = vh.currentVertCount;
                vh.AddVert(new Vector3(x0, y0), c, new Vector4(0f, 0f));
                vh.AddVert(new Vector3(x0, r.yMax), c, new Vector4(0f, 1f));
                vh.AddVert(new Vector3(x1, r.yMax), c, new Vector4(1f, 1f));
                vh.AddVert(new Vector3(x1, y0), c, new Vector4(1f, 0f));
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v + 2, v + 3, v);
            }
        }
    }
}
