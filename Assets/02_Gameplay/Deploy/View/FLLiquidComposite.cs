using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Port of CameraLiquidRender (metaball liquid pass). RECOVERED structure (Initialize @0x105B814, TagManager tags
    /// "EffectCamera" / "Metaball_liquid"): an effect camera renders the Water layer (4, VFX_Liquid_Particle) into a
    /// RenderTexture that a quad shows over the game view. ESTIMATED: the field / threshold materials (not in the rip);
    /// here the field is accumulated additively (FlowLegend/LiquidField) and thresholded in OnRenderImage
    /// (Hidden/FlowLegend/LiquidComposite), so drops close to each other merge into one blob / puddle line.
    /// Lives on the gameplay camera; the gameplay camera stops drawing layer 4 itself.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FLLiquidComposite : MonoBehaviour
    {
        public const int WaterLayer = 4;
        public Material composite;
        Camera _main, _fx;
        RenderTexture _rt;
        static readonly int LiquidTexId = Shader.PropertyToID("_LiquidTex");

        public static FLLiquidComposite Attach(Camera cam, Material compositeMat)
        {
            if (!cam || !compositeMat) return null;
            var c = cam.GetComponent<FLLiquidComposite>();
            if (!c) c = cam.gameObject.AddComponent<FLLiquidComposite>();
            c.composite = compositeMat;
            return c;
        }

        void OnEnable()
        {
            _main = GetComponent<Camera>();
            _main.cullingMask &= ~(1 << WaterLayer);
            if (!_fx)
            {
                var go = new GameObject("LiquidEffectCamera");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(transform, false);
                _fx = go.AddComponent<Camera>();
                _fx.enabled = false;   // rendered manually right before the composite needs it
            }
        }

        void OnDisable()
        {
            if (_main) _main.cullingMask |= 1 << WaterLayer;
            Release();
        }

        void OnDestroy()
        {
            Release();
            if (_fx) Destroy(_fx.gameObject);
        }

        void Release()
        {
            if (_rt) { _rt.Release(); Destroy(_rt); _rt = null; }
        }

        void EnsureRT(int w, int h)
        {
            if (_rt && _rt.width == w && _rt.height == h) return;
            Release();
            var fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            _rt = new RenderTexture(w, h, 0, fmt) { name = "LiquidField", filterMode = FilterMode.Bilinear };
            _rt.Create();
        }

        void OnPreCull()
        {
            if (!_fx || !_main) return;
            int w = _main.pixelWidth, h = _main.pixelHeight;
            if (w <= 0 || h <= 0) return;
            EnsureRT(w, h);
            _fx.CopyFrom(_main);
            _fx.cullingMask = 1 << WaterLayer;
            _fx.clearFlags = CameraClearFlags.SolidColor;
            _fx.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _fx.targetTexture = _rt;
            _fx.allowMSAA = false; _fx.allowHDR = false;
            _fx.rect = new Rect(0f, 0f, 1f, 1f);
            _fx.Render();
            _fx.targetTexture = null;
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (!composite || !_rt) { Graphics.Blit(src, dst); return; }
            composite.SetTexture(LiquidTexId, _rt);
            Graphics.Blit(src, dst, composite);
        }
    }
}
