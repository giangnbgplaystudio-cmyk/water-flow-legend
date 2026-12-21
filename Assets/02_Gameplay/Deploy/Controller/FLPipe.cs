using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>One physical opening of a pipe: the HoseConnector + PipeConnector nodes that share a position.</summary>
    public class FLEnd
    {
        public FLPipe pipe;
        public Vector3 position;
        public Transform hoseVisual;   // "Connector_Hose*" node (green coupler, hose target)
        public Transform pipeVisual;   // "Connector_Pipes*" node (silver pipe-to-pipe segment)
        public readonly List<FLConnector> connectors = new List<FLConnector>();
        public FLEnd linked;
        public bool IsFinal;
        /// <summary>Outward direction of the opening (local +Y of the connector node, see LevelSegment data).</summary>
        public Vector3 Outward => hoseVisual ? hoseVisual.up : (pipeVisual ? pipeVisual.up : Vector3.up);
    }

    /// <summary>Port of LogThrower.Pipes.Pipe serialized data + PipeFlowViewHandler masks.</summary>
    public class FLPipe : MonoBehaviour
    {
        /// <summary>PipeFlowViewHandler.PipeMaskInfo {connectors, maskTex, effect}. effect = VFX_Bubbles_*_Pipe_* prefab (RECOVERED per mask).</summary>
        [System.Serializable] public class MaskInfo { public FLConnector[] connectors; public Texture2D maskTex; public ParticleSystem effect; }

        public float pipeLength = 1f;
        public LiquidType liquidConverter;
        public Transform[] conections;
        public bool isHose;
        public MaskInfo[] masks;
        public Texture2D waveGradient;
        public float waveSpeed = 390f, waveFrequency = 7f;
        [Tooltip("SpriteRenderer with FlowLegend/PipeWater2D (one property block + _ParamTex)")]
        public Renderer waterRenderer;
        public int waterMaterialIndex = -1;          // < 0: no water view
        public Texture2D waterParamTex;              // baked (uv, border, covered) map of the original water mesh
        public int fxSortingLayerId, fxSortingOrder; // bubbles (mask effects) sit just above this pipe's water sprite

        [System.NonSerialized] public readonly List<FLEnd> ends = new List<FLEnd>();
        [System.NonSerialized] public float fill;
        /// <summary>Seconds of the running fill / drain, fixed when it starts (FillPipe / DrainPipe pass the duration once).</summary>
        [System.NonSerialized] public float flowDuration;
        [System.NonSerialized] public FLEnd inputEnd;
        [System.NonSerialized] public bool draining;
        [System.NonSerialized] public LiquidType liquid = LiquidType.Water;
        [System.NonSerialized] public FLCorrugatedHose hose;   // set by the hose (HoseFlowViewHandler bubbles)
        MaterialPropertyBlock _mpb;
        ParticleSystem[] _fx;        // per-mask instantiated effect (null where the mask has none)
        FLEnd _fxInput;              // input end whose effect was last started (null = stopped / drained)
        static readonly int CutOffId = Shader.PropertyToID("_CutOff"), MaskId = Shader.PropertyToID("_MaskTexture"),
            FillingId = Shader.PropertyToID("_IsFilling"), CoreId = Shader.PropertyToID("_CoreColor"), BorderId = Shader.PropertyToID("_BorderColor"),
            SideId = Shader.PropertyToID("_SideGradTex"), SpeedId = Shader.PropertyToID("_Speed"), FreqId = Shader.PropertyToID("_Freq"),
            ParamId = Shader.PropertyToID("_ParamTex");

        public bool IsSource => liquidConverter != LiquidType.None && !isHose;
        /// <summary>RECOVERED Pipe.get_Length @0x10E2C68: the raw pipeLength (no world conversion); a hose overrides it
        /// (CorrugatedHose.get_Length @0x10DA478, see FLCorrugatedHose.FlowLength).</summary>
        public float FlowLength => hose ? hose.FlowLength : pipeLength;
        /// <summary>RECOVERED WaterFlowController.FillPipe @0x10EBEF8: duration = Length / waterSpeed (linear tween).
        /// DrainPipe @0x10EBFAC uses Length / drainSpeed; the drain modifier is not recovered, so the same value is used.</summary>
        public float FillDuration => Mathf.Max(0.01f, FlowLength) / FLConstants.WaterSpeed;

        public void BuildEnds()
        {
            ends.Clear();
            foreach (var t in conections)
            {
                if (!t) continue;
                // Tank's legacy Connector_Start_01 nodes are listed in conections but stay inactive in the original
                // (no runtime code enables them): never treat them as ends/visuals. Hose ends keep their names.
                if (!isHose && !t.gameObject.activeSelf && t.name.StartsWith("Connector_Start")) continue;
                FLEnd e = null;
                bool isPipeNode = t.name.StartsWith("Connector_Pipes");
                foreach (var x in ends)
                {
                    float d2 = (x.position - t.position).sqrMagnitude;
                    // same node position, or the pipe-/hose-connector pair of one end (KeyPipe pairs sit 0.148 apart)
                    if (d2 < 0.02f * 0.02f || (d2 < 0.2f * 0.2f && (isPipeNode ? x.pipeVisual == null : x.hoseVisual == null))) { e = x; break; }
                }
                if (e == null) { e = new FLEnd { pipe = this, position = t.position }; ends.Add(e); }
                if (t.name.StartsWith("Connector_Pipes")) e.pipeVisual = t; else e.hoseVisual = t;
                foreach (var c in t.GetComponentsInChildren<FLConnector>(true)) { c.pipe = this; c.end = e; e.connectors.Add(c); }
            }
        }

        // ---------------- bubbles (PipeFlowViewHandler effect) ----------------
        // RECOVERED (libil2cpp armeabi-v7a):
        //  Initialize @0x106CAC8: for each pipesInfos[i] whose effect.transform.parent == null (prefab asset):
        //      effect = Object.Instantiate(effect, this.transform)  -> keeps prefab local pose; the prefab root is saved INACTIVE.
        //  FillPipe   @0x106CE30: mask = pipesInfos.Find(m => m.connectors.Contains(inputConnector));
        //      SetTexture(_MaskTexture, mask.maskTex); if (mask.effect) { mask.effect.gameObject.SetActive(true); mask.effect.Play(); }
        //      -> bubbles start when the pipe STARTS filling and keep looping while it stays filled.
        //  DrainPipe  @0x106D460: foreach (m in pipesInfos) m.effect.Stop();   (StopEmitting: live bubbles fade out)
        //  CustomReset@0x106D8A4: SetFill(0); foreach (m in pipesInfos) if (m.effect) m.effect.Stop();
        //  Sprites (waterRenderer is a SpriteRenderer): the original water mesh (ZWrite On) + particles (ZTest LEqual) hide
        //  every bubble behind the water surface and outside the tube; sprites have no depth, so:
        //   - the RECOVERED per-renderer sortingOrder of the prefab (water_flow 2, water_dots 3, bubbles 3, inert roots 0)
        //     stays as an offset over fxSortingOrder (additive / alpha-blended systems keep their original order),
        //   - the pipe's water sprite sets stencil bit 128 where water is actually drawn (PipeWater2D pass 2, alpha > 0.5:
        //     it follows the fill front and the drain), the bubbles are drawn with a copy of their material that tests
        //     that bit (Particles2DWater), and a StencilClear2D copy of the water sprite clears it right after them.
        //     So: empty pipe -> no bubble visible; filling -> only behind the front; outside the tube / behind clamps -> hidden.
        //     (A SpriteMask cannot follow the fill, and its VisibleInsideMask test also passes on the Stencil_Hole_Pipes
        //     value 3, so it was dropped.)
        //   - BubbleDensity2D stands in for the bubbles behind the water surface.
        /// <summary>Share of the prefab emission kept in 2D. MEASURED against vid2 frames 340-360 at the same px/u
        /// (flow/result): with 0.5 (the guess that depth hid half the cone) ours showed 7.9-8.4 specks / 100 px against
        /// 13-19 in the original, so nothing is removed: the water stencil already hides what the 3D depth test hid.</summary>
        const float BubbleDensity2D = 1f;
        const string FxShader2D = "FlowLegend/Particles2DWater", FxClearShader2D = "FlowLegend/StencilClear2D";
        static readonly Dictionary<Material, Material> s_fxMat2D = new Dictionary<Material, Material>();
        static Material s_fxClear2D;
        static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend"), DstBlendId = Shader.PropertyToID("_DstBlend");

        void Awake()
        {
            if (masks == null) return;
            _fx = new ParticleSystem[masks.Length];
            bool flat = waterRenderer is SpriteRenderer;
            int maxOff = int.MinValue;
            for (int i = 0; i < masks.Length; i++)
            {
                var e = masks[i].effect;
                if (!e) continue;
                _fx[i] = e.transform.parent == null ? Instantiate(e, transform) : e;
                if (System.Array.IndexOf(_fx, _fx[i]) < i) continue;   // one scene effect shared by two masks: set up once
                if (flat) Setup2DEffect(_fx[i], ref maxOff);
                PrewarmEffect(_fx[i]);
            }
            if (flat && maxOff > int.MinValue) SetupFxStencilClear(maxOff);
        }

        void Setup2DEffect(ParticleSystem fx, ref int maxOff)
        {
            foreach (var pr in fx.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                int off = pr.sortingOrder;   // prefab value (RECOVERED, VFX_Bubbles_* prefabs byte-identical to the original)
                pr.sortingLayerID = fxSortingLayerId;
                pr.sortingOrder = fxSortingOrder + off;
                pr.maskInteraction = SpriteMaskInteraction.None;
                if (pr.sharedMaterial) pr.sharedMaterial = FxMaterial2D(pr.sharedMaterial);
                if (pr.trailMaterial) pr.trailMaterial = FxMaterial2D(pr.trailMaterial);
                maxOff = Mathf.Max(maxOff, off);
            }
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var em = ps.emission;
                em.rateOverTimeMultiplier *= BubbleDensity2D;
            }
        }

        /// <summary>Stencil-testing copy of a Mobile/Particles material (Additive: SrcAlpha One; Alpha Blended: SrcAlpha
        /// OneMinusSrcAlpha), shared by every pipe.</summary>
        static Material FxMaterial2D(Material src)
        {
            if (s_fxMat2D.TryGetValue(src, out var m) && m) return m;
            var sh = Shader.Find(FxShader2D);
            if (!sh) return src;
            m = new Material(sh) { name = src.name + "_2D", hideFlags = HideFlags.DontSave };
            if (src.HasProperty("_MainTex")) { m.mainTexture = src.mainTexture; m.mainTextureScale = src.mainTextureScale; m.mainTextureOffset = src.mainTextureOffset; }
            bool additive = src.shader && src.shader.name.Contains("Additive");
            m.SetFloat(SrcBlendId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat(DstBlendId, (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.renderQueue = src.renderQueue;
            s_fxMat2D[src] = m;
            return m;
        }

        /// <summary>Clears the water stencil bit right after this pipe's last bubble renderer (fxSortingOrder + max prefab
        /// offset + 1, still below the next sorted item: OrderStep is 10).</summary>
        void SetupFxStencilClear(int maxOff)
        {
            if (!(waterRenderer is SpriteRenderer sr) || !sr.sprite) return;
            if (!s_fxClear2D)
            {
                var sh = Shader.Find(FxClearShader2D);
                if (!sh) return;
                s_fxClear2D = new Material(sh) { name = "FL_StencilClear2D", hideFlags = HideFlags.DontSave };
            }
            var go = new GameObject("FxStencilClear");
            go.layer = sr.gameObject.layer;
            go.transform.SetParent(sr.transform, false);
            var c = go.AddComponent<SpriteRenderer>();
            c.sprite = sr.sprite; c.flipX = sr.flipX; c.flipY = sr.flipY; c.drawMode = sr.drawMode; c.size = sr.size;
            c.sharedMaterial = s_fxClear2D;
            c.sortingLayerID = fxSortingLayerId;
            c.sortingOrder = fxSortingOrder + maxOff + 1;
        }

        /// <summary>ESTIMATED (no visual change): the original activates each effect on its first FillPipe. Activating it
        /// once at load and stopping + clearing it at once moves the first-activation cost (component enable, trail /
        /// renderer setup) out of the frame the pipe starts filling. playOnAwake is switched off first: it would start
        /// emission after this Stop (its start is deferred), and UpdateEffects starts every effect with Play() anyway.</summary>
        static void PrewarmEffect(ParticleSystem fx)
        {
            foreach (var ps in fx.GetComponentsInChildren<ParticleSystem>(true)) { var main = ps.main; main.playOnAwake = false; }
            fx.gameObject.SetActive(true);
            fx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>Called every flow tick: mirrors the FillPipe / DrainPipe calls of WaterFlowController.</summary>
        public void UpdateEffects(bool reached)
        {
            if (_fx == null && !hose) return;
            if (reached && inputEnd != null)
            {
                if (_fxInput == inputEnd) return;
                // ESTIMATED: a re-route to another input (no drain in between) is treated as DrainPipe + FillPipe
                if (_fxInput != null) StopEffects();
                _fxInput = inputEnd;
                if (hose) hose.OnFillStart(inputEnd == hose.freeEnd);
                int i = MaskIndexFor(inputEnd);
                var fx = _fx != null && i >= 0 ? _fx[i] : null;
                if (fx) { fx.gameObject.SetActive(true); fx.Play(); }
            }
            else if (_fxInput != null) { StopEffects(); _fxInput = null; }
        }

        public void StopEffects()
        {
            if (hose) hose.OnDrainStart();
            if (_fx == null) return;
            foreach (var fx in _fx) if (fx) fx.Stop();
        }

        public FLEnd FindEnd(FLConnector c) { foreach (var e in ends) if (e.connectors.Contains(c)) return e; return null; }

        public void ApplyView()
        {
            if (!waterRenderer || waterMaterialIndex < 0) return;
            _mpb ??= new MaterialPropertyBlock();
            waterRenderer.GetPropertyBlock(_mpb);
            FLLiquidColors.Get(liquid, out var border, out var core);
            // RECOVERED: fill tween 0 → FinalValue 1.01 (0x3F8147AE, ctor @0x106DC48) with _IsFilling = 1 (SetFill @0x106DA88);
            // drain (SetDrain @0x106DB0C) sets _IsFilling = 0 and runs _CutOff 0 → 1.01, so water leaves from the input side.
            const float FinalValue = 1.01f;
            if (draining && inputEnd != null)
            {
                _mpb.SetFloat(CutOffId, (1f - fill) * FinalValue);
                _mpb.SetInt(FillingId, 0);
            }
            else
            {
                _mpb.SetFloat(CutOffId, inputEnd == null ? 0f : fill * FinalValue);
                _mpb.SetInt(FillingId, 1);
            }
            _mpb.SetColor(CoreId, core);
            _mpb.SetColor(BorderId, border);
            var mask = MaskFor(inputEnd);
            if (mask) _mpb.SetTexture(MaskId, mask);
            if (waveGradient) { _mpb.SetTexture(SideId, waveGradient); _mpb.SetFloat(SpeedId, waveSpeed); _mpb.SetFloat(FreqId, waveFrequency); }
            if (waterParamTex) _mpb.SetTexture(ParamId, waterParamTex);
            waterRenderer.SetPropertyBlock(_mpb);
        }

        Texture2D MaskFor(FLEnd input)
        {
            if (masks == null || masks.Length == 0) return null;
            int i = MaskIndexFor(input);
            return masks[i >= 0 ? i : 0].maskTex;
        }

        int MaskIndexFor(FLEnd input)
        {
            if (masks == null || input == null) return -1;
            for (int i = 0; i < masks.Length; i++)
            {
                var m = masks[i];
                if (m.connectors != null && m.connectors.Length > 0 && m.connectors[0] && input.connectors.Contains(m.connectors[0])) return i;
            }
            for (int i = 0; i < masks.Length; i++)
                if (masks[i].connectors != null) foreach (var c in masks[i].connectors) if (c && input.connectors.Contains(c)) return i;
            return -1;
        }
    }
}
