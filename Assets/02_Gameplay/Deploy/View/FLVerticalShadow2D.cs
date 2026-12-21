using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// 2D scene: the vertical shadow of a hose cap (Playgendary/Unlit_Outline_VerticalShadows pass 0 = the cap mesh in
    /// the shadow colour moved by (0, _OutlineRange) in WORLD space). The child sprite is the cap silhouette, so it turns
    /// and scales with the cap (drag rotation, snap, blink pulse), while its offset stays straight down like in 3D.
    /// Visible only while the cap is.
    /// </summary>
    public class FLVerticalShadow2D : MonoBehaviour
    {
        public SpriteRenderer source;
        public Vector2 worldOffset = new Vector2(0f, -0.51f);
        SpriteRenderer _sr;

        void Awake() { _sr = GetComponent<SpriteRenderer>(); }

        void LateUpdate() { Apply(); }

        public void Apply()
        {
            var p = transform.parent;
            if (!p) return;
            var pp = p.position;
            transform.position = new Vector3(pp.x + worldOffset.x, pp.y + worldOffset.y, pp.z);
            if (!_sr) _sr = GetComponent<SpriteRenderer>();
            if (source && _sr && _sr.enabled != source.enabled) _sr.enabled = source.enabled;
        }
    }
}
