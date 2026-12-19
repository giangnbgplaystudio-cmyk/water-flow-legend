using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FlowLegend
{
    /// <summary>
    /// Port of TutorialController + TutorialAnnouncer + TutorialCalculator (level 1 "DRAG TO CONNECT" hint).
    /// Method bodies were disassembled from libil2cpp.so (ARMv7) at the RVAs listed in dump.cs:
    ///   TutorialController.TryPlayTutorial 0x10473DC, CreateAnimSequence 0x104BC64, Update 0x104B86C,
    ///   SetTutorialPausedState 0x104B8D0, StopTutorial 0x1044CB0, Input_OnPointerDown/Up 0x104C058/0x104C068,
    ///   TutorialAnnouncer.Initialize 0x1000620, SetPauseState 0x10009DC, TutorialCalculator.CountPoints 0x104AF04,
    ///   LevelSegment.UpdateTutorialsAsync MoveNext 0x10468F8, LevelSegment.PipesController_OnHoseConnected 0x10460A0.
    /// The prefabs (Prefabs/Gui/Tutorial/TutorAnnouncer, TutorFinger) are pre-built by FlowLegendResultTutorialBuilder
    /// and toggled here instead of Resources.Load + Instantiate.
    /// </summary>
    public class FLTutorial : MonoBehaviour
    {
        [Header("Wiring")]
        public FLLevel level;
        public Canvas canvas;                    // Gui_UIManager root canvas (scaleFactor used by CountPoints)
        public RectTransform announcer;          // TutorAnnouncer root
        public TMP_Text announcerLabel;          // TutorialAnnouncer.lable ("Text")
        public Image finger;                     // TutorFinger image (pivot = fingertip)

        [Header("When")]
        // RECOVERED: UpdateTutorialsAsync 0x10468F8 only adds a TutorialController while
        // IPlayerDataService.WasFirstSegmentCompleted (interface slot 10) is false, i.e. the very first segment of the game.
        public int tutorialLevelNumber = 1;      // RECOVERED: see above (first segment of the game = Level 1 / Segment_P_1)
        public int tutorialSegmentIndex = 0;     // RECOVERED: see above
        // ESTIMATED: the original persists WasFirstSegmentCompleted; off by default so the hint shows on every scene reload here.
        public bool rememberFirstSegmentCompleted = false;
        const string FirstSegmentKey = "fl_was_first_segment_completed"; // ESTIMATED: PlayerPrefs stand-in for PlayerDataService

        [Header("Announcer (TutorialAnnouncer.Initialize call in TryPlayTutorial)")]
        // RECOVERED: key "label_tutorial_drag_to_connect" (string literal 0x3E09F04) -> en table "Drag<br>to connect", then .ToUpper()
        public string announcerText = "DRAG<br>TO CONNECT";
        public float announcerDelay = 0f;        // RECOVERED: Initialize(text, delay = 0, ...) @0x1047A28
        public float announcerMaxTextSize = 65f; // RECOVERED: maxTextSize = 0x42820000 (65) -> fontSizeMax
        public float announcerBounceTime = 0.8f; // RECOVERED: bounceTime = 0x3F4CCCCD (0.8)
        public float announcerFadeIn = 0.5f;     // RECOVERED: Graphic.DOFade(1, 0.5) @0x1000824
        public float announcerBounceScale = 1.18f; // RECOVERED: DOScale(0x3F970A3D = 1.18, bounceTime).SetEase(OutSine) @0x100085C

        [Header("Finger (CreateAnimSequence 0x104BC64)")]
        public float fingerStartScale = 1.5f;    // RECOVERED: localScale = Vector3.one * 1.5
        public float fingerAppearTime = 0.4f;    // RECOVERED: DOScale(Vector3.one, 0.4).SetEase(OutQuad)
        public float fingerFadeInTime = 0.5f;    // RECOVERED: Join(DOFade(1, 0.5))
        public float fingerMoveTime = 1.2f;      // RECOVERED: Append(DOLocalMove(end, 1.2)) (no SetEase -> DOTween default)
        public Ease fingerMoveEase = Ease.OutQuad; // ESTIMATED: DOTween default ease (original DOTweenSettings asset not decodable)
        public float fingerFadeOutTime = 0.3f;   // RECOVERED: Append(DOFade(0, 0.3)), SetLoops(-1, Restart)

        [Header("Inactivity")]
        public float inactivityTimer = 4f;       // RECOVERED: const InactivityTimer = 4

        Sequence _fingerSeq, _announcerSeq;
        Tween _announcerWait, _announcerFade;
        float _inactivity;
        bool _canCountTime, _playing, _tried;
        FLLevelSegment _segment;

        void Start()
        {
            if (!level) level = FindFirstObjectByType<FLLevel>();
            if (!canvas) canvas = GetComponentInParent<Canvas>();
            if (announcer) announcer.gameObject.SetActive(false);
            if (finger) finger.gameObject.SetActive(false);
            if (!level) return;
            level.SegmentStarted += OnSegmentStarted;
            level.SegmentCompleted += OnSegmentCompleted;
            if (level.Current != null) OnSegmentStarted(level.CurrentIndex);
        }

        void OnDestroy()
        {
            if (level) { level.SegmentStarted -= OnSegmentStarted; level.SegmentCompleted -= OnSegmentCompleted; }
            StopTutorial();
        }

        void OnSegmentStarted(int index)
        {
            StopTutorial();   // RECOVERED: LevelSegment.DisposeSegment calls StopTutorial
            if (_tried || level.levelNumber != tutorialLevelNumber || index != tutorialSegmentIndex) return;
            if (rememberFirstSegmentCompleted && PlayerPrefs.GetInt(FirstSegmentKey, 0) == 1) return;
            _tried = true;
            StartCoroutine(TryPlayTutorial(level.Current));
        }

        void OnSegmentCompleted(int index)
        {
            if (index == tutorialSegmentIndex && rememberFirstSegmentCompleted) PlayerPrefs.SetInt(FirstSegmentKey, 1);
            StopTutorial();
        }

        System.Collections.IEnumerator TryPlayTutorial(FLLevelSegment seg)
        {
            // RECOVERED: UpdateTutorialsAsync awaits Task.Yield() before TryPlayTutorial. Here we also wait until
            // FLLevelSegment.Start has built the pipe ends (ESTIMATED: our segment builds ends in Start).
            yield return null;
            for (int i = 0; i < 30 && seg && (seg.hoses == null || seg.hoses.Length == 0 || seg.hoses[0].freeEnd == null); i++) yield return null;
            if (!seg || seg.IsCompleted || !TryCalculatePathPoints(seg, out var startWorld, out var endWorld)) yield break;
            _segment = seg;
            var cam = seg.targetCamera ? seg.targetCamera : Camera.main;

            // ---- TutorialAnnouncer (positioned on LevelSegmentBase.tutorialTextRoot, RECOVERED @0x10478A4..0x10479F4)
            if (announcer && announcerLabel)
            {
                if (seg.tutorialTextRoot) announcer.localPosition = WorldToCanvasLocal(cam, seg.tutorialTextRoot.position);
                InitializeAnnouncer(announcerText, announcerDelay, announcerMaxTextSize, announcerBounceTime);
            }
            // ---- TutorFinger
            if (finger)
            {
                finger.gameObject.SetActive(true);
                CreateAnimSequence(WorldToCanvasLocal(cam, startWorld), WorldToCanvasLocal(cam, endWorld));
            }
            _playing = true;
            _canCountTime = false;   // RECOVERED: ctor default; only Input_OnPointerUp arms the inactivity timer
            _inactivity = 0f;
        }

        /// <summary>
        /// TutorialCalculator.TryCalculatePathPoints: from = the first hose's movable connector, to = the nearest free
        /// connector (min-distance loop starting at float.MaxValue @0x104A750, RECOVERED). Candidate filtering ESTIMATED:
        /// free (unlinked) non-hose ends whose green hose coupler is visible.
        /// </summary>
        bool TryCalculatePathPoints(FLLevelSegment seg, out Vector3 start, out Vector3 end)
        {
            start = end = Vector3.zero;
            FLCorrugatedHose hose = null;
            foreach (var h in seg.hoses)   // ESTIMATED: GetFirstHose walks from firstConnectors[0]; segment order used here
                if (h && h.movableConnector && (h.freeEnd == null || h.freeEnd.linked == null)) { hose = h; break; }
            if (!hose) return false;
            start = hose.movableConnector.position;
            float best = float.MaxValue; bool found = false;
            foreach (var p in seg.pipes)
            {
                if (!p || p.isHose) continue;
                foreach (var e in p.ends)
                {
                    if (e.linked != null || !e.hoseVisual || !e.hoseVisual.gameObject.activeInHierarchy) continue;
                    float d = (e.hoseVisual.position - start).sqrMagnitude;
                    if (d < best) { best = d; end = e.hoseVisual.position; found = true; }
                }
            }
            return found;
        }

        /// <summary>
        /// RECOVERED (TutorialCalculator.CountPoints 0x104AF04 / TryPlayTutorial): (WorldToViewportPoint(p) - (0.5,0.5))
        /// -> ViewportToScreenPoint -> / canvas.scaleFactor, used as localPosition under the screen root (canvas centre).
        /// </summary>
        Vector3 WorldToCanvasLocal(Camera cam, Vector3 world)
        {
            if (!cam) return Vector3.zero;
            Vector3 v = cam.WorldToViewportPoint(world);
            Vector3 s = cam.ViewportToScreenPoint(new Vector3(v.x - 0.5f, v.y - 0.5f, 0f));
            float k = canvas ? Mathf.Max(1e-4f, canvas.scaleFactor) : 1f;
            return new Vector3(s.x / k, s.y / k, 0f);   // ESTIMATED: z flattened (original keeps viewport depth / scale)
        }

        // ---------------- TutorialAnnouncer ----------------
        void InitializeAnnouncer(string text, float delay, float maxTextSize, float bounceTime)
        {
            announcer.gameObject.SetActive(true);
            announcerLabel.text = text;                    // RECOVERED: Translate(key).ToUpper()
            announcerLabel.fontSizeMax = maxTextSize;      // RECOVERED: set_fontSizeMax(maxTextSize)
            var g = (Graphic)announcerLabel;
            var c = g.color; c.a = 0f; g.color = c;        // RECOVERED: ColorExtension.SetA(color, 0)
            _announcerFade?.Kill();
            _announcerFade = g.DOFade(1f, announcerFadeIn); // RECOVERED: standalone tween (not in the sequence)
            var t = announcerLabel.transform;
            t.localScale = Vector3.one;
            _announcerSeq?.Kill();
            _announcerSeq = DOTween.Sequence()
                .Append(t.DOScale(announcerBounceScale, bounceTime).SetEase(Ease.OutSine))   // RECOVERED: ease 3
                .Append(t.DOScale(1f, bounceTime).SetEase(Ease.InSine))                      // RECOVERED: ease 2
                .SetLoops(-1, LoopType.Restart)                                              // RECOVERED: SetLoops(-1)
                .SetLink(gameObject);
            _announcerSeq.Pause();                                                           // RECOVERED: Pause, then DelayedCall(delay, Play)
            _announcerWait?.Kill();
            _announcerWait = DOVirtual.DelayedCall(delay, () => _announcerSeq.Play()).SetLink(gameObject);
        }

        void SetAnnouncerPaused(bool paused)
        {
            if (!announcer) return;
            if (paused)
            {
                _announcerWait?.Kill();                    // RECOVERED: SetPauseState(true): Kill wait, Pause+Rewind, SetActive(false)
                _announcerSeq?.Pause();
                _announcerSeq?.Rewind();
                announcer.gameObject.SetActive(false);
            }
            else
            {
                announcer.gameObject.SetActive(true);      // RECOVERED: SetPauseState(false): SetActive(true), Play
                _announcerSeq?.Play();
            }
        }

        // ---------------- TutorialController ----------------
        void CreateAnimSequence(Vector3 startPoint, Vector3 endPoint)
        {
            var t = finger.transform;
            _fingerSeq?.Kill();
            _fingerSeq = DOTween.Sequence();
            t.localPosition = startPoint;                                     // RECOVERED: Transform.set_localPosition(start)
            t.localScale = Vector3.one * fingerStartScale;                    // RECOVERED: Vector3.one * 1.5
            var c = finger.color; c.a = 0f; finger.color = c;                 // RECOVERED: SetA(color, 0)
            _fingerSeq.Append(t.DOScale(Vector3.one, fingerAppearTime).SetEase(Ease.OutQuad)); // RECOVERED: 0.4, ease 6
            _fingerSeq.Join(finger.DOFade(1f, fingerFadeInTime));            // RECOVERED: Join(DOFade(1, 0.5))
            _fingerSeq.Append(t.DOLocalMove(endPoint, fingerMoveTime).SetEase(fingerMoveEase)); // RECOVERED 1.2 s
            _fingerSeq.Append(finger.DOFade(0f, fingerFadeOutTime));         // RECOVERED: Append(DOFade(0, 0.3))
            _fingerSeq.SetLoops(-1, LoopType.Restart);                        // RECOVERED: SetLoops(-1), loopType 0
            _fingerSeq.SetLink(gameObject);
        }

        void SetTutorialPausedState(bool paused)
        {
            if (!finger) return;
            if (paused)
            {
                _fingerSeq?.Rewind();                       // RECOVERED: Rewind + SetActive(false)
                finger.gameObject.SetActive(false);
            }
            else
            {
                finger.gameObject.SetActive(true);          // RECOVERED: SetActive(true) + Play
                _fingerSeq?.Play();
            }
            SetAnnouncerPaused(paused);
        }

        void Update()
        {
            if (!_playing) return;
            // RECOVERED: LevelSegment.PipesController_OnHoseConnected -> StopTutorial (polled: FLLevelSegment has no event)
            if (_segment == null || _segment.IsCompleted || HoseConnected(_segment)) { StopTutorial(); return; }

            var pointer = Pointer.current;
            if (pointer != null)
            {
                if (pointer.press.wasPressedThisFrame) { _canCountTime = false; SetTutorialPausedState(true); }  // RECOVERED: Input_OnPointerDown
                if (pointer.press.wasReleasedThisFrame) { _inactivity = 0f; _canCountTime = true; }              // RECOVERED: Input_OnPointerUp
            }
            if (_canCountTime)
            {
                _inactivity += Time.deltaTime;
                if (_inactivity >= inactivityTimer) { _canCountTime = false; SetTutorialPausedState(false); }  // RECOVERED: Update
            }
        }

        static bool HoseConnected(FLLevelSegment seg)
        {
            if (seg.hoses == null) return false;
            foreach (var h in seg.hoses)
                if (h && !h.dragging && h.freeEnd != null && h.freeEnd.linked != null) return true;
            return false;
        }

        public void StopTutorial()
        {
            // RECOVERED: Kill sequence, announcer.Stop (Kill), Destroy finger + announcer. ESTIMATED: deactivated instead of
            // destroyed so the pre-built objects can be reused.
            _playing = false;
            _canCountTime = false;
            _fingerSeq?.Kill(); _fingerSeq = null;
            _announcerSeq?.Kill(); _announcerSeq = null;
            _announcerWait?.Kill(); _announcerWait = null;
            _announcerFade?.Kill(); _announcerFade = null;
            if (finger) finger.gameObject.SetActive(false);
            if (announcer) announcer.gameObject.SetActive(false);
        }
    }
}
