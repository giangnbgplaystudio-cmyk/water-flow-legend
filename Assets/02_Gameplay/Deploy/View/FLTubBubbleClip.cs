using UnityEngine;

namespace FlowLegend
{
    /// <summary>Tub bubbles (VFX_Bubbles_Water, FlowLegend/SkinParticleClip material in the Tank_Water prefab): drawn only
    /// inside the tub (stencil 32) and below the liquid surface; the clip height follows this liquid node.</summary>
    public class FLTubBubbleClip : MonoBehaviour
    {
        public Transform piece;
        public float surfaceAboveNode;
        static readonly int ClipY = Shader.PropertyToID("_ClipMaxY");
        MaterialPropertyBlock _mpb;

        void LateUpdate()
        {
            if (!piece) return;
            float y = transform.position.y + surfaceAboveNode - 0.15f;
            foreach (var r in piece.GetComponentsInChildren<ParticleSystemRenderer>())
            {
                if (!r.name.StartsWith("VFX_Bubbles_Water")) continue;
                _mpb ??= new MaterialPropertyBlock();
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(ClipY, y);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
