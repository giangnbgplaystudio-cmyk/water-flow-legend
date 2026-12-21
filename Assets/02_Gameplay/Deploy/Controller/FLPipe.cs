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
        public Renderer waterRenderer;
        public int waterMaterialIndex = -1;
        [Header("2D build (FlowLegend2DLevelBuilder; off = 3D)")]
        [Tooltip("waterRenderer is a SpriteRenderer with FlowLegend/PipeWater2D: one property block, + _ParamTex")]
        public bool render2D;
        public Texture2D waterParamTex;              // baked (uv, border, covered) map of the 3D water mesh
        public int fxSortingLayerId, fxSortingOrder; // bubbles (mask effects) sit just above this pipe's water sprite

        [System.NonSerialized] public readonly List<FLEnd> ends = new List<FLEnd>();
        [System.NonSerialized] public float fill;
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
        public float WorldLength => Mathf.Max(0.1f, pipeLength * FLConstants.PipeLengthToWorld);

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
        void Awake()
        {
            if (masks == null) return;
            _fx = new ParticleSystem[masks.Length];
            for (int i = 0; i < masks.Length; i++)
            {
                var e = masks[i].effect;
                if (!e) continue;
                _fx[i] = e.transform.parent == null ? Instantiate(e, transform) : e;
                if (render2D)
                    foreach (var pr in _fx[i].GetComponentsInChildren<ParticleSystemRenderer>(true))
                    {
                        pr.sortingLayerID = fxSortingLayerId;
                        pr.sortingOrder = fxSortingOrder;
                    }
            }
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
            if (render2D) waterRenderer.GetPropertyBlock(_mpb);
            else waterRenderer.GetPropertyBlock(_mpb, waterMaterialIndex);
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
            if (render2D)
            {
                if (waterParamTex) _mpb.SetTexture(ParamId, waterParamTex);
                waterRenderer.SetPropertyBlock(_mpb);
            }
            else waterRenderer.SetPropertyBlock(_mpb, waterMaterialIndex);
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
