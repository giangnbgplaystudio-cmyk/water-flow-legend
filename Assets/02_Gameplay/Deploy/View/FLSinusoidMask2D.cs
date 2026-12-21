using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Tank liquid (FlowLegend/Sinusoid2D, animated mesh): its baked visibility mask covers <see cref="localRect"/>
    /// around the renderer's world position. Writes the world rect (_Mask2DRect) through a property block, so the same
    /// piece prefab works wherever it is placed (not rotated / scaled: the mask is axis aligned).
    /// </summary>
    [ExecuteAlways]
    public class FLSinusoidMask2D : MonoBehaviour
    {
        public Rect localRect = new Rect(0f, 0f, 1f, 1f);
        static readonly int RectId = Shader.PropertyToID("_Mask2DRect");
        MaterialPropertyBlock _mpb;
        Vector3 _applied = new Vector3(float.NaN, 0f, 0f);

        void OnEnable() { _applied.x = float.NaN; Apply(); }
        void LateUpdate() { if (transform.position != _applied) Apply(); }

        public void Apply()
        {
            var r = GetComponent<Renderer>();
            if (!r) return;
            _mpb ??= new MaterialPropertyBlock();
            var p = transform.position;
            r.GetPropertyBlock(_mpb);
            _mpb.SetVector(RectId, new Vector4(p.x + localRect.x, p.y + localRect.y, localRect.width, localRect.height));
            r.SetPropertyBlock(_mpb);
            _applied = p;
        }
    }
}
