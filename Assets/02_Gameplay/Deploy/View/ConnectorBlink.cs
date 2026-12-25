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
        const float PopScale = 1.2f, PopDuration = 0.22f;
        // the original doubles the colour of a saturated green cap; our caps are pastel and would burn out to plain white
        const float PeakTint = 1.35f;
        /// <summary>The cap art is drawn at 2.76 x the hose scale; effects are authored at hose scale 1.</summary>
        const float ArtScale = 2.76f;
        static readonly Vector3 StarOffset = new Vector3(-1f, 0f, -5f);
        static readonly int TintId = Shader.PropertyToID("_FalloffPower");

        public GameObject starPrefab;
        Renderer _r;
        MaterialPropertyBlock _mpb;
        Sequence _seq;
        GameObject _star;
        Vector3 _baseScale, _basePos;
        Transform _shade;
        Vector3 _shadeScale, _shadePos;
        float _size = 1f;

        static Material _tintMaterial;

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
            // the default sprite material has no tint: without the board's own sprite shader the cap would grow but never flash
            if (_r is SpriteRenderer && _r.sharedMaterial && !_r.sharedMaterial.HasProperty(TintId))
            {
                if (!_tintMaterial) { var sh = Shader.Find("WaterFlow/Sprite2D"); if (sh) _tintMaterial = new Material(sh) { hideFlags = HideFlags.DontSave }; }
                if (_tintMaterial) _r.sharedMaterial = _tintMaterial;
            }
            // RECOVERED scales to Vector3.one * 1.2 / Vector3.one; our Mesh objects may carry an import scale, so the
            // pulse is relative to it (identical when the base scale is 1).
            _baseScale = transform.localScale;
            _basePos = transform.localPosition;
            _shade = transform.Find(PipeShadow.ShadeName);
            if (_shade) { _shadeScale = _shade.localScale; _shadePos = _shade.localPosition; }
        }

        Vector3 SpriteMiddle => _r is SpriteRenderer sr && sr.sprite && sr.drawMode == SpriteDrawMode.Simple ? sr.sprite.bounds.center : Vector3.zero;

        /// <summary>Size of the cap (1 = rest) about the middle of its art. The pivot of the cap sprites is where they join the
        /// pipe, so scaling the transform alone would push the cap along the pipe.</summary>
        void SetSize(float k)
        {
            _size = k;
            transform.localScale = _baseScale * k;
            transform.localPosition = _basePos + transform.localRotation * Vector3.Scale(SpriteMiddle, _baseScale * (1f - k));
            // the contact shadow lies on the pipe, which does not pulse: it keeps its place and width (else it sticks out beside the pipe)
            if (!_shade || k < 1e-5f) return;
            _shade.localScale = _shadeScale / k;
            _shade.localPosition = (_shadePos - SpriteMiddle * (1f - k)) / k;
        }

        Tween SizeTo(float from, float to, float time) => DOVirtual.Float(from, to, time, SetSize);

        /// <summary>Rest size / current size of a cap (1 unless it is pulsing).</summary>
        public static float RestRatio(Renderer r) =>
            r.TryGetComponent<ConnectorBlink>(out var b) && b._size > 1e-5f ? 1f / b._size : 1f;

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
                _star.transform.position = transform.TransformPoint(SpriteMiddle) + StarOffset * (Mathf.Abs(transform.lossyScale.x) / ArtScale);
                VfxAudio.FollowScale(_star);
            }
            var ps = _star ? _star.GetComponentInChildren<ParticleSystem>() : null;
            if (ps) ps.Play();
            if (_seq != null && _seq.IsActive()) _seq.Kill();
            IsBlinking = true;
            var s = DOTween.Sequence();
            s.Append(DOVirtual.Float(1f, PeakTint, HalfPulse, SetTint).SetEase(Ease.OutSine));
            s.Join(SizeTo(1f, PeakScale, HalfPulse).SetEase(Ease.OutCubic));
            s.Append(DOVirtual.Float(PeakTint, 1f, HalfPulse, SetTint).SetEase(Ease.InSine));
            s.Join(SizeTo(PeakScale, 1f, HalfPulse).SetEase(Ease.InCubic));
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
            SetSize(PopScale);
            var s = DOTween.Sequence();
            s.Append(SizeTo(PopScale, 1f, PopDuration).SetEase(Ease.OutBack, 3f));
            s.Join(DOVirtual.Float(PeakTint, 1f, PopDuration, SetTint));
            s.SetLink(gameObject);
            _seq = s;
        }

        void OnDisable()
        {
            if (_seq != null && _seq.IsActive()) _seq.Kill();
            _seq = null; IsBlinking = false;
            SetSize(1f);
            SetTint(1f);
        }
    }
}
