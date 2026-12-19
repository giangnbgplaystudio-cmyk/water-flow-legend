using System;
using DG.Tweening;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Port of the original GUI tween component DynamicElement (RECOVERED settings from the UI prefabs):
    /// each entry animates FROM its stored value TO the element's authored state (AnchoredMove/LocalMove: offset,
    /// Scale: start scale, Fade: start alpha). "from" semantics is INFERRED (stored vectors are offsets like (0,350)).
    /// </summary>
    public class FLDynamicElement : MonoBehaviour
    {
        [Serializable]
        public class Anim
        {
            public string type;        // AnchoredMove, LocalMove, Scale, Fade
            public float delay, duration;
            public string ease;        // DOTween Ease name, or INTERNAL_Custom
            public bool inverted;
            public float f;
            public Vector3 v;
            public AnimationCurve curve;
        }

        public Anim[] anims = Array.Empty<Anim>();
        public bool playOnEnable = true;
        public float startDelay;

        RectTransform _rt; CanvasGroup _cg;
        Vector2 _anchored; Vector3 _local, _scale; float _alpha = 1f; bool _captured;
        Sequence _seq;

        void Capture()
        {
            if (_captured) return;
            _captured = true;
            _rt = transform as RectTransform;
            _cg = GetComponent<CanvasGroup>();
            if (_rt) _anchored = _rt.anchoredPosition;
            _local = transform.localPosition; _scale = transform.localScale;
            if (_cg) _alpha = _cg.alpha;
        }

        void OnEnable() { if (playOnEnable) Play(); }
        void OnDisable() { _seq?.Kill(); }

        public float Duration
        {
            get { float d = 0; foreach (var a in anims) d = Mathf.Max(d, a.delay + a.duration); return startDelay + d; }
        }

        public void Play()
        {
            Capture();
            _seq?.Kill();
            _seq = DOTween.Sequence().SetUpdate(true);
            foreach (var a in anims)
            {
                Tween t = null;
                switch (a.type)
                {
                    case "AnchoredMove":
                        if (!_rt) break;
                        _rt.anchoredPosition = a.inverted ? _anchored : _anchored + (Vector2)a.v;
                        t = _rt.DOAnchorPos(a.inverted ? _anchored + (Vector2)a.v : _anchored, a.duration);
                        break;
                    case "LocalMove":
                        transform.localPosition = a.inverted ? _local : _local + a.v;
                        t = transform.DOLocalMove(a.inverted ? _local + a.v : _local, a.duration);
                        break;
                    case "Scale":
                        transform.localScale = a.inverted ? _scale : a.v;
                        t = transform.DOScale(a.inverted ? a.v : _scale, a.duration);
                        break;
                    case "Fade":
                        if (!_cg) _cg = gameObject.AddComponent<CanvasGroup>();
                        _cg.alpha = a.inverted ? _alpha : a.f;
                        t = _cg.DOFade(a.inverted ? a.f : _alpha, a.duration);
                        break;
                }
                if (t == null) continue;
                if (a.ease == "INTERNAL_Custom" && a.curve != null && a.curve.length > 0) t.SetEase(a.curve);
                else if (Enum.TryParse(a.ease, out Ease e)) t.SetEase(e);
                _seq.Insert(startDelay + a.delay, t);
            }
        }
    }
}
