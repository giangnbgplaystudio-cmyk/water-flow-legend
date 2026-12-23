using UnityEngine;
using UnityEngine.UI;

namespace WaterFlow
{
    /// <summary>Plain coloured rectangle, top to bottom gradient, with an optional rectangular hole through which the game shows.</summary>
    public class HoleImage : Image
    {
        [Tooltip("Colour of the bottom edge; alpha 0 = one colour.")] public Color bottomColor = Color.clear;
        Rect _hole;

        /// <summary>Hole in local units; an empty rect closes it.</summary>
        public void SetHole(Rect hole)
        {
            if (_hole == hole) return;
            _hole = hole;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            bool open = _hole.width > 0f && _hole.height > 0f;
            float[] x = { r.xMin, r.xMin, r.xMax, r.xMax }, y = { r.yMin, r.yMin, r.yMax, r.yMax };
            if (open)
            {
                x[1] = Mathf.Clamp(_hole.xMin, r.xMin, r.xMax); x[2] = Mathf.Clamp(_hole.xMax, r.xMin, r.xMax);
                y[1] = Mathf.Clamp(_hole.yMin, r.yMin, r.yMax); y[2] = Mathf.Clamp(_hole.yMax, r.yMin, r.yMax);
            }
            var low = bottomColor.a > 0f ? bottomColor : color;
            low.a = color.a;
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                    vh.AddVert(new Vector3(x[i], y[j]), Color.Lerp(low, color, Mathf.InverseLerp(r.yMin, r.yMax, y[j])), Vector4.zero);
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    if (open && i == 1 && j == 1) continue;
                    int v = j * 4 + i;
                    vh.AddTriangle(v, v + 4, v + 5);
                    vh.AddTriangle(v, v + 5, v + 1);
                }
        }
    }
}
