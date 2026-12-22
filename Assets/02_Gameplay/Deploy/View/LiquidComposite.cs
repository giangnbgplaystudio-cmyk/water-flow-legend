using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Port of CameraLiquidRender (metaball liquid pass). RECOVERED structure (Initialize @0x105B814, TagManager tags
    /// "EffectCamera" / "Metaball_liquid"): an effect camera renders the Water layer (4, VFX_Liquid_Particle) into a
    /// RenderTexture that a quad shows over the game view. ESTIMATED: the field / threshold materials (not in the rip);
    /// here the field is accumulated additively (WaterFlow/LiquidField) and thresholded by the quad material
    /// (Hidden/WaterFlow/LiquidComposite), so drops close to each other merge into one blob / puddle line.
    /// The quad is sorted at the bottom of the Default layer: over the background, under the pipe art.
    /// Lives on the gameplay camera; the gameplay camera stops drawing layer 4 itself. The quad is only enabled while this
    /// camera renders.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class LiquidComposite : MonoBehaviour
    {
        public const int WaterLayer = 4;
        public Material composite;
        Camera _main, _fx;
        RenderTexture _rt;
        MeshRenderer _quad;
        Mesh _mesh;
        MaterialPropertyBlock _mpb;
        static readonly int LiquidTexId = Shader.PropertyToID("_LiquidTex");

        public static LiquidComposite Attach(Camera cam, Material compositeMat)
        {
            if (!cam || !compositeMat) return null;
            var c = cam.GetComponent<LiquidComposite>();
            if (!c) c = cam.gameObject.AddComponent<LiquidComposite>();
            c.composite = compositeMat;
            return c;
        }

        void OnEnable()
        {
            _main = GetComponent<Camera>();
            _main.cullingMask &= ~(1 << WaterLayer);
            _mpb ??= new MaterialPropertyBlock();
            if (!_fx)
            {
                var go = new GameObject("LiquidEffectCamera");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(transform, false);
                _fx = go.AddComponent<Camera>();
                _fx.enabled = false;   // rendered manually right before the main camera culls
            }
            if (!_mesh)
            {
                _mesh = new Mesh { name = "LiquidQuad", hideFlags = HideFlags.DontSave };
                _mesh.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
                _mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                _mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                _mesh.RecalculateBounds();
            }
            if (!_quad) _quad = CreateQuad("LiquidQuad");
            _quad.enabled = false;
        }

        MeshRenderer CreateQuad(string name)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.layer = 0;   // never the Water layer: the effect camera must not see it
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.sortingOrder = short.MinValue;
            r.enabled = false;
            return r;
        }

        void OnDisable()
        {
            if (_main) _main.cullingMask |= 1 << WaterLayer;
            if (_quad) _quad.enabled = false;
            Release();
        }

        void OnDestroy()
        {
            Release();
            if (_fx) Destroy(_fx.gameObject);
            if (_quad) Destroy(_quad.gameObject);
            if (_mesh) Destroy(_mesh);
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
            if (!_fx || !_main || !_quad) return;
            int w = _main.pixelWidth, h = _main.pixelHeight;
            if (w <= 0 || h <= 0 || !composite) return;
            EnsureRT(w, h);
            _fx.CopyFrom(_main);
            _fx.cullingMask = 1 << WaterLayer;
            _fx.clearFlags = CameraClearFlags.SolidColor;
            _fx.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _fx.allowMSAA = false; _fx.allowHDR = false;
            _fx.rect = new Rect(0f, 0f, 1f, 1f);
            _fx.targetTexture = _rt;
            _fx.Render();
            _fx.targetTexture = null;
            Place(_quad, _rt);
        }

        void OnPostRender()
        {
            if (_quad) _quad.enabled = false;
        }

        /// <summary>Quad = exactly this camera's view (follows FitCamera / resolution changes every frame).</summary>
        void Place(MeshRenderer r, RenderTexture rt)
        {
            if (r.sharedMaterial != composite) r.sharedMaterial = composite;
            _mpb.SetTexture(LiquidTexId, rt);
            r.SetPropertyBlock(_mpb);
            float d = Mathf.Lerp(_main.nearClipPlane, _main.farClipPlane, 0.5f);
            float hh = _main.orthographic ? _main.orthographicSize * 2f : 2f * d * Mathf.Tan(_main.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var t = r.transform;
            t.localPosition = new Vector3(0f, 0f, d);
            t.localRotation = Quaternion.identity;
            var ls = transform.lossyScale;
            t.localScale = new Vector3(hh * _main.aspect / Mathf.Max(1e-5f, Mathf.Abs(ls.x)), hh / Mathf.Max(1e-5f, Mathf.Abs(ls.y)), 1f);
            r.enabled = true;
        }
    }
}
