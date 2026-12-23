using UnityEngine;
using UnityEngine.UI;

namespace WaterFlow
{
    /// <summary>Soft rays of light turning slowly behind the picture of the PERFECT card: wedges that fade out to the tip.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class LightRays : MaskableGraphic
    {
        public int rays = 11;
        public float radius = 1050f, turnPerSec = 14f, delay = 0.75f, fadeIn = 0.4f;
        float _time;

        void Update()
        {
            _time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            canvasRenderer.SetAlpha(Mathf.Clamp01((_time - delay) / fadeIn));
            transform.localRotation = Quaternion.Euler(0f, 0f, -turnPerSec * _time);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _time = 0f;
            canvasRenderer.SetAlpha(0f);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Color clear = color; clear.a = 0f;
            for (int i = 0; i < rays; i++)
            {
                // uneven widths and lengths, the same every time
                float a = (i + 0.35f * Mathf.Sin(i * 2.4f)) * Mathf.PI * 2f / rays, w = 0.10f + 0.07f * Mathf.Sin(i * 1.7f), len = radius * (0.85f + 0.15f * Mathf.Cos(i * 3.1f));
                int v = vh.currentVertCount;
                vh.AddVert(Vector3.zero, color, Vector4.zero);
                vh.AddVert(Dir(a - w) * len, clear, Vector4.zero);
                vh.AddVert(Dir(a) * len * 0.55f, new Color(color.r, color.g, color.b, color.a * 0.55f), Vector4.zero);
                vh.AddVert(Dir(a) * len, clear, Vector4.zero);
                vh.AddVert(Dir(a + w) * len, clear, Vector4.zero);
                vh.AddTriangle(v, v + 1, v + 2); vh.AddTriangle(v + 1, v + 3, v + 2);
                vh.AddTriangle(v, v + 2, v + 4); vh.AddTriangle(v + 2, v + 3, v + 4);
            }
        }

        static Vector3 Dir(float a) => new Vector3(Mathf.Cos(a), Mathf.Sin(a));
    }
}
