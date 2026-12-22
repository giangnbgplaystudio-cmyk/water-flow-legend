using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowLegend
{
    /// <summary>
    /// Runtime of Gui_Screens_InGame (InGameScreen + SegmentsProgressBar + GameStageItem + SegmentResultScreen) bound to FLLevel.
    /// Layout/sprites/tween settings are RECOVERED from the prefab; the state logic follows method names (SetFilled, Show...)
    /// and the reference capture (PERFECT card with CONTINUE between segments) — ESTIMATED where noted.
    /// </summary>
    public class FLHud : MonoBehaviour
    {
        public FLLevel level;
        public TMP_Text levelText;
        [System.Serializable] public class StageItem { public GameObject empty, filled; public float animScale = 1.3f, scaleDuration = 0.3f; }
        public StageItem[] stages;
        public Button homeButton, resetButton;
        [Header("Segment result (PERFECT card)")]
        public GameObject segmentResult;
        public GameObject resultBackground;          // flat cyan Image, enabled at runtime (sprite-less in prefab)
        public GameObject waterWinLabel;              // LabelsHandler: image picked by liquid type (Water -> ImageBubbleWin, ESTIMATED)
        public Button continueButton;
        public GameObject winButtons, loseButtons;
        public GameObject roomWindow;                 // WindowRootSmall: card behind the room view (capture L1_d)
        public RectTransform roomMask;                // MaskSmall: shape/position of the room view
        public AudioSource sfx;
        public AudioClip segmentWinClip;
        Camera _roomCam; RenderTexture _roomRt; RawImage _roomImage;
        [Tooltip("SafeArea node: anchored to Screen.safeArea at runtime (the original's SafeArea component is disabled; " +
                 "applied here so Home/Reset/LEVEL stay out of notches and punch-holes). Found by name when empty.")]
        public RectTransform safeArea;
        [Tooltip("Off when another game mode (Plumber Rush) drives this HUD: only the safe area is applied, no FL level hooks.")]
        public bool driveLevel = true;
        Rect _appliedSafe = new Rect(-1f, -1f, 0f, 0f);

        void Awake()
        {
            if (!safeArea)
            {
                var t = transform.Find("SafeArea");
                if (t) safeArea = t as RectTransform;
            }
            ApplySafeArea();
        }

        void LateUpdate() => ApplySafeArea();

        Vector2 _appliedRoot;

        void ApplySafeArea()
        {
            if (!safeArea) return;
            var r = FLSafeArea.Normalized;
            var rootSize = ((RectTransform)transform).rect.size;
            if (r == _appliedSafe && rootSize == _appliedRoot) return;
            _appliedSafe = r; _appliedRoot = rootSize;
            safeArea.anchorMin = r.min;
            safeArea.anchorMax = r.max;
            // full-screen layers under SafeArea keep covering the whole screen (notch strip included)
            var fade = safeArea.Find("FadeIn") as RectTransform;
            CoverParentOf(fade, r, rootSize);
            if (resultBackground) CoverParentOf(resultBackground.transform as RectTransform, r, rootSize);
        }

        /// <summary>Stretches t (full-stretch child somewhere under SafeArea, whose ancestors up to SafeArea are full-stretch)
        /// back over the safe-area insets.</summary>
        void CoverParentOf(RectTransform t, Rect safe, Vector2 rootSize)
        {
            if (!t || t.anchorMin != Vector2.zero || t.anchorMax != Vector2.one) return;
            t.offsetMin = new Vector2(-safe.xMin * rootSize.x, -safe.yMin * rootSize.y);
            t.offsetMax = new Vector2((1f - safe.xMax) * rootSize.x, (1f - safe.yMax) * rootSize.y);
        }

        void Start()
        {
            if (!driveLevel) { if (segmentResult) segmentResult.SetActive(false); return; }
            if (!level) level = FindFirstObjectByType<FLLevel>();
            if (levelText) levelText.text = "LEVEL " + level.levelNumber;
            level.SegmentStarted += OnSegmentStarted;
            level.SegmentCompleted += OnSegmentCompleted;
            if (continueButton) continueButton.onClick.AddListener(OnContinue);
            if (resetButton) resetButton.onClick.AddListener(() => UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name));
            if (segmentResult) segmentResult.SetActive(false);
            level.autoAdvance = false;   // the original waits for CONTINUE on the segment result card
            OnSegmentStarted(level.CurrentIndex);
        }

        void OnSegmentStarted(int index)
        {
            for (int i = 0; i < stages.Length; i++) SetFilled(i, i < index, false);
            if (segmentResult) segmentResult.SetActive(false);
        }

        void SetFilled(int i, bool filled, bool animate)
        {
            var s = stages[i];
            if (s.empty) s.empty.SetActive(!filled);
            if (s.filled)
            {
                s.filled.SetActive(filled);
                if (filled && animate)
                {
                    var t = s.filled.transform.parent;  // GameStageItem root
                    t.DOKill();
                    t.localScale = Vector3.one;
                    t.DOScale(s.animScale, s.scaleDuration * 0.5f).SetLoops(2, LoopType.Yoyo);
                }
            }
        }

        void OnSegmentCompleted(int index)
        {
            if (index < stages.Length) SetFilled(index, true, true);
            if (!segmentResult) { level.Continue(); return; }
            segmentResult.SetActive(true);
            if (resultBackground) resultBackground.SetActive(true);
            if (waterWinLabel) waterWinLabel.SetActive(true);
            if (winButtons) winButtons.SetActive(true);
            if (loseButtons) loseButtons.SetActive(false);
            ShowRoomWindow();
            foreach (var d in segmentResult.GetComponentsInChildren<FLDynamicElement>()) d.Play();
            if (sfx && segmentWinClip) sfx.PlayOneShot(segmentWinClip);
        }

        /// <summary>ESTIMATED port of SegmentCamera + MaskSmall: render the segment's room into the framed window.</summary>
        void ShowRoomWindow()
        {
            if (!roomWindow || level.Current == null) return;
            Renderer room = null;
            // the room's baked sprite
            foreach (var r in level.Current.GetComponentsInChildren<SpriteRenderer>())
                if (r.name.StartsWith("Room_")) { room = r; break; }
            if (!room) return;
            var rt = roomMask ? roomMask : (RectTransform)roomWindow.transform;
            if (!_roomImage)
            {
                // a copy of MaskSmall placed above the card, used as a stencil mask for the camera view
                var maskGo = new GameObject("RoomViewMask", typeof(RectTransform)) { layer = 5 };
                var mrt = (RectTransform)maskGo.transform;
                mrt.SetParent(roomWindow.transform, false);
                mrt.anchorMin = mrt.anchorMax = new Vector2(0.5f, 0.5f);
                mrt.sizeDelta = rt.sizeDelta;
                mrt.position = rt.position;
                var mimg = maskGo.AddComponent<Image>();
                var src = rt.GetComponent<Image>();
                if (src) { mimg.sprite = src.sprite; mimg.type = src.type; }
                maskGo.AddComponent<Mask>().showMaskGraphic = false;
                var go = new GameObject("RoomView", typeof(RectTransform)) { layer = 5 };
                var irt = (RectTransform)go.transform;
                irt.SetParent(mrt, false);
                irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
                irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
                _roomImage = go.AddComponent<RawImage>();
                rt = mrt;
                _roomRt = new RenderTexture(512, Mathf.RoundToInt(512 * rt.rect.height / Mathf.Max(1, rt.rect.width)), 24);
                var camGo = new GameObject("SegmentCamera");
                _roomCam = camGo.AddComponent<Camera>();
                _roomCam.CopyFrom(level.Current.targetCamera);
                _roomCam.cullingMask &= ~(1 << 5);
                _roomCam.targetTexture = _roomRt;
                _roomImage.texture = _roomRt;
            }
            var b = room.bounds;
            _roomCam.enabled = true;
            _roomCam.transform.position = new Vector3(b.center.x, b.center.y, level.Current.targetCamera.transform.position.z);
            _roomCam.aspect = _roomRt.width / (float)_roomRt.height;
            _roomCam.orthographicSize = Mathf.Max(b.extents.y, b.extents.x / _roomCam.aspect);
            roomWindow.SetActive(true);
        }

        void OnContinue()
        {
            if (_roomCam) _roomCam.enabled = false;
            if (segmentResult) segmentResult.SetActive(false);
            level.Continue();
        }
    }
}
