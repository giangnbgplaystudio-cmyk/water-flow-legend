using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Port of HoseParticleSystem / HoseParticle / HoseTrailParticle (custom sprite bubbles that travel along the
    /// corrugated hose spline; no Shuriken). Three components sit on each of the hose's VFX_Bubbles_Hose (forward)
    /// and VFX_Bubbles_Hose_Reverse (reverse) nodes. Method bodies RECOVERED from libil2cpp (armeabi-v7a), RVAs inline.
    /// Started by HoseFlowViewHandler.FillPipe (@0x1068D88: systems whose info.reverse == IsReverse(input) emit),
    /// stopped by DrainPipe (@0x106A930: every system's emit loop is killed, live bubbles finish their run).
    /// </summary>
    public class HoseParticleSystem : MonoBehaviour
    {
        [System.Serializable]
        public struct Info   // HoseParticleSystem.HoseParticleSystemInfo (values RECOVERED, VFX_AUDIO_HOSE.md)
        {
            public Sprite sprite;
            public float rate, scale, opacity, spawnRadius;
            public bool haveTrail;
            public Material trailMaterial;
            public bool reverse;
        }

        public Info particleSystemInfo;

        readonly List<Particle> _particles = new List<Particle>();
        readonly Stack<Particle> _free = new Stack<Particle>();
        CorrugatedHose _hose;
        Tween _emitTween;

        /// <summary>HoseParticleSystem.Initialize @0x106A344.</summary>
        public void Initialize(CorrugatedHose hose) => _hose = hose;

        /// <summary>HoseParticleSystem.Play @0x106A3D8 (inlined into HoseFlowViewHandler.FillPipe).</summary>
        public void Play(bool reverse) { if (particleSystemInfo.reverse == reverse) EmitParticle(); }

        /// <summary>Stop @0x106AB9C / OnDisable @0x106C20C: kill the emit loop only.</summary>
        public void Stop() { _emitTween?.Kill(); _emitTween = null; }
        void OnDisable() => Stop();
        void OnDestroy() => Stop();

        /// <summary>EmitParticle @0x106C21C: reuse a pooled particle or create one, then reschedule itself.</summary>
        void EmitParticle()
        {
            if (!this || !_hose) return;
            Particle p = null;
            while (_free.Count > 0 && p == null) { var q = _free.Pop(); if (!q.isActive) p = q; }   // pool may hold duplicates (original quirk)
            if (p == null)
            {
                p = particleSystemInfo.haveTrail ? new TrailParticle(this) : new Particle(this);
                _particles.Add(p);
            }
            p.Emit();
            // DOVirtual.DelayedCall(1/rate + Random.value * 0.02, EmitParticle, ignoreTimeScale: true)
            _emitTween = DOVirtual.DelayedCall(1f / Mathf.Max(0.01f, particleSystemInfo.rate) + Random.value * 0.02f, EmitParticle, true);
        }

        /// <summary>Bubbles and streaks belong to the liquid: over the hose body, under its plug and flange.</summary>
        void ApplySorting2D(Renderer r)
        {
            if (!r || !_hose) return;
            r.sortingLayerName = _hose.sortingLayerName2D;
            r.sortingOrder = _hose.sortingOrder2D + 1;
        }

        void OnParticleComplete(Particle p) { if (_particles.Contains(p)) _free.Push(p); }   // @0x106C5CC

        /// <summary>HoseParticleSystem.Update @0x106C044 (called by CorrugatedHose after its spline update).</summary>
        public void Tick()
        {
            if (_hose == null || _hose.SplineWorld.Count < 2) return;
            float len = Mathf.Max(0.0001f, _hose.SplineLength);
            foreach (var p in _particles) p.UpdateParticle(_hose.SplineWorld, len);
        }

        // ------------------------------------------------------------------------------------------------
        class Particle
        {
            protected readonly HoseParticleSystem sys;
            protected readonly Transform transform;
            SpriteRenderer _sprite;
            protected Vector3 initialLocalPosition;
            readonly float radius;
            const float BaseVelocity = 0.015f;   // field init 0x3C75C28F
            float velocity;
            protected float progress;
            public bool isActive;
            protected readonly bool reverse;

            /// <summary>ctor @0x106B41C: new GameObject under the system, radius = spawnRadius, virtual Initialize.</summary>
            public Particle(HoseParticleSystem s)
            {
                sys = s;
                transform = new GameObject("HoseParticle").transform;
                transform.SetParent(s.transform, false);
                transform.localPosition = Vector3.zero;
                reverse = s.particleSystemInfo.reverse;
                radius = s.particleSystemInfo.spawnRadius;
                Initialize(s.particleSystemInfo);
            }

            /// <summary>Initialize @0x106B6F0: SpriteRenderer, scale = info.scale ± 0.05, colour (1,1,1,opacity).</summary>
            protected virtual void Initialize(Info info)
            {
                _sprite = transform.gameObject.AddComponent<SpriteRenderer>();
                _sprite.sprite = info.sprite;
                float sc = info.scale + (0.5f - Random.value) * 0.1f;
                transform.localScale = new Vector3(sc, sc, sc);
                _sprite.color = new Color(1f, 1f, 1f, info.opacity);
                sys.ApplySorting2D(_sprite);
            }

            /// <summary>Emit @0x106B5D4.</summary>
            public void Emit()
            {
                isActive = true; progress = 0f;
                transform.gameObject.SetActive(true);
                // the whole bubble stays in the liquid, whatever the width of the hose art
                float core = sys._hose.CoreHalfWorld, half = HalfWidth;
                if (half > core * MaxShare) { Shrink(core * MaxShare / half); half = core * MaxShare; }
                float room = Mathf.Min(radius * 0.5f, core - half);
                initialLocalPosition = new Vector3(room * (1f - 2f * Random.value), room * (1f - 2f * Random.value), 0f);
                transform.localPosition = initialLocalPosition;
                velocity = BaseVelocity + (0.5f - Random.value) * 0.005f;
            }

            const float MaxShare = 0.6f;   // widest bubble, in liquid widths
            protected virtual float HalfWidth => _sprite && _sprite.sprite ? _sprite.sprite.bounds.extents.y * Mathf.Abs(transform.lossyScale.y) : 0f;
            protected virtual void Shrink(float k) => transform.localScale *= k;

            /// <summary>UpdateParticle @0x106B82C: position from the OLD progress, then advance; done at progress >= 1.</summary>
            public virtual void UpdateParticle(List<Vector3> nodes, float len)
            {
                if (!isActive) return;
                UpdatePosition(nodes, len);
                // RECOVERED: progress += velocity * 10 / splineLength once per FRAME (no deltaTime in the original).
                // ESTIMATED: scaled by deltaTime * 60 so the speed matches the original at its 60 fps target.
                progress += velocity * 10f / len * Mathf.Clamp(Time.deltaTime * 60f, 0f, 3f);
                if (progress >= 1f) Reset();
            }

            /// <summary>Reset @0x106B8AC.</summary>
            public virtual void Reset()
            {
                isActive = false;
                transform.gameObject.SetActive(false);
                sys.OnParticleComplete(this);
            }

            /// <summary>UpdatePosition @0x106B964: spline location (hose-root relative) + the system node position.</summary>
            protected virtual void UpdatePosition(List<Vector3> nodes, float len)
            {
                // original: position = GetLocationByProgress(hose-relative nodes) + parent.position. For the forward node
                // (VFX_Bubbles_Hose under Start, localPos (0.2,0,-0.5) cancelling Start's -0.2) that is spline + (0,0,-0.5).
                // ESTIMATED for the Reverse node (it hangs under the moving Finish node): same world placement as forward.
                Vector3 zOff = new Vector3(0f, 0f, transform.parent.position.z - sys._hose.transform.position.z);
                transform.position = GetLocationByProgress(progress, nodes) + zOff;
            }

            /// <summary>GetLocationByProgress @0x106BA70 (nodes in world space here; w of the original nodes is always 0).</summary>
            protected Vector3 GetLocationByProgress(float pr, List<Vector3> nodes)
            {
                int last = nodes.Count - 1;
                int i = Mathf.Clamp(Mathf.FloorToInt(last * pr), 0, last - 1);
                float t = Mathf.Clamp01(last * pr - i);
                Vector3 a, b;
                if (reverse) { int k = last - i; a = nodes[k]; b = nodes[k - 1]; }
                else { a = nodes[i]; b = nodes[i + 1]; }
                Vector3 dir = b - a;
                dir = dir.sqrMagnitude > 1e-10f ? dir.normalized : Vector3.zero;
                Vector3 p = Vector3.LerpUnclamped(a, b, t);
                p.x -= dir.y * initialLocalPosition.x;
                p.y += dir.x * initialLocalPosition.y;
                return p;
            }
        }

        /// <summary>HoseTrailParticle: LineRenderer of 5 points spaced 0.06 progress behind the head.</summary>
        class TrailParticle : Particle
        {
            const int TrailSegments = 5;
            const float SegmentLength = 0.06f;
            LineRenderer _line;
            readonly Vector3[] _positions = new Vector3[TrailSegments];

            public TrailParticle(HoseParticleSystem s) : base(s) { }

            protected override float HalfWidth => _line.startWidth * 0.5f;
            protected override void Shrink(float k) { _line.startWidth *= k; _line.endWidth *= k; }

            /// <summary>Initialize @0x106C75C (no SpriteRenderer, scale stays 1).</summary>
            protected override void Initialize(Info info)
            {
                _line = transform.gameObject.AddComponent<LineRenderer>();
                _line.startWidth = info.scale; _line.endWidth = info.scale;
                _line.positionCount = TrailSegments;
                _line.sharedMaterial = info.trailMaterial;
                _line.startColor = new Color(1f, 1f, 1f, info.opacity);
                _line.endColor = new Color(1f, 1f, 1f, 0f);
                // original: useWorldSpace = false with hose-relative points under the randomly offset particle node.
                // ESTIMATED: world space (same placement as the bubble sprites); the original local-space version
                // adds the random spawn offset twice, which is at most spawnRadius/2 = 0.225.
                _line.useWorldSpace = true;
                _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _line.receiveShadows = false;
                sys.ApplySorting2D(_line);
                transform.localPosition = Vector3.zero;
            }

            /// <summary>UpdateParticle @0x106C964.</summary>
            public override void UpdateParticle(List<Vector3> nodes, float len)
            {
                base.UpdateParticle(nodes, len);
                if (!isActive) return;
                Vector3 zOff = new Vector3(0f, 0f, transform.parent.position.z - sys._hose.transform.position.z);
                for (int k = 0; k < TrailSegments; k++)
                {
                    float p = Mathf.Clamp(progress - k * SegmentLength, 0f, 0.99f);
                    _positions[k] = GetLocationByProgress(p, nodes) + zOff;
                }
                _line.SetPositions(_positions);
            }

            protected override void UpdatePosition(List<Vector3> nodes, float len) { }   // @0x106CAC4: empty
        }
    }
}
