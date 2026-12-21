using DG.Tweening;
using UnityEngine;

namespace FlowLegend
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
    public class FLConnectorBlink : MonoBehaviour
    {
        const float HalfPulse = 0.5f, PeakTint = 2f, PeakScale = 1.2f;
        static readonly Vector3 StarOffset = new Vector3(-1f, 0f, -5f);
        static readonly int TintId = Shader.PropertyToID("_FalloffPower");

        public GameObject starPrefab;
        Renderer _r;
        MaterialPropertyBlock _mpb;
        Sequence _seq;
        GameObject _star;
        Vector3 _baseScale;
        float _tint = 1f;

        public bool IsBlinking { get; private set; }

        public static FLConnectorBlink On(Renderer r, GameObject star)
        {
            if (!r) return null;
            var b = r.GetComponent<FLConnectorBlink>();
            if (!b) b = r.gameObject.AddComponent<FLConnectorBlink>();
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

        void SetTint(float p)
        {
            _tint = p;
            if (!_r) return;
            _r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(TintId, p);
            _r.SetPropertyBlock(_mpb);
            // FLThemeInfluencedObject writes per-material-index blocks on 3D meshes (theme _OutlineColor), and an index
            // block replaces the renderer-wide one for that material: without this the 3D tint never showed.
            if (_r is MeshRenderer)
            {
                int n = _r.sharedMaterials.Length;
                for (int i = 0; i < n; i++)
                {
                    _r.GetPropertyBlock(_mpb, i);
                    _mpb.SetFloat(TintId, p);
                    _r.SetPropertyBlock(_mpb, i);
                }
            }
        }

        public void StartBlink()
        {
            if (!_star && starPrefab)
            {
                _star = Instantiate(starPrefab, transform);
                _star.transform.position += StarOffset;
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
            var ps = _star ? _star.GetComponentInChildren<ParticleSystem>() : null;
            if (ps) ps.Stop(true);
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
