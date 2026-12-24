using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace WaterFlow
{
    /// <summary>
    /// "PERFECT" card shown after every solved puzzle (original Gui_Screens_InGame_SegmentResult): the white frame closes in
    /// from outside the screen while the camera pulls back a little (the room itself, HUD included, shows through a hole in the
    /// card), until it holds a live picture of the customers on a blue screen, emojis burst out of it, two rockets fly up and explode
    /// into stars and confetti, and the player goes on with CONTINUE. The prefab root is saved inactive and one copy is made
    /// per puzzle (<see cref="Open"/>), so the DynamicElement intros start from the final layout. Times are unscaled.
    /// </summary>
    public class PerfectCard : MonoBehaviour
    {
        [Header("Parts")]
        public HoleImage background;
        [Tooltip("Everything except the blue background; hidden at once on CONTINUE.")] public GameObject content;
        public RectTransform frame, drips, window;
        public RawImage view;
        [Tooltip("Header art, one per puzzle in turn.")] public GameObject[] headers;
        public Button continueButton;
        public RectTransform fxRoot;
        [Header("Picture size (canvas px)")]
        public Vector2 maxView = new Vector2(800f, 650f);
        public Vector2 aspectRange = new Vector2(0.6f, 1.9f);
        [Header("Effects")]
        public Sprite[] emojis;
        [Tooltip("Left rocket, right rocket.")] public Sprite[] rockets;
        public Sprite trail, glow, sparkle, star;
        public AudioClip popupClip;

        const int UiLayer = 5;
        const float FrameBorder = 50f;       // white frame around the picture
        // measured in the original, seconds from the first frame of the zoom
        const float ZoomSec = 0.6f, EmojiAt = 0.6f, RightRocketAt = 0.58f, LeftRocketAt = 0.88f, RocketSec = 1.07f;
        const float ZoomFrom = 1.25f;        // the frame starts this many times larger than what covers the screen
        const float RocketHeight = 250f, FadeOutSec = 0.35f;

        /// <summary>True once the player pressed CONTINUE.</summary>
        public bool Continued { get; private set; }

        class Bit
        {
            public RectTransform rt; public Image img; public Color color;
            public Vector2 pos, vel; public float size, rot, spin, drag, gravity, age, life, grow; public bool flutter;
        }

        class Rocket { public RectTransform rt; public Vector2 from, to; public float start; public bool done; }

        readonly List<Bit> _bits = new List<Bit>();
        readonly Rocket[] _rockets = new Rocket[2];
        Camera _cam;
        RenderTexture _rt;
        float _time;
        bool _emojisOut;

        // the zoom: from the camera as the game left it to the one that puts the customers inside the frame
        bool _zooming;
        Camera _game;
        Vector3 _camPos, _shotCenter;
        float _camSize, _aspect, _pxPerUnit;
        Vector2 _shot, _screen;
        HoleImage _ring;
        SpriteRenderer _room;   // the puzzle's background
        Vector3 _roomScale;
        Bounds _roomBounds;

        static readonly Color[] ConfettiColors =
        {
            new Color(1f, 0.29f, 0.33f), new Color(1f, 0.8f, 0.16f), new Color(0.3f, 0.85f, 0.35f),
            new Color(0.62f, 0.36f, 0.95f), new Color(1f, 0.45f, 0.8f), new Color(1f, 0.55f, 0.15f)
        };

        /// <summary>Puts a new card right below <paramref name="below"/> (the result screen) in its canvas.</summary>
        public static PerfectCard Open(PerfectCard prefab, Transform below, BoardView board, int index)
        {
            var card = Instantiate(prefab, below.parent, false);
            card.name = prefab.name;
            card.transform.SetSiblingIndex(below.GetSiblingIndex());
            card.Setup(board, index);
            card.gameObject.SetActive(true);
            return card;
        }

        void Setup(BoardView board, int index)
        {
            for (int i = 0; i < headers.Length; i++) headers[i].SetActive(i == index % headers.Length);
            continueButton.onClick.AddListener(OnContinue);
            if (!board || !board.cam || !board.TryCustomerBounds(out var b)) { window.gameObject.SetActive(false); return; }

            // the hole of the white frame is the picture itself: the customer's own frame ends up under it. A very wide or tall group gets some room around it instead
            Vector2 shot = b.size;
            float a = Mathf.Clamp(shot.x / Mathf.Max(0.01f, shot.y), aspectRange.x, aspectRange.y);
            shot = new Vector2(Mathf.Max(shot.x, shot.y * a), Mathf.Max(shot.y, shot.x / a));
            float w = Mathf.Min(maxView.x, maxView.y * a);
            var size = new Vector2(w, w / a);
            window.sizeDelta = size;
            frame.sizeDelta = size + Vector2.one * (2f * FrameBorder);
            frame.anchoredPosition = window.anchoredPosition;
            drips.sizeDelta = new Vector2(size.x, drips.sizeDelta.y);
            drips.anchoredPosition = window.anchoredPosition - new Vector2(0f, (frame.sizeDelta.y + drips.sizeDelta.y) * 0.5f - 40f);

            _shot = shot; _aspect = a; _shotCenter = b.center;
            _screen = ((RectTransform)transform).rect.size;
            _pxPerUnit = size.x / shot.x;
            _game = board.cam; _camPos = _game.transform.position; _camSize = _game.orthographicSize;
            _room = Array.Find(board.backgroundTiles, t => t && t.enabled && t.gameObject.activeInHierarchy);
            if (_room) { _roomScale = _room.transform.localScale; _roomBounds = _room.bounds; }
            _ring = new GameObject("Ring", typeof(RectTransform)) { layer = frame.gameObject.layer }.AddComponent<HoleImage>();
            _ring.raycastTarget = false;
            var ring = _ring.rectTransform;
            ring.SetParent(frame, false);
            ring.anchorMin = Vector2.zero; ring.anchorMax = Vector2.one;
            ring.offsetMin = Vector2.one * 20f; ring.offsetMax = Vector2.one * -20f;   // inside the rounded corners
            _ring.SetHole(new Rect(size * -0.5f, size));
            frame.GetComponent<Image>().fillCenter = false;
            window.gameObject.SetActive(false);
            _zooming = true;
            Zoom(0f);
        }

        /// <summary>k 0: the frame is outside the screen, the game as it was; 1: the final layout.</summary>
        void Zoom(float k)
        {
            Vector2 size = window.sizeDelta, to = window.anchoredPosition;
            float start = Mathf.Max(_screen.x / size.x, _screen.y / size.y) * ZoomFrom, s = Mathf.Lerp(start, 1f, k);
            // the lower edge comes in first
            float y = Mathf.Lerp((size.y * start - _screen.y) * 0.5f, to.y, k);
            var at = new Vector2(to.x * k, y);
            var rt = (RectTransform)content.transform;
            rt.localScale = new Vector3(s, s, 1f);
            rt.anchoredPosition = at - to * s;
            background.SetHole(new Rect(at - size * (0.5f * s), size * s));

            float px0 = _screen.y / (2f * _camSize), px = Mathf.Lerp(px0, _pxPerUnit, k);
            Vector2 from = (Vector2)(_shotCenter - _camPos) * px0, q = Vector2.Lerp(from, to, k);
            _game.orthographicSize = _screen.y / (2f * px);
            _game.transform.position = new Vector3(_shotCenter.x - q.x / px, _shotCenter.y - q.y / px, _camPos.z);
            CoverView();
        }

        /// <summary>The background is just as large as the screen: it grows as far as the moving camera would look past its edge.</summary>
        void CoverView()
        {
            if (!_room) return;
            Vector2 off = _game.transform.position - _roomBounds.center, half = _roomBounds.extents;
            float h = _game.orthographicSize, w = h * _game.aspect;
            _room.transform.localScale = _roomScale * Mathf.Max(1f, (Mathf.Abs(off.x) + w) / half.x, (Mathf.Abs(off.y) + h) / half.y);
        }

        /// <summary>Gives the game its camera back; from here on a camera of its own draws the picture.</summary>
        public void EndZoom()
        {
            if (!_zooming) return;
            Zoom(1f);
            _zooming = false;
            RestoreCamera();
            background.SetHole(default);
            if (_ring) Destroy(_ring.gameObject);
            frame.GetComponent<Image>().fillCenter = true;
            window.gameObject.SetActive(true);
            OpenView();
        }

        void RestoreCamera()
        {
            if (!_game) return;
            _game.orthographicSize = _camSize;
            _game.transform.position = _camPos;
            if (_room) _room.transform.localScale = _roomScale;
        }

        void OpenView()
        {
            var size = window.sizeDelta;
            // no alpha channel in the picture: the sprites' soft edges must not let the blue through
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565;
            _rt = new RenderTexture(Mathf.RoundToInt(size.x * 1.25f), Mathf.RoundToInt(size.y * 1.25f), 24, format) { name = "PerfectCardView" };
            _cam = new GameObject("PerfectCardCamera").AddComponent<Camera>();
            _cam.CopyFrom(_game);
            _cam.rect = new Rect(0f, 0f, 1f, 1f);
            _cam.cullingMask &= ~(1 << UiLayer);
            _cam.depth = _game.depth - 10f;
            _cam.targetTexture = _rt;
            _cam.orthographic = true;
            _cam.orthographicSize = _shot.y * 0.5f;
            _cam.aspect = _aspect;
            _cam.transform.position = new Vector3(_shotCenter.x, _shotCenter.y, _camPos.z);
            view.texture = _rt;
        }

        void Start()
        {
            if (VfxAudio.Instance) VfxAudio.Instance.OneShot(popupClip);
        }

        void OnContinue()
        {
            if (Continued) return;
            EndZoom();
            Continued = true;
            content.SetActive(false);
            ReleaseView();
        }

        /// <summary>Uncovers the game again: the blue stays for <paramref name="hold"/> seconds, then fades, then the card is gone.
        /// With a hold it is the backdrop of the result screen, whose own background canvas sorts at -10.</summary>
        public void Close(float hold)
        {
            background.raycastTarget = false;   // the next puzzle is already running
            if (hold > 0f)
            {
                var canvas = gameObject.AddComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = -20;
            }
            background.DOFade(0f, FadeOutSec).SetDelay(hold).SetUpdate(true).SetLink(gameObject).OnComplete(() => Destroy(gameObject));
        }

        void OnDestroy() { if (_zooming) RestoreCamera(); ReleaseView(); }

        void ReleaseView()
        {
            if (_cam) Destroy(_cam.gameObject);
            if (view) view.texture = null;
            if (_rt) { _rt.Release(); Destroy(_rt); }
            _cam = null; _rt = null;
        }

        // ================================================================== effects

        void Update()
        {
            if (Continued) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _time += dt;
            if (_zooming)
            {
                if (_time < ZoomSec) Zoom(0.5f - 0.5f * Mathf.Cos(Mathf.PI * _time / ZoomSec));
                else EndZoom();
            }
            if (!_emojisOut && _time >= EmojiAt) { _emojisOut = true; EmojiBurst(); }
            StepRocket(0, LeftRocketAt, -1f);
            StepRocket(1, RightRocketAt, 1f);
            for (int i = _bits.Count - 1; i >= 0; i--) if (!Step(_bits[i], dt)) { Destroy(_bits[i].rt.gameObject); _bits.RemoveAt(i); }
        }

        void EmojiBurst()
        {
            Vector2 c = window.anchoredPosition, half = frame.sizeDelta * 0.5f;
            Add(glow, new Color(1f, 0.95f, 0.7f, 0.9f), c, Vector2.zero, half.magnitude * 1.6f, 0.45f, grow: 0.5f);
            const int n = 14;
            for (int i = 0; i < n; i++)
            {
                float ang = (i + UnityEngine.Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / n;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Add(emojis[i % emojis.Length], Color.white, c + Vector2.Scale(dir, half) * UnityEngine.Random.Range(0.15f, 0.4f), dir * UnityEngine.Random.Range(1000f, 1900f),
                    UnityEngine.Random.Range(80f, 160f), UnityEngine.Random.Range(0.9f, 1.4f), drag: 3.5f, spin: UnityEngine.Random.Range(-70f, 70f));
                Add(sparkle, Color.white, c + Vector2.Scale(dir, half), dir * UnityEngine.Random.Range(200f, 700f),
                    UnityEngine.Random.Range(35f, 70f), UnityEngine.Random.Range(0.5f, 1f), drag: 2f);
            }
        }

        void StepRocket(int i, float start, float side)
        {
            if (_time < start) return;
            var r = _rockets[i];
            if (r == null)
            {
                float bottom = -fxRoot.rect.height * 0.5f - RocketHeight;
                r = _rockets[i] = new Rocket { start = start, from = new Vector2(side * 540f, bottom), to = side > 0f ? new Vector2(50f, fxRoot.rect.height * 0.367f) : new Vector2(-124f, fxRoot.rect.height * 0.333f) };
                r.rt = NewImage(null, Color.clear, "Rocket").rectTransform;   // holder: trail below, rocket on top
                var dir = r.to - r.from;
                r.rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                var t = NewImage(trail, new Color(1f, 1f, 1f, 0.8f), "Trail").rectTransform;
                t.SetParent(r.rt, false); t.pivot = new Vector2(0.5f, 1f);
                t.anchoredPosition = new Vector2(0f, -RocketHeight * 0.35f); t.sizeDelta = new Vector2(110f, 420f);
                var s = rockets[i];
                var body = NewImage(s, Color.white, "Body").rectTransform;
                body.SetParent(r.rt, false); body.anchoredPosition = Vector2.zero;
                body.sizeDelta = new Vector2(RocketHeight * s.rect.width / s.rect.height, RocketHeight);
            }
            if (r.done) return;
            float k = (_time - r.start) / RocketSec;
            if (k < 1f) { r.rt.anchoredPosition = Vector2.LerpUnclamped(r.from, r.to, k); return; }
            r.done = true;
            Destroy(r.rt.gameObject);
            Explode(r.to);
            if (i == 1 && VfxAudio.Instance) VfxAudio.Instance.PlayConfetti();   // first burst: sound + confetti rain
        }

        void Explode(Vector2 at)
        {
            Add(glow, new Color(1f, 0.92f, 0.55f), at, Vector2.zero, 720f, 0.5f, grow: 0.6f);
            Add(glow, Color.white, at, Vector2.zero, 420f, 0.35f, grow: 0.8f);
            for (int i = 0; i < 18; i++)
                Add(star, Color.Lerp(new Color(1f, 0.83f, 0.2f), new Color(1f, 1f, 0.8f), UnityEngine.Random.value), at, RandomDir() * UnityEngine.Random.Range(250f, 950f),
                    UnityEngine.Random.Range(40f, 100f), UnityEngine.Random.Range(0.5f, 0.95f), drag: 3f, spin: UnityEngine.Random.Range(-200f, 200f));
            for (int i = 0; i < 26; i++)
            {
                var b = Add(null, ConfettiColors[UnityEngine.Random.Range(0, ConfettiColors.Length)], at, RandomDir() * UnityEngine.Random.Range(300f, 1300f) + Vector2.up * 250f,
                    UnityEngine.Random.Range(16f, 30f), UnityEngine.Random.Range(1.8f, 3f), drag: 2f, spin: UnityEngine.Random.Range(-300f, 300f));
                b.gravity = 900f; b.flutter = true;
            }
        }

        static Vector2 RandomDir()
        {
            float a = UnityEngine.Random.value * Mathf.PI * 2f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        /// <summary>One flying sprite; <paramref name="grow"/> = start size as a part of the full size (1 = full size at once).</summary>
        Bit Add(Sprite s, Color c, Vector2 pos, Vector2 vel, float size, float life, float drag = 0f, float spin = 0f, float grow = 0.3f)
        {
            var img = NewImage(s, c, "Fx");
            var b = new Bit { rt = img.rectTransform, img = img, color = c, pos = pos, vel = vel, size = size, life = life, drag = drag, spin = spin, grow = grow };
            _bits.Add(b);
            Step(b, 0f);
            return b;
        }

        Image NewImage(Sprite s, Color c, string objectName)
        {
            var go = new GameObject(objectName, typeof(RectTransform)) { layer = fxRoot.gameObject.layer };
            go.transform.SetParent(fxRoot, false);
            var img = go.AddComponent<Image>();
            img.sprite = s; img.color = c; img.raycastTarget = false;
            return img;
        }

        static bool Step(Bit b, float dt)
        {
            b.age += dt;
            if (b.age >= b.life) return false;
            b.vel *= Mathf.Exp(-b.drag * dt);
            b.vel.y -= b.gravity * dt;
            b.pos += b.vel * dt;
            b.rot += b.spin * dt;
            float k = b.age / b.life, size = b.size * Mathf.Lerp(b.grow, 1f, Mathf.Clamp01(b.age / 0.18f));
            b.rt.anchoredPosition = b.pos;
            b.rt.sizeDelta = b.flutter ? new Vector2(size, size * 0.6f * Mathf.Abs(Mathf.Cos(b.age * 9f + b.size))) : new Vector2(size, size);
            b.rt.localRotation = Quaternion.Euler(0f, 0f, b.rot);
            var c = b.color; c.a *= Mathf.Clamp01((1f - k) / 0.45f);
            b.img.color = c;
            return true;
        }
    }
}
