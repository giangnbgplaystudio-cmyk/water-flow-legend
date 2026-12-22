using UnityEngine;

namespace FlowLegend
{
    /// <summary>o_line glow around a socket while its coupler blinks (FLConnectorBlink on the parent renderer).</summary>
    public class FLSocketGlow : MonoBehaviour
    {
        public SpriteRenderer glow;
        FLConnectorBlink _blink;
        float _t;

        void LateUpdate()
        {
            if (!glow) return;
            if (!_blink && transform.parent) _blink = transform.parent.GetComponent<FLConnectorBlink>();
            bool on = _blink && _blink.isActiveAndEnabled && _blink.IsBlinking;
            if (on) _t += Time.deltaTime; else _t = 0f;
            glow.enabled = on;
            if (on) glow.color = new Color(1f, 1f, 1f, 0.65f + 0.35f * Mathf.Sin(_t * Mathf.PI * 2f));
        }
    }
}
