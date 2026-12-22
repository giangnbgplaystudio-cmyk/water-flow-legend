using DG.Tweening;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Port of LogThrower.Pipes.HoseConnectorTweener (blink part), on the coupler's "Mesh" renderer object.
    /// RECOVERED StartBlinkEffect @0x10D5B60:
    ///   if (VFXStarEffect == null) { VFXStarEffect = Instantiate(LoadVFXEffect(star), transform); its position += (-1, 0, -5) }
    ///   VFXStarEffect.GetComponentInChildren&lt;ParticleSystem&gt;().Play();  sequence?.Kill();
    ///   sequence = Sequence()
    ///     .Append(DOTween.To(SetTintEffect, 1, 2, 0.5).SetEase(OutSine)).Join(transform.DOScale(Vector3.one * 1.2, 0.5).SetEase(OutCubic))
    ///     .Append(DOTween.To(SetTintEffect, 2, 1, 0.5).SetEase(InSine)).Join(transform.DOScale(Vector3.one, 0.5).SetEase(InCubic))
    ///     .OnComplete(() => sequence.Restart())      // b__7_0: loops until StopBlinkEffect
    /// RECOVERED StopBlinkEffect @0x10D61E8: sequence.OnComplete(null) (the running pulse finishes, no restart),
    ///   VFXStarEffect.GetComponentInChildren&lt;ParticleSystem&gt;().Stop(true).
    /// SetTintEffect(p) = propertyBlock.SetFloat(id, p): the property id is a static we could not resolve; _FalloffPower is
    /// the only float of Playgendary/Unlit_Outline_VerticalShadows that scales the colour (ESTIMATED, matches the MEASURED
    /// bright cap of vid2 frames 297-306: (141-147, 252, 0) with a yellow (255, 253, 69) centre = colour x ~2).
    /// </summary>
    public class ConnectorBlink : MonoBehaviour
    {
        const float HalfPulse = 0.5f, PeakScale = 1.2f;
        // the original doubles the colour of a saturated green cap; our caps are pastel and would burn out to plain white
        const float PopScale = 1.2f, PopDuration = 0.22f;
        const float PeakTint = 1.2f;
        /// <summary>The cap art is drawn at 2.76 x the hose scale; effects are authored at hose scale 1.</summary>
        const float ArtScale = 2.76f;
        static readonly Vector3 StarOffset = new Vector3(-1f, 0f, -5f);
        static readonly int TintId = Shader.PropertyToID("_FalloffPower");

        public GameObject starPrefab;
        Renderer _r;
        MaterialPropertyBlock _mpb;
        Sequence _seq;
        GameObject _star;
        Vector3 _baseScale;

        public bool IsBlinking { get; private set; }

        public static ConnectorBlink On(Renderer r, GameObject star)
        {
            if (!r) return null;
            var b = r.GetComponent<ConnectorBlink>();
            if (!b) b = r.gameObject.AddComponent<ConnectorBlink>();
            if (star) b.starPrefab = star;
            return b;
        }

        void Awake()
        {
            _r = GetComponent<Renderer>();
            _mpb = new MaterialPropertyBlock();
            // RECOVERED scales to Vector3.one * 1.2 / Vector3.one; our Mesh objects may carry an import scale, so the
            // pulse is relative to it (identical when the base scale is 1).
            _baseScale = transform.localScale;
        }

        /// <summary>Rest size / current size of a cap (1 unless it is pulsing).</summary>
        public static float RestRatio(Renderer r) =>
            r.TryGetComponent<ConnectorBlink>(out var b) && Mathf.Abs(r.transform.localScale.x) > 1e-5f ? b._baseScale.x / r.transform.localScale.x : 1f;

        void SetTint(float p)
        {
            if (!_r) return;
            _r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(TintId, p);
            _r.SetPropertyBlock(_mpb);
        }

        public void StartBlink()
        {
            if (!_star && starPrefab)
            {
                _star = Instantiate(starPrefab, transform);
                _star.transform.localScale = Vector3.one / ArtScale;
                _star.transform.position += StarOffset * (Mathf.Abs(transform.lossyScale.x) / ArtScale);
                VfxAudio.FollowScale(_star);
            }
            var ps = _star ? _star.GetComponentInChildren<ParticleSystem>() : null;
            if (ps) ps.Play();
            if (_seq != null && _seq.IsActive()) _seq.Kill();
            IsBlinking = true;
            var s = DOTween.Sequence();
            s.Append(DOVirtual.Float(1f, PeakTint, HalfPulse, SetTint).SetEase(Ease.OutSine));
            s.Join(transform.DOScale(_baseScale * PeakScale, HalfPulse).SetEase(Ease.OutCubic));
            s.Append(DOVirtual.Float(PeakTint, 1f, HalfPulse, SetTint).SetEase(Ease.InSine));
            s.Join(transform.DOScale(_baseScale, HalfPulse).SetEase(Ease.InCubic));
            s.SetAutoKill(false);
            s.OnComplete(() => s.Restart());
            s.SetLink(gameObject);
            _seq = s;
        }

        public void StopBlink()
        {
            if (!IsBlinking) return;
            IsBlinking = false;
            if (_seq != null && _seq.IsActive())
            {
                var s = _seq;
                s.OnComplete(() => { s.Kill(); if (_seq == s) _seq = null; });
            }
            // RECOVERED call is Stop(true) (stop emitting). The Stars particle lives 2 s (size 0 -> 1 at 35 % -> 0 at 84 %),
            // so the last star would keep twinkling beside the coupler for up to ~1.7 s. ESTIMATED: the live stars are cleared
            // with the stop.
            var ps = _star ? _star.GetComponentInChildren<ParticleSystem>() : null;
            if (ps) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>The two caps meet: the pulse ends at once in a short squash and flash.</summary>
        public void Pop()
        {
            StopBlink();
            if (_seq != null && _seq.IsActive()) _seq.Kill();
            transform.localScale = _baseScale * PopScale;
            var s = DOTween.Sequence();
            s.Append(transform.DOScale(_baseScale, PopDuration).SetEase(Ease.OutBack, 3f));
            s.Join(DOVirtual.Float(PeakTint, 1f, PopDuration, SetTint));
            s.SetLink(gameObject);
            _seq = s;
        }

        void OnDisable()
        {
            if (_seq != null && _seq.IsActive()) _seq.Kill();
            _seq = null; IsBlinking = false;
            transform.localScale = _baseScale;
            SetTint(1f);
        }
    }
}
