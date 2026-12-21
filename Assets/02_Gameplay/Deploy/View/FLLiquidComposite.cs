using System;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Port of CameraLiquidRender (metaball liquid pass). RECOVERED structure (Initialize @0x105B814, TagManager tags
    /// "EffectCamera" / "Metaball_liquid"): an effect camera renders the Water layer (4, VFX_Liquid_Particle) into a
    /// RenderTexture that a quad shows over the game view. ESTIMATED: the field / threshold materials (not in the rip);
    /// here the field is accumulated additively (FlowLegend/LiquidField) and thresholded by the quad material
    /// (Hidden/FlowLegend/LiquidComposite), so drops close to each other merge into one blob / puddle line.
    /// Two bands, each an RT + a camera-sized quad sorted like a sprite:
    ///  - back: every drop except the shower's, just below the segment's lowest pipe / connector / hose sprite
    ///    (over the rooms and background, under the pipe art: falling drops pass behind the pipes);
    ///  - front: the shower stream (FieldPass 1), on top of the level like the old full-screen composite (over the girl).
    /// Lives on the gameplay camera; the gameplay camera stops drawing layer 4 itself. The quads are only enabled while
    /// this camera renders, so other cameras (SegmentCamera of the result card) never see them.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FLLiquidComposite : MonoBehaviour
    {
        public const int WaterLayer = 4;
        public Material composite;
        public string frontSortingLayer = "FX";
        public int frontSortingOrder = short.MaxValue;

        /// <summary>Field pass about to render: 0 back band (hide front drops), 1 front band (show only them), 2 done
        /// (restore). FLVfxAudio toggles its drop renderers.</summary>
        public static event Action<int> FieldPass;

        Camera _main, _fx;
        RenderTexture _rtBack, _rtFront;
        MeshRenderer _back, _front;
        Mesh _mesh;
        MaterialPropertyBlock _mpb;
        FLLevelSegment _seg;
        int _backLayerId, _backOrder = short.MinValue;
        float _nextSegSearch;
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
            if (!_back) _back = CreateQuad("LiquidQuad_Back");
            if (!_front) _front = CreateQuad("LiquidQuad_Front");
            _back.enabled = _front.enabled = false;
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
            r.enabled = false;
            return r;
        }

        void OnDisable()
        {
            if (_main) _main.cullingMask |= 1 << WaterLayer;
            if (_back) _back.enabled = false;
            if (_front) _front.enabled = false;
            Release();
        }

        void OnDestroy()
        {
            Release();
            if (_fx) Destroy(_fx.gameObject);
            if (_back) Destroy(_back.gameObject);
            if (_front) Destroy(_front.gameObject);
            if (_mesh) Destroy(_mesh);
        }

        void Release()
        {
            ReleaseRT(ref _rtBack);
            ReleaseRT(ref _rtFront);
        }

        static void ReleaseRT(ref RenderTexture rt)
        {
            if (rt) { rt.Release(); Destroy(rt); rt = null; }
        }

        static void EnsureRT(ref RenderTexture rt, int w, int h)
        {
            if (rt && rt.width == w && rt.height == h) return;
            ReleaseRT(ref rt);
            var fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            rt = new RenderTexture(w, h, 0, fmt) { name = "LiquidField", filterMode = FilterMode.Bilinear };
            rt.Create();
        }

        void OnPreCull()
        {
            if (!_fx || !_main || !_back || !_front) return;
            int w = _main.pixelWidth, h = _main.pixelHeight;
            if (w <= 0 || h <= 0 || !composite) return;
            EnsureRT(ref _rtBack, w, h);
            EnsureRT(ref _rtFront, w, h);
            _fx.CopyFrom(_main);
            _fx.cullingMask = 1 << WaterLayer;
            _fx.clearFlags = CameraClearFlags.SolidColor;
            _fx.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _fx.allowMSAA = false; _fx.allowHDR = false;
            _fx.rect = new Rect(0f, 0f, 1f, 1f);
            try
            {
                FieldPass?.Invoke(0);
                _fx.targetTexture = _rtBack;
                _fx.Render();
                FieldPass?.Invoke(1);
                _fx.targetTexture = _rtFront;
                _fx.Render();
            }
            finally
            {
                FieldPass?.Invoke(2);
                _fx.targetTexture = null;
            }
            UpdateBackSorting();
            Place(_back, _rtBack, _backLayerId, _backOrder);
            Place(_front, _rtFront, SortingLayer.NameToID(frontSortingLayer), frontSortingOrder);
        }

        void OnPostRender()
        {
            if (_back) _back.enabled = false;
            if (_front) _front.enabled = false;
        }

        /// <summary>Quad = exactly this camera's view (follows FitCamera / resolution changes every frame).</summary>
        void Place(MeshRenderer r, RenderTexture rt, int layerId, int order)
        {
            if (r.sharedMaterial != composite) r.sharedMaterial = composite;
            _mpb.SetTexture(LiquidTexId, rt);
            r.SetPropertyBlock(_mpb);
            if (r.sortingLayerID != layerId) r.sortingLayerID = layerId;
            if (r.sortingOrder != order) r.sortingOrder = order;
            float d = Mathf.Lerp(_main.nearClipPlane, _main.farClipPlane, 0.5f);
            float hh = _main.orthographic ? _main.orthographicSize * 2f : 2f * d * Mathf.Tan(_main.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var t = r.transform;
            t.localPosition = new Vector3(0f, 0f, d);
            t.localRotation = Quaternion.identity;
            var ls = transform.lossyScale;
            t.localScale = new Vector3(hh * _main.aspect / Mathf.Max(1e-5f, Mathf.Abs(ls.x)), hh / Mathf.Max(1e-5f, Mathf.Abs(ls.y)), 1f);
            r.enabled = true;
        }

        /// <summary>Back band sorting: one step below the lowest pipe / connector / hose art of the segment this camera
        /// shows (the 2D sorter interleaves the Pipes / Characters layers per segment, so no fixed layer fits).</summary>
        void UpdateBackSorting()
        {
            if (_seg && _seg.isActiveAndEnabled) return;
            if (Time.unscaledTime < _nextSegSearch) return;
            _nextSegSearch = Time.unscaledTime + 0.25f;
            _seg = null;
            foreach (var s in FindObjectsByType<FLLevelSegment>(FindObjectsSortMode.None))
                if (s.isActiveAndEnabled && (s.targetCamera == _main || !_seg)) _seg = s;
            if (!_seg) return;
            Renderer best = null;
            foreach (var r in _seg.GetComponentsInChildren<Renderer>(false))
            {
                if (!IsPipeArt(r)) continue;
                if (!best || Below(r, best)) best = r;
            }
            if (!best) return;
            _backLayerId = best.sortingLayerID;
            _backOrder = Mathf.Max(short.MinValue, best.sortingOrder - 1);
        }

        static bool IsPipeArt(Renderer r)
        {
            if (r is ParticleSystemRenderer || r.name.Contains("Shadow")) return false;
            var m = r.sharedMaterial;
            if (m && m.shader && m.shader.name.Contains("Stencil")) return false;
            if (r is SpriteRenderer sr) return sr.sprite && (r.GetComponentInParent<FLPipe>() || r.GetComponentInParent<FLCorrugatedHose>());
            return r is MeshRenderer && r.GetComponentInParent<FLCorrugatedHose>();
        }

        static bool Below(Renderer a, Renderer b)
        {
            int la = SortingLayer.GetLayerValueFromID(a.sortingLayerID), lb = SortingLayer.GetLayerValueFromID(b.sortingLayerID);
            return la < lb || (la == lb && a.sortingOrder < b.sortingOrder);
        }
    }
}
