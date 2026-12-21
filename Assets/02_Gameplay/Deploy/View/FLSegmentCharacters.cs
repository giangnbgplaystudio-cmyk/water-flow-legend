using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// Drives the segment's characters from gameplay events (original PlumberLevelController → Character.SetState).
    /// Mapping of events to CharactersState follows the state names in Data_*States; the exact call sites are ESTIMATED.
    /// </summary>
    [RequireComponent(typeof(FLLevelSegment))]
    public class FLSegmentCharacters : MonoBehaviour
    {
        public FLCharacter plumber, girl;
        FLLevelSegment _seg;

        void Awake() => _seg = GetComponent<FLLevelSegment>();

        void OnEnable()
        {
            _seg.HoseGrabbed += OnGrab;
            _seg.HoseConnected += OnConnected;
            _seg.HoseDropFailed += OnDropFailed;
            _seg.Completed += OnCompleted;
            Each(c => c.SetState(FLCharacter.State.LevelStart));
            SpawnFoam();
        }

        void Start() => SpawnFoam();   // FLVfxAudio.Instance may not exist yet when the first segment's OnEnable runs

        void SpawnFoam()
        {
            // reference L1_e..h: soap foam at the girl's feet from level start (FoamController / VFX_Final_Bubbles).
            // ESTIMATED: spawned at GirlTransform since the FoamController placement code is not recovered.
            if (girl && !_foam && FLVfxAudio.Instance && FLVfxAudio.Instance.finalBubbles)
                _foam = FLVfxAudio.Instance.SpawnLoop(FLVfxAudio.Instance.finalBubbles, girl.transform.parent, Vector3.zero);
        }

        GameObject _foam;

        void OnDisable()
        {
            _seg.HoseGrabbed -= OnGrab;
            _seg.HoseConnected -= OnConnected;
            _seg.HoseDropFailed -= OnDropFailed;
            _seg.Completed -= OnCompleted;
        }

        void OnGrab(FLCorrugatedHose h) => Each(c => c.SetState(FLCharacter.State.HosePickUp));
        // RECOVERED PipesController.ConnectMovableHose @0x10E55A8: SetState(HoseConnected, waitTime 2.0, onComplete) and
        // the callback (@0x10E6820) is SetState(Idle, 2.0): the happy reaction lasts 2 s, then the sad idle returns
        // until SuccessfulFinish (vid2: sad at 322, happy only once the shower runs).
        const float HoseConnectedTime = 2f;
        float _connectedLeft = -1f;

        void OnConnected(FLCorrugatedHose h)
        {
            if (_seg.IsCompleted) return;
            Each(c => c.SetState(FLCharacter.State.HoseConnected));
            _connectedLeft = HoseConnectedTime;
        }

        void Update()
        {
            if (_connectedLeft < 0f) return;
            _connectedLeft -= Time.deltaTime;
            if (_connectedLeft >= 0f) return;
            if (!_seg.IsCompleted)
                Each(c => { if (c.Current == FLCharacter.State.HoseConnected) c.SetState(FLCharacter.State.Idle); });
        }
        void OnDropFailed(FLCorrugatedHose h) => Each(c => c.SetState(FLCharacter.State.Idle));
        void OnCompleted() => Each(c => c.SetState(FLCharacter.State.SuccessfulFinish));

        void Each(System.Action<FLCharacter> a)
        {
            if (plumber) a(plumber);
            if (girl) a(girl);
        }
    }
}
