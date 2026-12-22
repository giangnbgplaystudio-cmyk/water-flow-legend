using DG.Tweening;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// 2D art of a character, authored in its prefab (Guy_Plumber: man_1 body + man_2 hands). FL2DSorter puts
    /// <see cref="behind"/> under the pipes it overlaps and <see cref="over"/> above the pipes / hoses it overlaps (hands over
    /// the hose the plumber holds); the level builder moves <see cref="visual"/> so the hands rest on the plain pipe next to
    /// the hose start. Runtime: idle squash and a hop on HoseConnected / SuccessfulFinish (polled from FLCharacter.Current).
    /// </summary>
    public class FLCharacterArt2D : MonoBehaviour
    {
        public FLCharacter character;
        public Transform visual;            // scaled root of the art, feet at its origin
        public SpriteRenderer behind;       // body: under the pipes
        public SpriteRenderer over;         // hands: over pipes and hoses
        [Tooltip("Hands centre above the feet (world units at scale 1 of the character) - the pipe axis goes there.")]
        public float handsHeight = 2.484f;
        [Tooltip("Half width of the hands sprite (world).")]
        public float handsHalfWidth = 1.26f;

        public float idleSquash = 0.03f, idlePeriod = 1.1f;
        public float hopHeight = 0.45f;

        Vector3 _baseScale, _basePos;
        Sequence _seq;
        FLCharacter.State _last = (FLCharacter.State)(-1);

        void Start()
        {
            if (!visual) return;
            _baseScale = visual.localScale; _basePos = visual.localPosition;
            StartIdle();
        }

        void StartIdle()
        {
            _seq?.Kill();
            visual.localScale = _baseScale; visual.localPosition = _basePos;
            float half = idlePeriod * 0.5f;
            _seq = DOTween.Sequence()
                .Append(visual.DOScale(new Vector3(_baseScale.x * (1f + idleSquash * 0.8f), _baseScale.y * (1f - idleSquash), 1f), half).SetEase(Ease.InOutSine))
                .Append(visual.DOScale(_baseScale, half).SetEase(Ease.InOutSine))
                .SetLoops(-1).SetLink(gameObject);
        }

        void Update()
        {
            if (!character || !visual || character.Current == _last) return;
            _last = character.Current;
            if (_last == FLCharacter.State.SuccessfulFinish || _last == FLCharacter.State.HoseConnected)
                Hop(_last == FLCharacter.State.SuccessfulFinish ? 3 : 1);
        }

        void Hop(int count)
        {
            _seq?.Kill();
            visual.localScale = _baseScale; visual.localPosition = _basePos;
            float up = hopHeight / Mathf.Max(1e-3f, visual.parent ? visual.parent.lossyScale.y : 1f);
            var s = DOTween.Sequence();
            for (int i = 0; i < count; i++)
            {
                s.Append(visual.DOScale(new Vector3(_baseScale.x * 1.08f, _baseScale.y * 0.9f, 1f), 0.08f));
                s.Append(visual.DOLocalMoveY(_basePos.y + up, 0.2f).SetEase(Ease.OutQuad));
                s.Join(visual.DOScale(new Vector3(_baseScale.x * 0.95f, _baseScale.y * 1.06f, 1f), 0.2f));
                s.Append(visual.DOLocalMoveY(_basePos.y, 0.18f).SetEase(Ease.InQuad));
                s.Join(visual.DOScale(_baseScale, 0.18f));
            }
            s.OnComplete(StartIdle).SetLink(gameObject);
            _seq = s;
        }
    }
}
