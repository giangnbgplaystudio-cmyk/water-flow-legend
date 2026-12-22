using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace WaterFlow
{
    /// <summary>
    /// "PERFECT" card shown after every solved puzzle (original Gui_Screens_InGame_SegmentResult): the room zooms out into a
    /// framed live picture of the customers on a flat blue screen, emojis burst out of it, two rockets fly up and explode
    /// into stars and confetti, and the player goes on with CONTINUE. The prefab root is saved inactive and one copy is made
    /// per puzzle (<see cref="Open"/>), so the DynamicElement intros start from the final layout. Times are unscaled.
    /// </summary>
    public class PerfectCard : MonoBehaviour
    {
        [Header("Parts")]
        public Image background;
        [Tooltip("Everything except the blue background; hidden at once on CONTINUE.")] public GameObject content;
        public RectTransform frame, drips, window;
        public RawImage view;
        [Tooltip("Header art, one per puzzle in turn.")] public GameObject[] headers;
        public Button continueButton;
        public RectTransform fxRoot;
        [Header("Picture size (canvas px)")]
        public Vector2 maxView = new Vector2(800f, 650f);
        public Vector2 aspectRange = new Vector2(0.75f, 1.9f);
        [Header("Effects")]
        public Sprite[] emojis;
        [Tooltip("Left rocket, right rocket.")] public Sprite[] rockets;
        public Sprite trail, glow, sparkle, star;
        public AudioClip popupClip;

        const int UiLayer = 5;
        const float FrameBorder = 50f;       // white frame around the picture
        const float EmojiAt = 0.7f, RightRocketAt = 1.1f, LeftRocketAt = 1.3f, RocketSec = 0.85f;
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

            // the shot keeps the customers' shape; a very wide or tall group gets some room around it instead
            Vector2 shot = (Vector2)b.size * 1.04f;
            float a = Mathf.Clamp(shot.x / Mathf.Max(0.01f, shot.y), aspectRange.x, aspectRange.y);
            shot = new Vector2(Mathf.Max(shot.x, shot.y * a), Mathf.Max(shot.y, shot.x / a));
            float w = Mathf.Min(maxView.x, maxView.y * a);
            var size = new Vector2(w, w / a);
            window.sizeDelta = size;
            frame.sizeDelta = size + Vector2.one * (2f * FrameBorder);
            frame.anchoredPosition = window.anchoredPosition;
            drips.sizeDelta = new Vector2(size.x, drips.sizeDelta.y);
            drips.anchoredPosition = window.anchoredPosition - new Vector2(0f, (frame.sizeDelta.y + drips.sizeDelta.y) * 0.5f - 40f);

            // no alpha channel in the picture: the sprites' soft edges must not let the blue through
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565;
            _rt = new RenderTexture(Mathf.RoundToInt(size.x * 1.25f), Mathf.RoundToInt(size.y * 1.25f), 24, format) { name = "PerfectCardView" };
            _cam = new GameObject("PerfectCardCamera").AddComponent<Camera>();
            _cam.CopyFrom(board.cam);
            _cam.rect = new Rect(0f, 0f, 1f, 1f);
            _cam.cullingMask &= ~(1 << UiLayer);
            _cam.depth = board.cam.depth - 10f;
            _cam.targetTexture = _rt;
            _cam.orthographic = true;
            _cam.orthographicSize = shot.y * 0.5f;
            _cam.aspect = a;
            _cam.transform.position = new Vector3(b.center.x, b.center.y, board.cam.transform.position.z);
            view.texture = _rt;
        }

        void Start()
        {
            if (VfxAudio.Instance) VfxAudio.Instance.OneShot(popupClip);
        }

        void OnContinue()
        {
            if (Continued) return;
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

        void OnDestroy() => ReleaseView();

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
                Add(emojis[i % emojis.Length], Color.white, c + Vector2.Scale(dir, half) * 0.8f, dir * UnityEngine.Random.Range(260f, 560f),
                    UnityEngine.Random.Range(80f, 160f), UnityEngine.Random.Range(0.9f, 1.3f), drag: 1.8f, spin: UnityEngine.Random.Range(-70f, 70f));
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
                r = _rockets[i] = new Rocket { start = start, from = new Vector2(side * 430f, bottom), to = new Vector2(side * 150f, side > 0f ? 480f : 450f) };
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
