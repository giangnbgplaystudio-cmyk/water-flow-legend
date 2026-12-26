using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// View of one puzzle. Board units (BoardGeometry: 1 cell = 1, origin = bottom-left of the grid) map to world
    /// by <see cref="K"/> + <see cref="Origin"/>, fitted into the portrait camera under the HUD.
    /// Every element is its own prefab (art lives in the prefab); this class only places roots, turns RotationRoot,
    /// switches ElementView states / liquid and spawns the leak VFX. Hoses are corrugated hoses (CorrugatedHose,
    /// green / purple prefabs): fixed start on the anchor port's mouth, eye end snapped onto the plugged port's mouth.
    /// Rules live in PuzzleEngine; <see cref="Refresh"/> mirrors engine state + flow.
    /// </summary>
    public class BoardView : MonoBehaviour
    {
        [Header("Data")]
        public ElementLibrary elementLibrary;
        public LiquidLibrary liquidLibrary;
        public BackgroundLibrary backgroundLibrary;
        [Tooltip("Snap range of the plug, blinking ports, drain speed.")]
        public HoseConfig hoseConfig;
        HoseConfig Feel => hoseConfig ? hoseConfig : hoseConfig = ScriptableObject.CreateInstance<HoseConfig>();
        [Tooltip("The first one shows the puzzle's background over the whole screen, the others are switched off.")]
        public SpriteRenderer[] backgroundTiles = new SpriteRenderer[0];
        [Header("Prefabs")]
        public GameObject socketHighlightPrefab;
        public GameObject plumberPrefab, floorPrefab;
        public Camera cam;

        [Header("Layout (fractions of the screen, ref canvas 1080×1920)")]
        [Tooltip("Shared customer frame: top / bottom edge, fraction of the screen height from the top (ref: 11% .. 31%).")]
        public float frameTop = 0.11f, frameBottom = 0.31f;
        [Tooltip("Board (pipe field + floor strip) fits between the frame bottom and this bottom margin.")]
        public float topReserved = 0.31f;
        public float bottomReserved = 0.012f;
        public float sideMargin = 0.04f;
        [Tooltip("Board-unit content bounds around the N×N grid (x: -L .. N+R, y: -B .. N+T). T reaches the customer inlets " +
                 "(N + 0.3) plus the shortest stub up to the frame.")]
        public float boundLeft = 0.12f, boundRight = 0.12f, boundBottom = 1.14f, boundTop = 0.5f;
        [Tooltip("Top of the floor strip (board y); tub / tanks / plumber stand on it.")]
        public float floorTopY = -0.95f;
        public float plumberScale = 0.8f;
        [Tooltip("How far (board units) the pipe caps are pulled back over the pipe end, so cap + hose plug fit in a one-cell gap.")]
        public float mouthSleeve = 0.054f;
        [Tooltip("One-cell pipes are drawn this much shorter per arm (prefab units), which leaves the hoses room to bend instead of folding.")]
        public float armTrim = 0.13f;
        [Tooltip("Pipe fill sprites (<pipe sprite>_fill): the liquid in every rigid pipe.")]
        public Sprite[] pipeFills = new Sprite[0];
        [Tooltip("How far (board units, at pipe size 1) the pipe cap and the hose plug go into each other when connected, clear margin of both sprites " +
                 "included (~0.021): just enough for the two outlines to touch. More, and the collars overlap.")]
        public float capOverlap = 0.028f;

        [Header("Shadows (ref art)")]
        [Tooltip("WaterFlow/SpriteShadow2D material: the drop shadow of the pipes. Empty = looked up by shader name.")]
        public Material pipeShadowMaterial;
        [Tooltip("Colour of the pipe drop shadow; the same one the hoses use (hose_*.mat _ShadowColor), its alpha is the strength.")]
        public Color pipeShadowColor = PipeShadow.DefaultColor;
        [Tooltip("How far (prefab units) the pipe shadow sticks out past the art on EVERY side. MEASURED on the ref: 2.2 art px.")]
        public float pipeShadowGrow = 0.0136f;
        [Tooltip("How far (prefab units) the shadow is dropped under the art (ref: 3 art px) and pushed right (ref: 1 art px, " +
                 "the light comes from the upper left). Grown by pipeShadowGrow first, so a pipe shows ~0 px of shadow above, " +
                 "~1 px left, ~3 px right and ~5 px below - never a slab shoved off to one side.")]
        public float pipeShadowDrop = 0.0214f;
        public float pipeShadowSide = 0.01f;
        [Tooltip("Sorting order of every pipe shadow: under all pipe art (0..8), over the floor (-5).")]
        public int pipeShadowOrder = -3;
        [Tooltip("Pipe/Basic/pipe_shade.png: the contact shadow a collar throws on the pipe running into it.")]
        public Sprite pipeShade;
        [Tooltip("Strength of that contact shadow (multiplies the art, which is already a soft 11% black).")]
        [Range(0f, 1f)] public float pipeShadeAlpha = 1f;
        [Tooltip("How far (prefab units) the contact shadow shows past the collar's edge; the rest is tucked under the collar.")]
        public float pipeShadeReach = 0.136f;

        Material _shadowMat;

        /// <summary>Shared material of the pipe drop shadows, with the drop scaled to the board.</summary>
        Material ShadowMat()
        {
            if (!_shadowMat)
            {
                var src = pipeShadowMaterial;
                if (!src)
                {
                    var sh = Shader.Find("WaterFlow/SpriteShadow2D");
                    if (!sh) return null;
                    src = new Material(sh);
                }
                _shadowMat = new Material(src) { name = "sprite_shadow (board)", hideFlags = HideFlags.DontSave };
            }
            _shadowMat.SetFloat(ShadowDropId, pipeShadowDrop * PipeSize * ElementScale);
            _shadowMat.SetFloat(ShadowSideId, pipeShadowSide * PipeSize * ElementScale);
            return _shadowMat;
        }

        static readonly int ShadowDropId = Shader.PropertyToID("_ShadowDrop"), ShadowSideId = Shader.PropertyToID("_ShadowSide");

        // prefab geometry: element prefabs at scale 0.55 have 1 board unit = 1.1 world (2 prefab units per cell:
        // pipe d_1 0.4 u = 0.2 cell, joint arms 0.58 u = BoardGeometry.ArmLen 0.29 -> mouth pivots)
        const float PrefabBaseScale = 0.55f, PrefabWorldPerBoard = 1.1f;
        /// <summary>How much thicker than the prefab art every pipe, collar and hose is drawn (game and level editor). The ports,
        /// the pictures and the tanks stay where and as big as they are.</summary>
        public const float PipeSize = 1.2f;
        /// <summary>World thickness of a rigid pipe (d_1, 0.4 prefab units).</summary>
        public float PipeWorld => 0.4f * PipeSize * ElementScale;
        // Part sprites (PPU 140) at scale 1 <-> the hose art drawn at 2.76: hose at scale (elementScale / 2.76)
        const float HoseArtScale = 2.76f;
        /// <summary>Hose feel distances (snap, finger lift) in world units: they follow the board, not the drawn hose size.</summary>
        float HoseUnit => ElementScale / HoseArtScale;

        /// <summary>Size set by hand on the prefab's root: 0.55 = 1 (one cell), 0.8 = drawn 1.45x around the element's own centre.</summary>
        public static float SizeOf(GameObject prefab) => prefab ? prefab.transform.localScale.x / PrefabBaseScale : 1f;

        /// <summary>Same for a hose: the root scale of hose_spring / hose_spring_preplugged times that of its rope prefab, as thick as the pipes.</summary>
        public static float HoseSizeOf(ElementLibrary lib, bool preplugged, GameObject ropePrefab)
        {
            var def = lib ? lib.Find(preplugged ? ElementIds.HosePreplugged : ElementIds.HoseSpring) : null;
            return PipeSize * SizeOf(def != null ? def.prefab2D : null) * (ropePrefab ? ropePrefab.transform.localScale.x : 1f);
        }

        public float K { get; private set; } = 1f;
        public Vector3 Origin { get; private set; }
        public float ElementScale { get; private set; } = 1f;
        public int N { get; private set; } = 3;
        public float ScreenWorldWidth { get; private set; } = 10f;
        public PuzzleEngine Engine { get; private set; }

        public class Elem
        {
            public ElementData d;
            public GameObject go;
            public ElementView view;
            public Transform rotRoot, knob, wheel;
            /// <summary>Customer: everything of the picture (ElementPart.Picture), scaled apart from the pipe.</summary>
            public Transform picture;
            public Bounds pictureBounds;
            /// <summary>Customer drawn with Spine (null: the two still pictures).</summary>
            public CustomerAnim anim;
            /// <summary>Customer: Time.time until which it shows that it got the wrong liquid.</summary>
            public float wrongUntil;
            public Vector3 center, offset0;
            public float angle, scale;
            public Transform[] mouth;
            public Transform[] leakAnchor;
            /// <summary>Customer: opening of its spout, +Y = the way the liquid leaves it (null: no spout); world width of the stream.</summary>
            public Transform showerTip;
            /// <summary>Customer: served, as shown (ApplyFlowView).</summary>
            public bool fed;
            public float showerWidth;
            public ElementView badge;
            public Tween rotTween;
            /// <summary>What a tap on a pipe valve may hit (wheel, arrow); shape: null when the element is not a pipe.</summary>
            public readonly List<Transform> taps = new List<Transform>();
            public PipeShape shape;
            /// <summary>One per pipe drawn in the element (two in the overpass, the double L and the linked valve).</summary>
            public PipeWater[] water;
            /// <summary>Per lane (ports joined inside the element, FlowResult.lane): liquid front (0..1), the port it came in by
            /// (-1: a source), whether the front entered it this step and whether it has run all the way through.</summary>
            public float[] fill;
            /// <summary>Per lane: the water left behind a drain starts here (0..1 from the inlet, 0 = not draining); its liquid.</summary>
            public float[] tail;
            public int[] liquid;
            /// <summary>Lane of each port as drawn: FlowResult.lane, except that a one-way pipe stays one lane until it is dry.</summary>
            public int[] lanes;
            public int[] inPort;
            public bool[] wet, reached;
            public PipeWater WaterOf(int port) => water[shape != null ? shape.PipeOf(port) : 0];
            public SpriteRenderer tank;
        }

        public class Hose
        {
            public HoseData d;
            /// <summary>null: a rigid pipe (HoseData.Rigid), see pipe.</summary>
            public CorrugatedHose rope;
            public GameObject pipe;
            public PipeWater pipeWater;
            public string liquidId;
            /// <summary>Rigid pipe: the collar at its anchor / at its other end is drawn.</summary>
            public bool capA, capB;
            public Transform endT;
            public int plugE = -1, plugP = -1;
            public bool dragging;
            /// <summary>The plug has touched the port it is plugged into. Until then the view treats the hose as open.</summary>
            public bool landed;
            /// <summary>One of the two ends was leaking when the plug-in motion began (picks the connect splash).</summary>
            public bool pouring;
            /// <summary>What was leaking there: colours the splash.</summary>
            public string pourLiquid;
            public float plugAlong, plugSide, plugHalf;
            /// <summary>The water stands between tail and fill (0..1 from the end it came in by).</summary>
            public float fill, tail;
            public int inputElem = -1, nearE = -1, nearP = -1;
            /// <summary>While dragged: where the finger wants the plug, and where the hose lets it go.</summary>
            public Vector3 dragGoal, plugGoal;
            /// <summary>The finger itself, below the plug it holds.</summary>
            public Vector2 finger;
            public bool hasGoal;
            public bool reverse, filling;
            public Color core, border;
            public Vector4 look; public Texture items;
            public int order;
        }

        public readonly List<Elem> elems = new List<Elem>();
        public readonly List<Hose> hoses = new List<Hose>();
        Transform _root;
        readonly HashSet<Transform> _leaking = new HashSet<Transform>();
        readonly HashSet<Transform> _leakNow = new HashSet<Transform>();
        readonly List<GameObject> _highlights = new List<GameObject>();
        float _busyUntil;

        public bool IsAnimating
        {
            get
            {
                if (Time.time < _busyUntil) return true;
                if (_repickWhenSettled) return true;
                foreach (var e in elems) if (e.rotTween != null && e.rotTween.IsActive() && e.rotTween.IsPlaying()) return true;
                foreach (var h in hoses) if (h.rope && (h.rope.IsSnapping || h.rope.IsReturning)) return true;
                return false;
            }
        }

        // ------------------------------------------------------------------ mapping

        public Vector3 B2W(float bx, float by) => Origin + new Vector3(bx * K, by * K, 0f);
        static Vector2 DirVec(int dir) => new Vector2(Dir.Dx(dir), Dir.Dy(dir));

        /// <summary>The device screen in board cells: as large as an n x n board fits. The floor strip is anchored to the bottom
        /// of the screen; the inlet stubs take up whatever is left up to the customer frame.</summary>
        public Rect ScreenInCells(int n, float aspect)
        {
            float bw = n + boundLeft + boundRight, bh = n + boundBottom + boundTop;
            float height = Mathf.Max(bw / (aspect * (1f - 2f * sideMargin)), bh / (1f - topReserved - bottomReserved)), width = height * aspect;
            return new Rect((n - boundLeft + boundRight - width) * 0.5f, -boundBottom - bottomReserved * height, width, height);
        }

        /// <summary>Height of the HUD (gear, level, clock), in widths of the screen: it scales with the width.</summary>
        const float HudHeight = 0.15f;

        /// <summary>The puzzle laid out for this screen (BoardFit): on a tall phone it takes up the room above it.</summary>
        public PuzzleData FitToScreen(PuzzleData p)
        {
            if (!cam) cam = Camera.main;
            var screen = ScreenInCells(Mathf.Max(1, p.gridSize), cam.aspect);
            float notch = Screen.height > 0 ? 1f - Screen.safeArea.yMax / Screen.height : 0f;
            return BoardFit.Fit(p, screen.yMax - notch * screen.height - HudHeight * screen.width, FloorTop(p));
        }

        void Layout(int n)
        {
            if (!cam) cam = Camera.main;
            N = n;
            float h = cam.orthographicSize * 2f, w = h * cam.aspect;
            ScreenWorldWidth = w;
            _laidAspect = cam.aspect; _laidSize = cam.orthographicSize;
            Vector3 c = cam.transform.position;
            var screen = ScreenInCells(n, cam.aspect);
            K = h / screen.height;
            Origin = new Vector3(c.x - w * 0.5f - screen.xMin * K, c.y - h * 0.5f - screen.yMin * K, 0f);
            ElementScale = PrefabBaseScale * K / PrefabWorldPerBoard;
            FrameTopW = c.y + h * 0.5f - h * frameTop;
            FrameBottomW = c.y + h * 0.5f - h * frameBottom;
        }

        float _laidAspect, _laidSize;

        /// <summary>The screen has another shape than the board was laid out for (rotation, foldable, split screen, Game tab).</summary>
        public bool ScreenChanged => Engine != null && cam && !(Mathf.Approximately(cam.aspect, _laidAspect) && Mathf.Approximately(cam.orthographicSize, _laidSize));

        public bool Dragging => hoses.Exists(h => h.dragging);

        /// <summary>World y of the shared customer frame edges.</summary>
        public float FrameTopW { get; private set; }
        public float FrameBottomW { get; private set; }

        // ------------------------------------------------------------------ build

        public void Clear()
        {
            ClearHighlights();
            var fx = VfxAudio.Instance;
            if (fx) foreach (var t in _leaking) fx.StopLeak(t);
            _leaking.Clear(); _leakLiquid.Clear();
            foreach (var e in elems) e.rotTween?.Kill();
            elems.Clear();
            hoses.Clear();
            if (_root) { _root.DOKill(); Destroy(_root.gameObject); }
            _root = null;
            Engine = null; _viewState = null; _viewFlow = null;
        }

        public void Build(PuzzleEngine engine)
        {
            Clear();
            Engine = engine;
            var data = engine.Data;
            Layout(Mathf.Max(1, data.gridSize));
            _root = new GameObject("PuzzleBoard").transform;
            _root.SetParent(transform, false);
            foreach (var g in ElementKinds.Groups) new GameObject(g).transform.SetParent(_root, false);

            BuildDecor(data);
            int topCustomers = 0;
            foreach (var d in data.elements) if (ElementKinds.InFrame(d)) topCustomers++;
            BuildCustomerFrame(topCustomers);
            foreach (var d in data.elements) elems.Add(BuildElement(d, topCustomers));
            PlacePlumber();
            _rigid.Clear();
            foreach (var d in data.hoses) if (d.Rigid && d.plugElement >= 0) _rigid[d.id] = BuildPipe(d);
            CollectObstacles();
            _hoseRestPts.Clear();
            RestFallbacks = 0; Repicks = 0; _repickWhenSettled = false;
            for (int i = 0; i < data.hoses.Count; i++) hoses.Add(_rigid.TryGetValue(i, out var link) ? link : BuildHose(data.hoses[i], i));
            Refresh(false);
        }

        /// <summary>The plumber on the floor, in the game and the level editor. Off: his place saved in the level files stays there.</summary>
        public static bool ShowPlumber = false;

        GameObject _plumber;

        void BuildDecor(PuzzleData data)
        {
            var back = backgroundLibrary ? backgroundLibrary.Find(data.background) : null;
            for (int i = 0; back && i < backgroundTiles.Length; i++)
            {
                var t = backgroundTiles[i];
                if (!t) continue;
                t.gameObject.SetActive(i == 0);
                if (i > 0) continue;
                t.sprite = back;
                t.transform.rotation = Quaternion.identity;   // the scene has it mirrored
                Vector3 c = cam.transform.position;
                float s = CoverScale(back.bounds.size, new Vector2(ScreenWorldWidth, cam.orthographicSize * 2f));
                t.transform.localScale = new Vector3(s / t.transform.parent.lossyScale.x, s / t.transform.parent.lossyScale.y, 1f);
                t.transform.position = new Vector3(c.x, c.y, t.transform.position.z) - back.bounds.center * s;
            }

            var group = _root.Find(ElementKinds.DecorGroup);
            if (floorPrefab && data.ground.mode != DecorData.Hidden)
            {
                var f = Instantiate(floorPrefab, group);
                f.name = "Floor";
                FloorSpan(N, data.elements.Select(e => (e.kind, new Vector2(e.x, e.y))), ShowPlumber && data.plumber.mode == DecorData.Placed, out float left, out float right);
                float half = FitFloor(f, right - left, K, ElementScale);
                f.transform.position = B2W((left + right) * 0.5f, FloorTop(data)) - new Vector3(0f, half, 0f);
            }
            _plumber = null;
            if (ShowPlumber && plumberPrefab && data.plumber.mode != DecorData.Hidden)
            {
                _plumber = Instantiate(plumberPrefab, group);
                _plumber.name = "Plumber";
                _plumber.transform.localScale = Vector3.one * (ElementScale * plumberScale * plumberPrefab.transform.localScale.x);
                SortPlumber(_plumber);
            }
        }

        /// <summary>Scale at which art just covers the screen, its shape kept.</summary>
        public static float CoverScale(Vector2 art, Vector2 screen) => Mathf.Max(screen.x / art.x, screen.y / art.y);

        float FloorTop(PuzzleData data) => data.ground.mode == DecorData.Placed ? data.ground.y : floorTopY;

        /// <summary>Both ends (board x) of the floor strip: the whole width, or a short shelf from the tub to its tap when nothing
        /// else stands down there (ref UI 2026-12-24).</summary>
        public void FloorSpan(int n, IEnumerable<(string kind, Vector2 at)> elements, bool plumberPlaced, out float left, out float right)
        {
            left = -boundLeft - 0.3f; right = n + boundRight + 0.3f;
            float tub = float.NaN;
            foreach (var (kind, at) in elements)
            {
                if (at.y >= 0f || kind == ElementKinds.Joint) continue;   // pipes hang, they do not stand on it
                if (kind != ElementKinds.Tub || !float.IsNaN(tub)) return;
                tub = at.x;
            }
            if (float.IsNaN(tub) || plumberPlaced) return;
            left = tub - 0.82f; right = tub + BoardGeometry.TubOutDx + 0.35f;
        }

        /// <summary>Sizes a fresh floor strip (width in cells, k world units per cell); returns half its height.</summary>
        public float FitFloor(GameObject f, float width, float k, float elementScale)
        {
            float s = elementScale * f.transform.localScale.x;
            f.transform.localScale = Vector3.one * s;
            var sr = f.GetComponent<SpriteRenderer>();
            if (sr && sr.drawMode != SpriteDrawMode.Simple) sr.size = new Vector2(width * k / s, sr.size.y);
            return sr && sr.sprite ? sr.size.y * 0.5f * s : 0.1f * k;
        }

        /// <summary>Behind every pipe, tank and hose (0 and up), in front of the floor strip (-5).</summary>
        public static void SortPlumber(GameObject go)
        {
            var body = new List<SpriteRenderer>(go.GetComponentsInChildren<SpriteRenderer>(true));
            body.Sort((a, b) => a.sortingOrder.CompareTo(b.sortingOrder));
            for (int i = 0; i < body.Count; i++) body[i].sortingOrder = Mathf.Min(-4 + i, -1);
        }

        /// <summary>Right end (board x) of the plumber's room when there is no tub.</summary>
        public const float PlumberRight = 1.2f;

        /// <summary>Where the plumber stands by himself: between left and right, smaller if he does not fit. width: at normal size.</summary>
        public static void AutoPlumber(float width, float left, float right, float pipe, float k, out float x, out float scale)
        {
            float room = right - left - 0.7f * pipe;
            x = (left + right) * 0.5f;
            scale = width > room && room > 0.15f * k ? room / width : 1f;
        }

        public static bool TryBounds(GameObject go, out Bounds b, System.Func<Renderer, bool> skip = null)
        {
            b = default; bool any = false;
            foreach (var r in go.GetComponentsInChildren<SpriteRenderer>(false))
            {
                if (!r.enabled || !r.sprite || (skip != null && skip(r))) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            var still = HiddenStill(go);
            if (still)
            {
                var s = still.sprite.bounds;
                var m = still.transform.localToWorldMatrix;
                var sb = new Bounds(m.MultiplyPoint3x4(s.min), Vector3.zero);
                sb.Encapsulate(m.MultiplyPoint3x4(s.max));
                if (!any) { b = sb; any = true; } else b.Encapsulate(sb);
            }
            return any;
        }

        /// <summary>A customer without a frame that plays a Spine anim: its waiting picture is switched off but still tells how big
        /// the customer is (the anim itself changes size all the time). null for everyone else.</summary>
        static SpriteRenderer HiddenStill(GameObject go)
        {
            var anim = go.GetComponentInParent<CustomerAnim>(true);
            if (!anim) return null;
            var pic = PictureOf(anim.gameObject);
            if (!pic || pic.Find(ElementPart.CustomerFrame)) return null;
            var view = anim.GetComponent<ElementView>();
            var wait = view ? view.states.Find(x => x.state == ElementState.Waiting) : null;
            var r = wait != null && wait.root ? wait.root.GetComponentInChildren<SpriteRenderer>(true) : null;
            return r && !r.enabled && r.sprite ? r : null;
        }

        /// <summary>Ref layout: the plumber stands on the floor right of the tub, behind the tub's tap pipe (which runs
        /// right along the floor, then up), between the tub body and the riser. Shrinks to the room if needed; with no tub
        /// he stands at the default tub spot.</summary>
        void PlacePlumber()
        {
            if (!_plumber) return;
            _plumber.transform.position = Vector3.zero;
            if (!TryBounds(_plumber, out var pb)) return;
            var own = Engine.Data.plumber;
            if (own.mode == DecorData.Placed) { StandPlumber(B2W(own.x, own.y), own.scale, own.flip); return; }
            float left = B2W(-boundLeft, 0f).x, right = B2W(PlumberRight, 0f).x;
            foreach (var e in elems)
            {
                if (e.d.kind != ElementKinds.Tub) continue;
                if (TryBounds(e.go, out var tb, IsPipePart)) left = tb.max.x;
                // riser = the tap whose mouth is furthest right
                float rx = float.MinValue;
                foreach (var m in e.mouth) if (m) rx = Mathf.Max(rx, m.position.x);
                if (rx > float.MinValue) right = rx - 0.5f * PipeWorld;
            }
            AutoPlumber(pb.size.x, left, right, PipeWorld, K, out float x, out float scale);
            StandPlumber(new Vector3(x, B2W(0f, FloorTop(Engine.Data)).y, 0f), scale, false);
        }

        /// <summary>Puts the middle of his feet on a world point.</summary>
        void StandPlumber(Vector3 feet, float scale, bool flip)
        {
            var s = _plumber.transform.localScale * scale;
            _plumber.transform.localScale = new Vector3(flip ? -s.x : s.x, s.y, s.z);
            TryBounds(_plumber, out var pb);
            _plumber.transform.position = new Vector3(feet.x - pb.center.x, feet.y - pb.min.y, 0f);
        }

        // obstacles for hose rest poses (element sprite boxes, current rotation)
        readonly List<KeyValuePair<int, Bounds>> _obstacles = new List<KeyValuePair<int, Bounds>>();

        void CollectObstacles(bool skipHoses = false)
        {
            _obstacles.Clear();
            foreach (var e in elems)
                foreach (var r in e.go.GetComponentsInChildren<SpriteRenderer>(false))
                    if (r.enabled && r.sprite && !(skipHoses && UnderHose(r.transform)) && !IsVfx(r.transform) && !PipeShadow.Is(r)) _obstacles.Add(new KeyValuePair<int, Bounds>(e.d.id, r.bounds));
            foreach (var h in _rigid.Values) if (h.pipe) _obstacles.Add(new KeyValuePair<int, Bounds>(-3, h.pipe.GetComponentInChildren<SpriteRenderer>().bounds));
            if (_plumber)
                foreach (var r in _plumber.GetComponentsInChildren<SpriteRenderer>(false))
                    if (r.enabled && r.sprite) _obstacles.Add(new KeyValuePair<int, Bounds>(-2, r.bounds));
        }

        readonly List<Vector3> _hoseRestPts = new List<Vector3>();
        /// <summary>Hoses of the current puzzle for which no clear rest pose exists (most-room pose used).</summary>
        public int RestFallbacks { get; private set; }

        /// <summary>Approximation of the rope at rest: cubic from the mouth (tangent = port outward) to the plug
        /// (tangent = rest direction).</summary>
        static List<Vector3> RestCurve(Vector3 a, Vector2 outward, Vector3 tip, Vector2 dir, float len)
        {
            var l = new List<Vector3>(11);
            Vector3 p1 = a + (Vector3)(outward * 0.4f * len), p2 = tip - (Vector3)(dir * 0.4f * len);
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f, u = 1f - t;
                l.Add(u * u * u * a + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * tip);
            }
            return l;
        }

        /// <summary>Distance from p to the nearest obstacle sprite (other elements, plumber), resting hose or board edge.</summary>
        float PointClearance(Vector3 p, int ignoreElem)
        {
            float best = Mathf.Min(p.x - B2W(-boundLeft, 0f).x, B2W(N + boundRight, 0f).x - p.x);
            foreach (var kv in _obstacles) if (kv.Key != ignoreElem) best = Mathf.Min(best, BoxDist(kv.Value, p));
            foreach (var q in _hoseRestPts) best = Mathf.Min(best, Vector2.Distance(p, q) - _hoseGap * PipeWorld);
            return best;
        }

        static float BoxDist(Bounds b, Vector2 p)
        {
            float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dy = Mathf.Max(b.min.y - p.y, 0f, p.y - b.max.y);
            if (dx == 0f && dy == 0f) return -Mathf.Min(Mathf.Min(p.x - b.min.x, b.max.x - p.x), Mathf.Min(p.y - b.min.y, b.max.y - p.y));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }


        ElementDefinition Def(string id) => elementLibrary ? elementLibrary.Find(id) : null;
        public LiquidDefinition Liquid(string id) => liquidLibrary ? liquidLibrary.Find(id) : null;

        Elem BuildElement(ElementData d, int topCustomers)
        {
            var e = new Elem { d = d, shape = PipeShapes.Of(d) };
            string pid = PrefabIdOf(d, elementLibrary);
            var def = Def(pid);
            var group = _root.Find(ElementKinds.GroupOf(d.kind));
            GameObject go;
            if (def != null && def.prefab2D) go = Instantiate(def.prefab2D, group);
            else
            {
                Debug.LogError("[BoardView] no prefab for " + pid);
                go = new GameObject(pid);
                go.transform.SetParent(group, false);
                new GameObject("RotationRoot").transform.SetParent(go.transform, false);
            }
            go.name = "E" + d.id + "_" + pid;
            e.go = go;
            e.view = go.GetComponent<ElementView>();
            e.rotRoot = e.view && e.view.rotationRoot ? e.view.rotationRoot : go.transform.Find("RotationRoot");
            if (!e.rotRoot) e.rotRoot = go.transform;

            float size = def != null ? SizeOf(def.prefab2D) : 1f, scale = ElementScale;   // ports are matched at the normal size
            e.scale = scale * size;
            go.transform.localScale = Vector3.one * scale;
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            e.rotRoot.localRotation = Quaternion.identity;

            if (e.view)
            {
                e.view.ApplyAll();
                e.rotRoot.localRotation = Quaternion.identity;
                ShowTankLiquid(e.view, d, elementLibrary);
                ShowPipeState(e.view, d, d.valveOpen);
            }

            // ports -> mouths (rot 0 frame)
            int np = d.ports != null ? d.ports.Count : 0;
            e.mouth = new Transform[np];
            e.leakAnchor = new Transform[np];
            e.offset0 = MatchMouths(go, d, K, e.mouth) * size;
            FitArms(go, d, K, e.mouth);
            PipeWater.Thicken(go, PipeSize);
            go.transform.localScale = Vector3.one * e.scale;
            int lanes = Mathf.Max(1, np);
            e.fill = new float[lanes]; e.tail = new float[lanes]; e.liquid = new int[lanes]; e.inPort = new int[lanes]; e.wet = new bool[lanes]; e.reached = new bool[lanes];
            for (int p = 0; p < np; p++)
            {
                if (!e.mouth[p]) e.mouth[p] = BareMouth(e, p);
                var m = e.mouth[p];
                var la = new GameObject("LeakAnchor").transform;
                la.SetParent(m, false);
                var sr = m.GetComponent<SpriteRenderer>();
                float len = sr && sr.sprite ? sr.sprite.bounds.max.x : 0f;
                la.localPosition = new Vector3(len * 0.85f, 0f, 0f);
                la.localRotation = Quaternion.Euler(0f, 0f, -90f);   // up = mouth +X (outward)
                la.localScale = Vector3.one / HoseArtScale;
                e.leakAnchor[p] = la;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (!e.knob && t.name.StartsWith(ElementPart.Knob) && t.gameObject.activeInHierarchy) e.knob = t;
                if (!e.wheel && t.name.StartsWith(ElementPart.Wheel)) e.wheel = t;
                if (e.shape != null && e.shape.valve && (t.name.StartsWith(ElementPart.Wheel) || t.name.StartsWith(ElementPart.Arrow))) e.taps.Add(t);
            }

            e.center = B2W(d.x, d.y);
            e.angle = -90f * Dir.Mod4(d.rot);
            Place(e, e.angle);
            if (ElementKinds.IsCustomer(d.kind)) { ShowFrame(go, d, elementLibrary); FinishCustomer(e, topCustomers, size); }
            else if (d.kind == ElementKinds.TankMid) FrameMidTank(e);

            ShowNeed(go, d, Liquid);
            if (!string.IsNullOrEmpty(d.badgePrefabId) || (d.recipe != null && d.recipe.Count >= 2))
            {
                var bdef = Def(string.IsNullOrEmpty(d.badgePrefabId) ? ElementIds.MixBadge : d.badgePrefabId);
                if (bdef != null && bdef.prefab2D)
                {
                    var b = Instantiate(bdef.prefab2D, e.picture ? e.picture : go.transform);
                    b.name = "MixBadge";
                    b.transform.localScale = Vector3.one * (0.45f * bdef.prefab2D.transform.localScale.x / PrefabBaseScale); // corner tag, must not hide the name
                    b.transform.localPosition = new Vector3(0.7f, 0.52f, 0f);   // inside the customer's panel
                    e.badge = b.GetComponent<ElementView>();
                    foreach (var r in b.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder += 12;
                }
            }
            bool oneCell = e.shape != null && e.shape.trim;
            if (oneCell) PipeWater.ShortenArms(go, armTrim / PipeSize);
            foreach (var m in e.mouth)
            {
                if (!m) continue;
                // a thicker cap is longer too: it grows back over its pipe, the open end stays where it was
                var cap = m.GetComponent<SpriteRenderer>();
                float longer = cap && cap.sprite ? cap.sprite.bounds.max.x * (1f - 1f / PipeSize) * Mathf.Abs(m.lossyScale.x) : 0f;
                m.position -= m.right * (mouthSleeve * K * size + longer + (oneCell ? armTrim * e.scale : 0f));
            }
            bool pipeIn = !(e.picture && np > 0) || LaySpout(go, e.mouth[0], d, e.pictureBounds, elementLibrary);
            if (e.picture && np > 0) FindShower(e);
            if (e.shape != null && e.shape.twoPipes)
            {
                bool Second(SpriteRenderer r) => e.shape.secondBelow ? r.transform.localPosition.y < 0f : r.sortingOrder >= 10;
                e.water = new[] { new PipeWater(go, pipeFills, r => !Second(r)), new PipeWater(go, pipeFills, Second) };
            }
            else e.water = new[] { new PipeWater(go, pipeFills) };
            if (d.kind == ElementKinds.Tub) AddTankLiquid(e);
            for (int p = 0; p < np; p++) if (Engine.Board.IsTarget(d.id, p)) ShowTarget(e.mouth[p], TargetPlug());
            // last: the shadows copy the art as it is now (arms already shortened) and no other pass may see them
            PipeShadow.AddDrop(go, ShadowMat(), pipeShadowColor, pipeShadowOrder, pipeShadowGrow);
            // a spout stuck straight in the collar: no pipe there for the collar to shade
            if (pipeIn) foreach (var m in e.mouth) PipeShadow.AddShade(m, pipeShade, pipeShadeAlpha, pipeShadeReach, -1);
            return e;
        }

        /// <summary>Plug art of the level's hose colour.</summary>
        Sprite TargetPlug()
        {
            var soft = Engine.Data.hoses.Find(h => !h.Rigid);
            return PlugOf(elementLibrary.ColorOf(soft != null ? soft.color : ""));
        }

        public static Sprite PlugOf(HoseColor color)
        {
            var rope = color != null && color.prefab ? color.prefab.GetComponent<CorrugatedHose>() : null;
            return rope && rope.movableConnectorMesh is SpriteRenderer sr ? sr.sprite : null;
        }

        static readonly Dictionary<string, Sprite> s_targets = new Dictionary<string, Sprite>();

        /// <summary>A mouth a hose can be plugged into wears the collar of the hose plugs. Its middle stays where the pipe collar's was:
        /// the plug art gets a pivot of its own for that.</summary>
        public static void ShowTarget(Transform mouth, Sprite plug)
        {
            var sr = mouth ? mouth.GetComponent<SpriteRenderer>() : null;
            if (!sr || !sr.sprite || !plug) return;
            string key = sr.sprite.name + " " + plug.name;
            if (!s_targets.TryGetValue(key, out var target) || !target)
            {
                float ppu = plug.pixelsPerUnit;
                Vector2 size = plug.rect.size, pivot = size * 0.5f - (Vector2)sr.sprite.bounds.center * ppu;
                target = Sprite.Create(plug.texture, plug.rect, new Vector2(pivot.x / size.x, pivot.y / size.y), ppu, 0, SpriteMeshType.FullRect);
                target.name = TargetPrefix + plug.name;
                target.hideFlags = HideFlags.HideAndDontSave;
                s_targets[key] = target;
            }
            sr.sprite = target;
        }

        public const string TargetPrefix = "target_";

        /// <summary>The fixed end of a hose is held by the collar of the pipe it hangs on; only the end the player pulls has the hose's colour.</summary>
        public static void ShowFixedEnd(CorrugatedHose rope, Sprite pipeCollar)
        {
            if (!(rope.startConnectorMesh is SpriteRenderer sr) || !pipeCollar || sr.sprite == pipeCollar) return;
            Vector3 middle = sr.transform.TransformPoint(sr.sprite ? sr.sprite.bounds.center : Vector3.zero);
            sr.sprite = rope.connectedSprite = pipeCollar;
            sr.transform.position += middle - sr.transform.TransformPoint(pipeCollar.bounds.center);
        }

        /// <summary>Port of a prefab without mouth art (mixing bulb): an empty child in its place.</summary>
        Transform BareMouth(Elem e, int p)
        {
            var pd = e.d.ports[p];
            var m = new GameObject("Port" + p).transform;
            m.SetParent(e.rotRoot, false);
            m.localPosition = new Vector3(pd.dx, pd.dy, 0f) * (K / ElementScale);
            m.localRotation = Quaternion.Euler(0f, 0f, 90f * pd.dir);
            return m;
        }

        /// <summary>Picture of a pipe's valve (open: ElementData.valveOpen, or the same flag of the board state).</summary>
        public static void ShowPipeState(ElementView view, ElementData d, bool open)
        {
            string state = PipeShapes.Of(d)?.StateOf(open);
            if (state != null && view) view.SetState(state);
        }

        /// <summary>Liquid standing in the open tub: the body's own shape, filling it wall to wall, with one slow wave and rising bubbles (Liquid2D path mode 4).</summary>
        void AddTankLiquid(Elem e)
        {
            SpriteRenderer body = null;
            foreach (var r in e.go.GetComponentsInChildren<SpriteRenderer>(true)) if (r.sprite && r.sprite.name == "tub_body") body = r;
            var liq = Liquid(e.d.liquid);
            if (!liq) liq = Liquid(ElementIds.Water);
            if (!body || !liq || !liq.material) return;
            foreach (var r in e.go.GetComponentsInChildren<SpriteRenderer>(true)) if (r.sortingOrder > body.sortingOrder) r.sortingOrder++;
            var go = new GameObject("TankLiquid");
            go.transform.SetParent(body.transform, false);
            var inset = new Vector3(0.893f, 0.91f, 1f);   // right up to the inside of the glass walls and floor; the open top is under the lid
            var b = body.sprite.bounds;
            go.transform.localScale = inset;
            go.transform.localPosition = Vector3.Scale(new Vector3(b.center.x, b.max.y, 0f), Vector3.one - inset);
            var sr = e.tank = go.AddComponent<SpriteRenderer>();
            sr.sprite = body.sprite;
            sr.sortingLayerID = body.sortingLayerID; sr.sortingOrder = body.sortingOrder + 1;
            ElementView.Paint(sr, liq);
            var mpb = new MaterialPropertyBlock();
            sr.GetPropertyBlock(mpb);
            mpb.SetFloat("_PathMode", 4f);
            mpb.SetVector("_PathCorner", sr.bounds.center);
            mpb.SetVector("_PathDir", sr.bounds.size);
            mpb.SetVector("_PathParams", new Vector4(0f, 0f, 0.74f, 0f));
            sr.SetPropertyBlock(mpb);
        }

        /// <summary>Prefab drawn for an element: a corner tank with a valve and a mid-floor customer use their own prefab.</summary>
        public static string PrefabIdOf(ElementData d, ElementLibrary lib)
        {
            if (d.kind == ElementKinds.TankCorner && !string.IsNullOrEmpty(d.valvePrefabId)) return d.valvePrefabId;
            if (d.kind == ElementKinds.CustomerMid && lib && lib.Find(d.customerId)?.prefab2D) return d.customerId;
            return d.prefabId;
        }

        /// <summary>
        /// Finds the pipe mouth of every port (prefab at the origin, rotation 0, k = world size of a board unit) and returns
        /// how far the prefab must shift so its mouths sit on the ports.
        /// </summary>
        public static Vector3 MatchMouths(GameObject go, ElementData d, float k, Transform[] mouth)
        {
            var cands = new List<Transform>();
            foreach (var t in go.GetComponentsInChildren<Transform>(false))
                if (t.name.StartsWith(ElementPart.Mouth) || t.name.StartsWith(ElementPart.Flange)) cands.Add(t);
            Vector3 sum = Vector3.zero; int cnt = 0;
            for (int p = 0; p < mouth.Length; p++)
            {
                var pd = d.ports[p];
                Vector2 dv = DirVec(pd.dir);
                Vector3 want = new Vector3(pd.dx * k, pd.dy * k, 0f) - (Vector3)(dv * (pd.slide * k));   // where the art has it; FitArms moves it
                Transform best = null; float bd = float.MaxValue;
                foreach (var t in cands)
                {
                    if (!ElementKinds.IsCustomer(d.kind) && Vector2.Dot(t.right, dv) < 0.7f) continue;   // customer inlets are re-laid by FinishCustomer
                    bool used = false;
                    for (int q = 0; q < p; q++) if (mouth[q] == t) used = true;
                    if (used) continue;
                    float dd = (t.position - want).sqrMagnitude;
                    if (dd < bd) { bd = dd; best = t; }
                }
                mouth[p] = best;
                if (best) { sum += want - best.position; cnt++; }
            }
            if (cnt > 0) sum /= cnt;
            sum.z = 0f;
            return sum;
        }

        /// <summary>Collars moved by hand in the Level Editor (PortData.slide): the collar goes to its port and the straight pipe that ends
        /// under it gets longer or shorter with it. Call right after <see cref="MatchMouths"/>, prefab still at rotation 0.</summary>
        public static void FitArms(GameObject go, ElementData d, float k, Transform[] mouth)
        {
            for (int p = 0; p < mouth.Length; p++)
            {
                float slide = d.ports[p].slide;
                if (slide == 0f || !mouth[p]) continue;
                Vector3 by = (Vector3)DirVec(d.ports[p].dir) * (slide * k);
                var arms = ArmArt(go.transform, mouth[p].position, DirVec(d.ports[p].dir));
                foreach (var sr in arms)
                {
                    float unit = Mathf.Abs(sr.transform.lossyScale.x);
                    sr.size = new Vector2(Mathf.Max(0.05f, sr.size.x + slide * k / Mathf.Max(1e-4f, unit)), sr.size.y);
                    // the liquid art is a child of its pipe art: it moves along with it
                    if (!System.Array.Exists(arms, o => o != sr && sr.transform.IsChildOf(o.transform))) sr.transform.position += by * 0.5f;
                }
                mouth[p].position += by;
            }
        }

        /// <summary>Straight (tiled) pipe art of a prefab that ends under the collar at <paramref name="mouth"/> (world), which opens
        /// along <paramref name="dir"/>. Empty: an elbow, tee or cross ends there and the collar cannot be moved.</summary>
        public static SpriteRenderer[] ArmArt(Transform root, Vector2 mouth, Vector2 dir)
        {
            var list = new List<SpriteRenderer>();
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!sr.sprite || sr.drawMode != SpriteDrawMode.Tiled || !sr.sprite.name.StartsWith("pipe_straight") || PipeShadow.Is(sr)) continue;
                Vector2 along = sr.transform.right;
                if (Mathf.Abs(Vector2.Dot(along, dir)) < 0.9f) continue;
                float half = 0.5f * sr.size.x * Mathf.Abs(sr.transform.lossyScale.x), wide = sr.size.y * Mathf.Abs(sr.transform.lossyScale.y);
                Vector2 end = (Vector2)sr.transform.position + dir * half, off = mouth - end;
                if (Mathf.Abs(Vector2.Dot(off, dir)) < wide && Mathf.Abs(off.x * dir.y - off.y * dir.x) < 0.25f * wide) list.Add(sr);
            }
            return list.ToArray();
        }

        /// <summary>Shows a tank's own liquid. The valve prefabs carry one corner-tank body (valve_lock: gas, valve_open_decoy:
        /// soap), so they borrow the look of tank_corner's state for that liquid.</summary>
        public static void ShowTankLiquid(ElementView view, ElementData d, ElementLibrary lib)
        {
            if (d.kind != ElementKinds.TankCorner && d.kind != ElementKinds.TankMid) return;
            if (view.HasState(d.liquid)) view.SetState(d.liquid);
            if (d.kind != ElementKinds.TankCorner || string.IsNullOrEmpty(d.valvePrefabId) || string.IsNullOrEmpty(d.liquid)) return;
            var tank = lib ? lib.Find(ElementIds.TankCorner) : null;
            if (tank == null || !tank.prefab2D) return;
            var src = tank.prefab2D.transform.Find("RotationRoot/" + d.liquid + "/" + ElementPart.CornerTankBody + d.liquid);
            Transform dst = null, parts = view.transform.Find("RotationRoot/Base");
            if (parts) foreach (Transform t in parts) if (t.name.StartsWith(ElementPart.CornerTankBody)) { dst = t; break; }
            if (!src || !dst) return;
            CopyLook(src, dst);
            foreach (Transform s in src) CopyLook(s, dst.Find(s.name));   // Liquid, Label
        }

        static void CopyLook(Transform src, Transform dst)
        {
            var ss = src.GetComponent<SpriteRenderer>();
            var ds = dst ? dst.GetComponent<SpriteRenderer>() : null;
            if (!ss || !ds || (ds.sprite == ss.sprite && ds.sharedMaterial == ss.sharedMaterial)) return;
            ds.sprite = ss.sprite;
            ds.sharedMaterial = ss.sharedMaterial;
            dst.localPosition = src.localPosition; dst.localScale = src.localScale;
        }

        // ------------------------------------------------------------------ ref layout: shared customer frame, mid frames

        public static bool IsPipePart(Renderer r) => r.name.StartsWith(ElementPart.AnyPipe);

        /// <summary>Share of a customer's short side taken by its own frame, rounded inner corners included.</summary>
        const float CustomerFrameInset = 0.12f;

        /// <summary>The customer the camera looks at when the puzzle is won or lost, a random one if there are several: world rect of
        /// the picture inside its own frame (the white frame of the PERFECT card closes in to exactly this and so covers it).</summary>
        /// <param name="unserved">Only customers still waiting (lost).</param>
        public bool TryPickCustomer(bool unserved, out Bounds b)
        {
            b = default; int n = 0;
            foreach (var e in elems)
            {
                if (!ElementKinds.IsCustomer(e.d.kind) || !e.go) continue;
                if (unserved && e.view && e.view.CurrentState == ElementState.Happy) continue;
                var pic = PictureOf(e.go);
                var frame = pic ? pic.Find(ElementPart.CustomerFrame) : null;
                Bounds c;
                if (frame && frame.TryGetComponent<SpriteRenderer>(out var sr) && sr.sprite) c = sr.bounds;
                else if (!TryBounds(e.go, out c, r => IsPipePart(r) || IsVfx(r.transform))) continue;
                c.Expand(new Vector3(-2f, -2f, 0f) * (CustomerFrameInset * Mathf.Min(c.size.x, c.size.y)));
                if (Random.Range(0, ++n) == 0) b = c;   // each of the n so far is as likely
            }
            return n > 0;
        }

        /// <summary>A customer who wants something else than the usual (CustomerTable) shows the icons of the wanted liquids in the
        /// bottom left corner of the picture. go: the customer prefab at any scale.</summary>
        public static void ShowNeed(GameObject go, ElementData d, System.Func<string, LiquidDefinition> find)
        {
            if (!ElementKinds.IsCustomer(d.kind) || d.recipe == null) return;
            var usual = System.Array.Find(CustomerTable.All, c => c.id == d.customerId);
            if (usual == null || ElementIds.RecipeMask(d.recipe) == ElementIds.RecipeMask(new List<string>(usual.recipe))) return;
            var pic = PictureOf(go);
            if (!pic) return;
            const float size = 0.42f;   // prefab units: the picture is 2 x 1.5, an upright one 1.5 x 2
            bool tall = usual.aspect > 1f;
            var corner = new Vector3(tall ? -0.47f : -0.72f, tall ? -0.72f : -0.47f, 0f);
            for (int i = 0; i < d.recipe.Count; i++)
            {
                var liq = find(d.recipe[i]);
                if (!liq || !liq.icon) continue;
                var o = new GameObject("NeedIcon") { hideFlags = go.hideFlags };
                o.transform.SetParent(pic, false);
                var sr = o.AddComponent<SpriteRenderer>();
                sr.sprite = liq.icon;
                sr.sortingOrder = 12;
                float s = size / Mathf.Max(1e-4f, Mathf.Max(liq.icon.bounds.size.x, liq.icon.bounds.size.y));
                o.transform.localScale = Vector3.one * s;
                o.transform.localPosition = corner + new Vector3(i * (size + 0.04f), 0f, 0f) - liq.icon.bounds.center * s;
            }
        }

        /// <summary>World rect of the shared customer frame (outer edge): board x 0..N, screen y frameTop..frameBottom.</summary>
        public Rect FrameRect()
        {
            float x0 = B2W(-boundLeft * 0.5f, 0f).x, x1 = B2W(N + boundRight * 0.5f, 0f).x;
            return Rect.MinMaxRect(x0, FrameBottomW, x1, FrameTopW);
        }

        /// <summary>Picture (centre, width) of an old fixed customer in board cells, offset from (d.x, d.y): where this view draws it.</summary>
        public Vector3 FixedPicture(ElementData d, int n, float aspect, int count)
        {
            float a = ElementKinds.InFrame(d) ? CustomerTable.AspectOf(d.customerId) : BoardGeometry.CustomerAspect;
            if (!ElementKinds.InFrame(d))
            {
                float top = d.ports[0].dy - 0.08f, mw = Mathf.Min(1.08f, (top + 0.42f) / a);
                return new Vector3(-0.06f, top - mw * a * 0.5f, mw);
            }
            var s = ScreenInCells(n, aspect);
            count = Mathf.Max(1, count);
            float x0 = -boundLeft * 0.5f, y1 = s.yMax - frameTop * s.height, y0 = s.yMax - frameBottom * s.height;
            float w = (n + boundRight * 0.5f - x0 - 2f * FramePad - (count - 1) * FrameGap) / count;
            float cx = x0 + FramePad + Mathf.Clamp(d.slot, 0, count - 1) * (w + FrameGap) + w * 0.5f;
            return new Vector3(cx - d.x, (y0 + y1) * 0.5f - d.y, Mathf.Min(w, (y1 - y0 - 2f * FramePad) / a));
        }

        const float FramePad = 0.07f, FrameGap = 0.05f;

        /// <summary>Panel i of k inside the shared frame (picture area of one customer).</summary>
        Rect PanelRect(int slot, int count)
        {
            var f = FrameRect();
            float pad = FramePad * K, gap = FrameGap * K;
            count = Mathf.Max(1, count);
            float w = (f.width - 2f * pad - (count - 1) * gap) / count;
            float x = f.xMin + pad + Mathf.Clamp(slot, 0, count - 1) * (w + gap);
            return new Rect(x, f.yMin + pad, w, f.height - 2f * pad);
        }

        /// <summary>
        /// Customers in the ref layout: top-floor customers are pictures inside ONE shared frame (panel per customer); the
        /// inlet mouth sits on the engine port (N + 0.3, under the panel centre) with a rigid stub up into the frame.
        /// customer_mid: framed picture in its cell (left middle), inlet on TOP (port N).
        /// </summary>
        void FinishCustomer(Elem e, int topCount, float size)
        {
            var go = e.go;
            var pd = e.d.ports != null && e.d.ports.Count > 0 ? e.d.ports[0] : null;
            if (pd == null) return;
            Vector3 port = B2W(e.d.x + pd.dx, e.d.y + pd.dy);
            Vector2 dir = DirVec(pd.dir);
            Rect box;
            if (ElementKinds.InFrame(e.d)) box = PanelRect(e.d.slot, topCount);
            else if (ElementKinds.IsFree(e.d))
            {
                var c = B2W(e.d.x, e.d.y);
                var half = new Vector2(e.d.width, e.d.width * CustomerTable.AspectOf(e.d.customerId)) * (0.5f * K);
                box = Rect.MinMaxRect(c.x - half.x, c.y - half.y, c.x + half.x, c.y + half.y);
            }
            else
            {
                var c = B2W(e.d.x, e.d.y);
                box = Rect.MinMaxRect(c.x - 0.6f * K, c.y - 0.42f * K, c.x + 0.48f * K, port.y - 0.08f * K);
            }
            go.transform.localScale = Vector3.one * ElementScale;
            go.transform.position = Vector3.zero;
            e.rotRoot.localRotation = Quaternion.identity;
            e.picture = PictureOf(go);
            e.anim = go.GetComponent<CustomerAnim>();
            // customer_mid: picture right under the inlet, top edge just below the port
            if (!FitPicture(go, box, size, e.d.kind == ElementKinds.CustomerMid, out var b)) return;
            e.scale = ElementScale; e.center = go.transform.position; e.offset0 = Vector3.zero; e.angle = 0f;

            if (ElementKinds.InFrame(e.d)) b.min = new Vector3(b.min.x, FrameBottomW, b.min.z);   // the edge of the shared frame
            e.pictureBounds = b;
            LayMouth(e.mouth[0], port, dir);
        }

        /// <summary>Puts the frame picked for this customer (ElementData.frame) in place of the art's own one, stretched to the same size.
        /// Call before FitPicture.</summary>
        public static void ShowFrame(GameObject go, ElementData d, ElementLibrary lib)
        {
            var frame = lib ? lib.Frame(d.frame) : null;
            var pic = frame ? PictureOf(go) : null;
            var t = pic ? pic.Find(ElementPart.CustomerFrame) : null;
            var sr = t ? t.GetComponent<SpriteRenderer>() : null;
            if (!sr || !sr.sprite || sr.sprite == frame) return;
            Vector3 was = sr.sprite.bounds.size, now = frame.bounds.size, s = t.localScale;
            sr.sprite = frame;
            t.localScale = new Vector3(s.x * was.x / now.x, s.y * was.y / now.y, s.z);
        }

        /// <summary>The object that holds everything of a customer's picture; its scale is the picture scale.</summary>
        public static Transform PictureOf(GameObject customer)
        {
            var t = customer.transform.Find("RotationRoot/" + ElementPart.Picture);
            if (!t) Debug.LogError("[BoardView] " + customer.name + ": prefab has no RotationRoot/" + ElementPart.Picture);
            return t;
        }

        /// <summary>Scales the picture alone so it fits the box (world; times size and the scale set on it in the prefab) and moves
        /// the customer so the picture is in the middle, or against the top edge. Call once per instance. b: the picture.</summary>
        public static bool FitPicture(GameObject go, Rect box, float size, bool top, out Bounds b)
        {
            b = default;
            var pic = PictureOf(go);
            if (!pic) return false;
            float own = pic.localScale.x;
            pic.localScale = Vector3.one;
            if (!TryBounds(pic.gameObject, out b) || b.size.x < 1e-4f || b.size.y < 1e-4f) return false;
            pic.localScale = Vector3.one * (own * size * Mathf.Min(box.width / b.size.x, box.height / b.size.y));
            TryBounds(pic.gameObject, out b);
            go.transform.position += new Vector3(box.center.x - b.center.x, top ? box.yMax - b.max.y : box.center.y - b.center.y, 0f);
            TryBounds(pic.gameObject, out b);
            return true;
        }

        static Quaternion Facing(Vector2 dir) => Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);

        /// <summary>Mouth of a customer's inlet on its port.</summary>
        public static void LayMouth(Transform mouth, Vector2 port, Vector2 dir)
        {
            if (mouth) mouth.SetPositionAndRotation(new Vector3(port.x, port.y, mouth.position.z), Facing(dir));
        }

        /// <summary>Straight pipe of a customer's inlet from start to its mouth. Its thickness keeps the prefab's size whatever the
        /// picture scale is.</summary>
        static void LayPipe(GameObject go, Vector2 port, Vector2 dir, Vector2 start, int order)
        {
            var look = Facing(dir);
            SpriteRenderer arm = null;
            foreach (var r in go.GetComponentsInChildren<SpriteRenderer>(true))
                if (ElementPart.Is(r.name, ElementPart.Straight)) { if (!arm) arm = r; else r.gameObject.SetActive(false); }
            if (!arm) return;
            float len = Vector2.Dot(port - start, dir);
            arm.gameObject.SetActive(len >= 1e-3f);
            if (len < 1e-3f) return;
            float px = arm.sprite ? arm.sprite.pivot.x / arm.sprite.rect.width : 0.5f;
            Vector2 at = start + dir * (len * px);
            arm.transform.SetPositionAndRotation(new Vector3(at.x, at.y, arm.transform.position.z), look);
            if (arm.drawMode != SpriteDrawMode.Simple) arm.size = new Vector2(len / Mathf.Max(1e-4f, arm.transform.lossyScale.x), arm.size.y);
            arm.sortingOrder = order;   // its water is drawn one above it
        }

        static readonly List<Vector2> s_outline = new List<Vector2>();

        /// <summary>A customer without a frame does not fill its picture: where the line through its mouth meets the drawing itself
        /// (outline of the sprites), measured from the mouth along dir. false: it has a frame, or the line passes it by.</summary>
        static bool TryTouch(GameObject go, Vector2 port, Vector2 dir, float half, out float edge)
        {
            edge = float.MinValue;
            var pic = PictureOf(go);
            if (!pic || pic.Find(ElementPart.CustomerFrame)) return false;
            var side = new Vector2(-dir.y, dir.x);
            foreach (var r in pic.GetComponentsInChildren<SpriteRenderer>(false))
            {
                if (!r.sprite) continue;
                for (int s = r.sprite.GetPhysicsShapeCount() - 1; s >= 0; s--)
                {
                    int n = r.sprite.GetPhysicsShape(s, s_outline);
                    Vector2 lo = s_outline[0], hi = lo;
                    foreach (var p in s_outline) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                    if (Mathf.Max(hi.x - lo.x, hi.y - lo.y) < 0.3f * Mathf.Max(r.sprite.bounds.size.x, r.sprite.bounds.size.y)) continue;   // "zzz", hearts, sparks around the drawing
                    for (int i = 0; i < n; i++) s_outline[i] = (Vector2)r.transform.TransformPoint(s_outline[i]) - port;
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 p = s_outline[i], q = s_outline[(i + 1) % n];
                        for (int k = -1; k <= 1; k++)
                        {
                            float a = Vector2.Dot(p, side) - k * half, c = Vector2.Dot(q, side) - k * half;
                            if (a > 0f == c > 0f) continue;
                            edge = Mathf.Max(edge, Vector2.Dot(Vector2.Lerp(p, q, a / (a - c)), dir));
                        }
                    }
                }
            }
            return edge > float.MinValue;
        }

        /// <summary>Size of the spout art against the pipe art: its base is 4/5 of a pipe wide (ref).</summary>
        const float SpoutScale = 1.12f;
        /// <summary>How deep a spout sits in its collar (prefab units), and how far its tip reaches over the picture's edge (of its own length).</summary>
        const float SpoutTuck = 0.04f, SpoutOver = 0.25f;
        /// <summary>Shortest pipe between the mouth and a spout with a collar of its own (prefab units).</summary>
        const float MinSpoutPipe = 0.8f;

        /// <summary>
        /// Where a customer gets the liquid (ref 2026-12-24): a spout that points at the picture and touches it, held by a collar.
        /// Near the picture that is the collar of the mouth itself; further away a pipe runs from the mouth to a collar of the spout's own.
        /// With ElementData.HasShower the pipe comes down over the top edge and the spout hangs inside the picture.
        /// With ElementData.HasOwnTap the picture has a tap of its own: a pipe up to the frame, no spout.
        /// Call when the mouth is where it stays and the pipework has its size (Thicken). b: the picture.
        /// False: the spout sits in the collar of the mouth, no pipe runs into that one.
        /// </summary>
        public static bool LaySpout(GameObject go, Transform mouth, ElementData d, Bounds b, ElementLibrary lib)
        {
            var art = lib ? lib.SpoutOf(d) : null;
            var cap = mouth ? mouth.GetComponent<SpriteRenderer>() : null;
            if (!art || !cap || !cap.sprite) return true;
            Vector2 dir = mouth.right, port = mouth.position;
            float unit = Mathf.Abs(mouth.lossyScale.x), s = unit * SpoutScale, len = art.bounds.max.y * s;
            if (d.HasOwnTap)
            {
                // the pipe drawn in the picture goes on from the frame: a collar there, and a plain pipe to the mouth
                float wall = Vector2.Dot((Vector2)b.center - port, dir) + (dir.x * dir.x > 0.5f ? b.extents.x : b.extents.y);
                LayPipe(go, port, dir, port + dir * wall, -1);
                var held = Part(ElementPart.SpoutCollar, cap.sprite, cap.sharedMaterial, wall + cap.sprite.bounds.max.x * unit * 0.5f, 18);
                held.rotation = Facing(-dir);
                held.localScale = Vector3.one * (unit / go.transform.lossyScale.x);
                return true;
            }
            // along dir, 0 = the mouth, minus = towards the picture
            if (!TryTouch(go, port, dir, 0.1f * unit, out float edge)) edge = Vector2.Dot((Vector2)b.center - port, dir) + (dir.x * dir.x > 0.5f ? b.extents.x : b.extents.y);
            float tip = d.HasShower ? edge - 0.2f * b.size.y - 0.5f * len : edge - SpoutOver * len;
            float inMouth = (cap.sprite.bounds.min.x + SpoutTuck) * unit, foot = tip + len;
            float own = foot + (cap.sprite.bounds.max.x - SpoutTuck) * unit;   // pipe end inside a collar of its own
            bool collar = own < inMouth - (d.HasShower ? 0.1f : MinSpoutPipe) * unit;
            if (!collar) foot = inMouth + 0.06f * unit;   // no room for a pipe worth seeing between them: straight in the collar of the mouth, deep enough for the shorter one of a target (ShowTarget)
            LayPipe(go, port, dir, port + dir * (collar ? own : 0f), d.HasShower ? 14 : -1);
            cap.sortingOrder = 18;   // over the spout and its shadow
            var spout = Part(ElementPart.Spout, art, null, foot, 17);   // always over the customer, with or without a frame
            // turned to the right the art would lie on its back: a bent spout must still pour down
            spout.GetComponent<SpriteRenderer>().flipX = dir.x > 0.5f;
            spout.rotation = Facing(dir) * Quaternion.Euler(0f, 0f, 90f);
            spout.localScale = Vector3.one * (s / go.transform.lossyScale.x);
            if (!collar) return false;
            var c = Part(ElementPart.SpoutCollar, cap.sprite, cap.sharedMaterial, own, 18);
            c.rotation = Facing(-dir);
            c.localScale = Vector3.one * (unit / go.transform.lossyScale.x);
            return true;

            Transform Part(string name, Sprite sprite, Material mat, float along, int order)
            {
                var o = new GameObject(name) { hideFlags = go.hideFlags };
                o.transform.SetParent(go.transform, false);
                Vector2 at = port + dir * along;
                o.transform.position = new Vector3(at.x, at.y, mouth.position.z);
                var r = o.AddComponent<SpriteRenderer>();
                r.sprite = sprite; r.sortingLayerID = cap.sortingLayerID; r.sortingOrder = order;
                if (mat) r.sharedMaterial = mat;
                return o.transform;
            }
        }

        /// <summary>Width of the stream out of a spout, in collar widths. A customer without a frame gets a small one: a big one would
        /// cover its face.</summary>
        const float ShowerWidth = 0.8f, ShowerWidthBare = 0.45f;
        /// <summary>Over the picture, its frame and the spout it comes out of.</summary>
        const int ShowerOrder = 19;

        void FindShower(Elem e)
        {
            var spout = e.go.transform.Find(ElementPart.Spout);
            var sr = spout ? spout.GetComponent<SpriteRenderer>() : null;
            var cap = e.mouth[0] ? e.mouth[0].GetComponent<SpriteRenderer>() : null;
            if (!sr || !cap || !cap.sprite) return;
            var b = sr.sprite.bounds;
            // the bent spout opens to the side, all others at the top
            bool bent = sr.sprite.name == "spout_4";
            float side = sr.flipX ? -1f : 1f;
            bool bare = e.picture && !e.picture.Find(ElementPart.CustomerFrame);
            var tip = new GameObject("ShowerTip").transform;
            tip.SetParent(spout, false);
            tip.localPosition = bent ? new Vector3(side * 0.75f * b.max.x, 0.78f * b.max.y, 0f) : new Vector3(b.center.x * side, 0.86f * b.max.y, 0f);
            tip.localRotation = Quaternion.Euler(0f, 0f, bent ? -65f * side : 0f);
            e.showerTip = tip;
            e.showerWidth = cap.sprite.bounds.size.y * Mathf.Abs(e.mouth[0].lossyScale.y) * (bare ? ShowerWidthBare : ShowerWidth);
        }

        /// <summary>World box the stream of a customer's spout stays in: the inside of its frame, without a frame the picture itself.
        /// It reaches up to the spout, wherever that is.</summary>
        Rect ShowerBox(Elem e)
        {
            var frame = e.picture ? e.picture.Find(ElementPart.CustomerFrame) : null;
            Bounds b;
            if (frame && frame.TryGetComponent<SpriteRenderer>(out var sr) && sr.sprite)
            {
                b = sr.bounds;
                b.Expand(new Vector3(-2f, -2f, 0f) * (CustomerFrameInset * Mathf.Min(b.size.x, b.size.y)));
            }
            else if (!e.picture || !TryBounds(e.picture.gameObject, out b, r => IsVfx(r.transform))) return default;
            var box = Rect.MinMaxRect(b.min.x, b.min.y, b.max.x, b.max.y);
            if (e.showerTip) { Vector2 tip = e.showerTip.position; box.yMax = Mathf.Max(box.yMax, tip.y + e.showerWidth); box.xMin = Mathf.Min(box.xMin, tip.x - e.showerWidth); box.xMax = Mathf.Max(box.xMax, tip.x + e.showerWidth); }
            return box;
        }

        /// <summary>tank_mid in the ref layout: the bottle sits in a dark-blue framed box (its pipe runs out of the box).</summary>
        void FrameMidTank(Elem e)
        {
            if (!TryBounds(e.go, out var b, IsPipePart)) return;
            var c = B2W(e.d.x, e.d.y);
            float pad = 0.07f * K;
            var box = Rect.MinMaxRect(Mathf.Max(b.min.x - pad, c.x - 0.47f * K), Mathf.Max(b.min.y - pad, c.y - 0.2f * K),
                                      Mathf.Min(b.max.x + pad, c.x + 0.45f * K), Mathf.Min(b.max.y + pad, c.y + 0.4f * K));
            int minOrder = int.MaxValue;
            foreach (var r in e.go.GetComponentsInChildren<SpriteRenderer>(true)) if (!PipeShadow.Is(r)) minOrder = Mathf.Min(minOrder, r.sortingOrder);
            if (minOrder == int.MaxValue) minOrder = 0;
            var holder = new GameObject("MidFrame").transform;
            holder.SetParent(e.go.transform, false);
            holder.localScale = Vector3.one / Mathf.Max(1e-4f, e.go.transform.lossyScale.x);
            RoundRect(holder, "Border", box, 0.05f * K, new Color(0.82f, 0.86f, 1f), minOrder - 2);
            var inner = Rect.MinMaxRect(box.xMin + 0.025f * K, box.yMin + 0.025f * K, box.xMax - 0.025f * K, box.yMax - 0.025f * K);
            RoundRect(holder, "Fill", inner, 0.04f * K, new Color(0.18f, 0.25f, 0.55f), minOrder - 1);
        }

        /// <summary>The ref's shared picture frame behind the top-floor customers (cream border, light inside, dividers).</summary>
        void BuildCustomerFrame(int count)
        {
            if (count <= 0) return;
            var holder = new GameObject("CustomerFrame").transform;
            holder.SetParent(_root.Find(ElementKinds.CustomerGroup), false);
            var f = FrameRect();
            RoundRect(holder, "Shadow", new Rect(f.x + 0.02f * K, f.y - 0.04f * K, f.width, f.height), 0.12f * K, new Color(0.25f, 0.2f, 0.35f, 0.35f), -12);
            RoundRect(holder, "Border", f, 0.12f * K, new Color(0.96f, 0.72f, 0.45f), -11);
            var inner = Rect.MinMaxRect(f.xMin + 0.045f * K, f.yMin + 0.045f * K, f.xMax - 0.045f * K, f.yMax - 0.045f * K);
            RoundRect(holder, "Inside", inner, 0.08f * K, new Color(1f, 0.96f, 0.88f), -10);
        }

        static Sprite s_round;

        /// <summary>White rounded square, 9-sliced (procedural: no art for frames yet).</summary>
        static Sprite RoundSprite()
        {
            if (s_round) return s_round;
            const int n = 64, rad = 24;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, rad, n - rad), cy = Mathf.Clamp(y + 0.5f, rad, n - rad);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(rad - d + 0.5f) * 255f);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            s_round = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n, 0, SpriteMeshType.FullRect, new Vector4(rad, rad, rad, rad));
            s_round.name = "RoundRect";
            return s_round;
        }

        /// <summary>Sliced rounded rect covering world rect r (corner radius ≈ radius world), under parent (world scale 1).</summary>
        static SpriteRenderer RoundRect(Transform parent, string name, Rect r, float radius, Color col, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = RoundSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            // sprite: 64 px = 1 unit, corner 24 px = 0.375 u -> scale so the corner is `radius`
            float k = Mathf.Max(1e-4f, radius / 0.375f);
            go.transform.position = new Vector3(r.center.x, r.center.y, 0f);
            go.transform.localScale = Vector3.one * k;
            sr.size = new Vector2(Mathf.Max(0.76f, r.width / k), Mathf.Max(0.76f, r.height / k));
            sr.color = col;
            sr.sortingLayerName = "Default"; sr.sortingOrder = order;
            return sr;
        }

        void Place(Elem e, float angle)
        {
            e.angle = angle;
            if (e.shape != null && e.shape.slide)
            {
                // a quarter turn = one step of PipeShapes.SlideOf: middle, right, middle, left; the rail stays
                var by = new Vector3(PipeShapes.SlideStep * K * Mathf.Sin(-angle * Mathf.Deg2Rad), 0f, 0f);
                e.go.transform.position = e.center + e.offset0 + by;
                foreach (Transform g in e.rotRoot) foreach (Transform t in g)
                    if (t.name.StartsWith(ElementPart.SliderRail)) t.localPosition = new Vector3(-by.x / e.scale, t.localPosition.y, t.localPosition.z);
                return;
            }
            var q = Quaternion.Euler(0f, 0f, angle);
            e.go.transform.position = e.center + q * e.offset0;
            e.rotRoot.localRotation = q;
        }

        readonly Dictionary<int, Hose> _rigid = new Dictionary<int, Hose>();

        /// <summary>Shortest rigid pipe (cells) with a collar at both ends.</summary>
        const float MinCollarGap = 0.6f;

        /// <summary>Rigid pipe (HoseData.Rigid): the straight pipe art from mouth to mouth, collars see Hose.capA.</summary>
        Hose BuildPipe(HoseData d)
        {
            Elem a = elems[d.anchorElement], b = elems[d.plugElement];
            var hv = new Hose { d = d, plugE = d.plugElement, plugP = d.plugPort, landed = true };
            Engine.GetPortPosition(d.anchorElement, d.anchorPort, out float ax, out float ay);
            Engine.GetPortPosition(d.plugElement, d.plugPort, out float bx, out float by);
            // one collar per pipe, none where two mouths touch. A customer's spout always sits in a collar (ref 2026-12-24);
            // the far end of its pipe has one too when the pipe is long enough to keep them apart
            float len = BoardGeometry.Dist(ax, ay, bx, by);
            bool spoutA = ElementKinds.IsCustomer(a.d.kind), spoutB = ElementKinds.IsCustomer(b.d.kind);
            hv.capA = spoutA || (spoutB ? len > MinCollarGap : len >= 0.15f);
            hv.capB = spoutB || (spoutA && len > MinCollarGap);
            var def = Def("joint_i_fixed");
            SpriteRenderer src = null;
            if (def != null && def.prefab2D)
                foreach (var r in def.prefab2D.GetComponentsInChildren<SpriteRenderer>(true)) if (!src && ElementPart.Is(r.name, ElementPart.Straight)) src = r;
            if (!src) { Debug.LogError("[BoardView] no straight pipe art"); return hv; }
            Vector2 p0 = a.mouth[d.anchorPort].position, p1 = b.mouth[d.plugPort].position, dir = (p1 - p0).normalized;
            hv.pipe = new GameObject("Pipe" + d.id);
            hv.pipe.transform.SetParent(_root.Find(ElementKinds.PipeGroup), false);
            var go = new GameObject(ElementPart.Straight);
            go.transform.SetParent(hv.pipe.transform, false);
            float thick = ElementScale * PipeSize;
            go.transform.localScale = Vector3.one * thick;
            go.transform.SetPositionAndRotation((p0 + p1) * 0.5f, Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg));
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = src.sprite; sr.sharedMaterial = src.sharedMaterial;
            sr.sortingLayerID = src.sortingLayerID; sr.sortingOrder = src.sortingOrder;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = new Vector2((p1 - p0).magnitude / thick, src.sprite.bounds.size.y);
            hv.pipeWater = new PipeWater(hv.pipe, pipeFills);
            PipeShadow.AddDrop(hv.pipe, ShadowMat(), pipeShadowColor, pipeShadowOrder, pipeShadowGrow);
            return hv;
        }

        void ShowPipeWater(Hose hv)
        {
            if (hv.fill <= 0f) { hv.pipeWater.Hide(); return; }
            var from = hv.reverse ? elems[hv.plugE].mouth[hv.plugP] : elems[hv.d.anchorElement].mouth[hv.d.anchorPort];
            hv.pipeWater.Show(Liquid(hv.liquidId), from.position, hv.fill, null, hv.tail);
        }

        /// <summary>Closest the plug may be dragged to the hose's own fixed end (pipe widths): any closer and the hose folds.</summary>
        const float MinHose = 1.35f;

        Hose BuildHose(HoseData d, int index)
        {
            var hv = new Hose { d = d, order = 30 + index * 4 };
            var anchor = elems[d.anchorElement];
            bool preplugged = d.preplugged || d.prefabId == ElementIds.HosePreplugged;
            var prefab = elementLibrary.ColorOf(d.color)?.prefab;
            if (!prefab) { Debug.LogError("[BoardView] hose prefab missing"); return hv; }

            var holder = new GameObject("HoseHolder");
            holder.SetActive(false);
            holder.transform.SetParent(_root, false);
            var go = Instantiate(prefab, holder.transform);
            go.name = "Hose" + index;
            var rope = go.GetComponent<CorrugatedHose>();
            hv.rope = rope;

            float size = HoseSizeOf(elementLibrary, preplugged, prefab), s = HoseUnit * size;
            rope.feelScale = s;
            Transform par = anchor.rotRoot;
            go.transform.localScale = Vector3.one * s;   // holder + board root are unscaled

            // orientation: prefab start direction is -X; make it the anchor port's outward direction (world, current rot)
            Vector2 outward = PortOutward(anchor, d.anchorPort);
            float ang = Mathf.Atan2(outward.y, outward.x) * Mathf.Rad2Deg + 180f;
            go.transform.rotation = Quaternion.Euler(0f, 0f, ang);
            go.transform.position = Vector3.zero;
            ShowFixedEnd(rope, PipeCollar(anchor, d.anchorPort));
            // start cap centre over the anchor mouth
            Vector3 capC = rope.startConnectorMesh ? SpriteCenter(rope.startConnectorMesh) : rope.firstPoint.position;
            Vector3 capOff = capC - go.transform.position; capOff.z = 0f;
            Vector3 anchorC = MouthCenter(anchor, d.anchorPort);
            go.transform.position = anchorC - capOff;

            FindRest(d, rope, index, out Vector3 rest, out Vector2 rdir, out var bestPts);
            if (bestPts != null) for (int i = 1; i < bestPts.Count; i += 2) _hoseRestPts.Add(bestPts[i]);
            rest.z = rope.lastPoint.position.z;
            rope.lastPoint.position = rest;
            rope.lastPoint.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(rdir.y, rdir.x) * Mathf.Rad2Deg);

            rope.minOffsetFromStart = MinHose * PipeWorld * size / PipeSize;   // both are PipeSize thicker
            rope.minLength = d.minLength * K;
            rope.sortingLayerName2D = "Default"; rope.sortingOrder2D = hv.order;
            rope.shadowSortingLayerName2D = "Default"; rope.shadowSortingOrder2D = pipeShadowOrder;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r is SpriteRenderer) { r.sortingLayerName = "Default"; r.sortingOrder = hv.order + 2; }
                else if (r is ParticleSystemRenderer) { r.sortingLayerName = "Default"; r.sortingOrder = hv.order + 1; }

            // parent under the anchor's RotationRoot (turns with the joint), then wake it up
            go.transform.SetParent(par, true);
            Destroy(holder);
            rope.SetSorting2D("Default", hv.order, pipeShadowOrder);
            ShadePlug(rope.startConnectorMesh, -outward);
            ShadePlug(rope.movableConnectorMesh, Vector2.zero);
            rope.shadeReach = pipeShadeReach * PipeSize * ElementScale / s; rope.shadeAlpha = ShadeDark * pipeShadeAlpha;

            hv.endT = new GameObject("HoseTarget" + index).transform;
            hv.endT.SetParent(_root.Find(ElementKinds.PipeGroup), false);
            CalibratePlug(hv);
            return hv;
        }

        /// <summary>Collar art of a mouth; one without (mixing bulb) borrows that of a straight pipe.</summary>
        Sprite PipeCollar(Elem e, int p)
        {
            var sr = e.mouth[p] ? e.mouth[p].GetComponent<SpriteRenderer>() : null;
            return sr && sr.sprite ? sr.sprite : CollarOf(elementLibrary);
        }

        public static Sprite CollarOf(ElementLibrary lib)
        {
            var def = lib ? lib.Find("joint_i_fixed") : null;
            if (def != null && def.prefab2D)
                foreach (var r in def.prefab2D.GetComponentsInChildren<SpriteRenderer>(true)) if (r.name.StartsWith(ElementPart.Mouth)) return r.sprite;
            return null;
        }

        /// <summary>Shadows of a hose collar: the drop shadow under it, and the contact shadow the fixed one throws on the pipe
        /// it clamps (<paramref name="toPipe"/>: where that is, zero = no pipe). The one on the hose itself is drawn by the hose.</summary>
        void ShadePlug(Renderer plug, Vector2 toPipe)
        {
            if (!(plug is SpriteRenderer sr) || !sr.sprite) return;
            float k = PipeSize * ElementScale / Mathf.Max(1e-4f, Mathf.Abs(sr.transform.lossyScale.x));   // prefab units of the pipes -> of the plug
            PipeShadow.AddDrop(sr, ShadowMat(), pipeShadowColor, pipeShadowOrder, pipeShadowGrow * k);
            if (toPipe != Vector2.zero)
                PipeShadow.AddShade(sr.transform, pipeShade, pipeShadeAlpha, pipeShadeReach, Vector2.Dot(sr.transform.right, toPipe) > 0f ? 1 : -1, k);
        }

        /// <summary>Darkness of pipe_shade.png (28 / 255), for the same shadow drawn by the hose shader.</summary>
        const float ShadeDark = 0.11f;

        /// <summary>
        /// Rest pose: longest / straightest stub (outward ± up to 80°) whose settled rope keeps clear of the other
        /// elements (_obstacles, current rotations) and of the hose points in _hoseRestPts (body ≥ 0.75 pipe, plug end ≥
        /// 0.85 pipe) and does not fold (SmoothBend); when no straight-ahead stub does, the plug may also turn on along the bend.
        /// If none is clear, the one with the most room. Returns whether the pose is clear.
        /// </summary>
        bool SearchRest(HoseData d, CorrugatedHose rope, int index, out Vector3 rest, out Vector2 rdir, out List<Vector3> bestPts)
        {
            var anchor = elems[d.anchorElement];
            Vector2 outward = PortOutward(anchor, d.anchorPort);
            Vector3 anchorC = MouthCenter(anchor, d.anchorPort);
            float baseLen = StubLength(d), restLen = baseLen;
            // a length set by hand stays; otherwise a shorter stub is fine where there is little room
            var lens = d.minLength > 0f ? new[] { baseLen } : new[] { baseLen, baseLen * 0.8f, baseLen * 0.62f, baseLen * 0.48f };
            // as in the original: straight out of the port; one lying on its side hangs down a little, in one round arc
            bool lying = Mathf.Abs(outward.x) > 0.5f;
            float sign = lying ? -Mathf.Sign(outward.x) : index % 2 == 0 ? 1f : -1f, own = lying ? 5f : 0f;
            rdir = outward;
            float bestScore = float.MinValue; bool bestOk = false;
            bestPts = null;
            Vector2 tipDir = rdir;
            foreach (float turn in new[] { 2f, 1.5f, 1f })   // plug direction / direction of the end: 2 = one round arc
            {
            if (bestScore >= 2000f) break;                   // clear and smooth already
            foreach (float len in lens)
                foreach (float a in new[] { own, 10f, -10f, 25f, -25f, 40f, -40f, 60f, -60f, 80f, -80f })
                {
                    if (turn < 2f ? Mathf.Abs(a) < 25f : Mathf.Abs(a) > 60f) continue;
                    Vector2 to = Quaternion.Euler(0f, 0f, sign * a) * outward, dir = Quaternion.Euler(0f, 0f, sign * a * turn) * outward;
                    Vector3 tip = anchorC + (Vector3)(to * len);
                    // the rope's own settled spline for this pose (handle/cubic rules), not an approximation
                    var pts = new List<Vector3>(32);
                    rope.PredictSpline(tip, dir, pts);
                    if (pts.Count < 3) pts = RestCurve(anchorC, outward, tip, dir, len);
                    RestRoom(pts, d.anchorElement, out float body, out float end);
                    bool ok = RestOk(body, end);
                    float pw = PipeWorld;
                    float bend = Mathf.Min(MinRadius(pts) / pw - SmoothBend, 0f);   // < 0: the hose folds
                    float curl = Mathf.Max(0f, TotalTurn(pts) - MaxRestTurn);        // > 0: it winds up
                    float score = (ok ? (bend < 0f ? 1000f : 2000f) + len / K * 10f - Mathf.Abs(a - own) * 0.04f : Mathf.Min(body / pw - 0.75f, end / pw - 0.85f))
                                  + bend * (ok ? 100f : 1f);
                    // a hose lying a little close to its neighbour looks fine, a wound up one never does
                    if (curl > 0f) { ok = false; score = -100f - curl; }
                    if (ok && !bestOk) bestScore = float.MinValue;
                    if ((ok || !bestOk) && score > bestScore) { bestScore = score; bestOk = ok; rdir = dir; tipDir = to; restLen = len; bestPts = pts; }
                }
            }
            rest = anchorC + (Vector3)(tipDir * restLen);
            return bestOk;
        }

        /// <summary>Length of a free hose with room enough.</summary>
        float StubLength(HoseData d) => (d.minLength > 0f ? d.minLength : Mathf.Max(d.RestLength, 0.42f)) * K;

        /// <summary>The hose rests at full length straight out of its port, not bent or shortened to make room for something.</summary>
        bool RestsStraight(Hose hv)
        {
            var anchor = elems[hv.d.anchorElement];
            Vector2 arm = hv.rope.RestWorld - MouthCenter(anchor, hv.d.anchorPort);
            return Vector2.Angle(PortOutward(anchor, hv.d.anchorPort), arm) < 6f && arm.magnitude > 0.98f * StubLength(hv.d);
        }

        /// <summary>Tightest bend (pipe widths) the hose art takes without its inner side folding.</summary>
        const float SmoothBend = 0.65f;

        /// <summary>Most a free hose turns from end to end while it rests (degrees).</summary>
        const float MaxRestTurn = 100f;

        static float TotalTurn(List<Vector3> pts)
        {
            float t = 0f;
            for (int i = 1; i < pts.Count - 1; i++) t += Vector2.Angle(pts[i] - pts[i - 1], pts[i + 1] - pts[i]);
            return t;
        }

        static float MinRadius(List<Vector3> pts)
        {
            float r = float.MaxValue;
            for (int i = 1; i < pts.Count - 1; i++)
            {
                Vector2 u = pts[i] - pts[i - 1], v = pts[i + 1] - pts[i];
                float a = Vector2.Angle(u, v) * Mathf.Deg2Rad;
                if (a > 1e-4f) r = Mathf.Min(r, 0.5f * (u.magnitude + v.magnitude) / a);
            }
            return r;
        }

        void RestRoom(List<Vector3> pts, int anchorElement, out float body, out float end)
        {
            body = float.MaxValue; end = float.MaxValue;
            int skip = Mathf.Max(2, pts.Count / 8);   // first stretch sits on the anchor's own mouth
            for (int i = skip; i < pts.Count; i++)
            {
                float c = PointClearance(pts[i], anchorElement);
                if (i == pts.Count - 1) end = c; else body = Mathf.Min(body, c);
            }
        }

        bool RestOk(float body, float end) => body >= 0.75f * PipeWorld && end >= 0.85f * PipeWorld;

        /// <summary>
        /// Re-pose the free hoses for the current board (call once rotations have settled, and when the plugged set
        /// changes): plugged hoses' landed splines are occupied; a free hose that rests straight and still
        /// has room stays, any other gets a fresh rest pose (same search as at build) and eases there with the return tween. So a
        /// hose that had to bend out of the way straightens again once the way is free.
        /// </summary>
        public void RepickRests(bool animate)
        {
            if (Engine == null || hoses.Count == 0) return;
            CollectObstacles(true);
            _hoseRestPts.Clear();
            var tmp = new List<Vector3>(32);
            var free = new List<int>();
            for (int h = 0; h < hoses.Count; h++)
            {
                var hv = hoses[h]; if (!hv.rope) continue;
                if (hv.dragging) { tmp.Clear(); tmp.AddRange(hv.rope.SplineWorld); }
                else if (hv.plugE >= 0) hv.rope.PredictConnectedSpline(hv.endT, tmp);
                else { free.Add(h); continue; }
                for (int i = 1; i < tmp.Count; i += 2) _hoseRestPts.Add(tmp[i]);
            }
            // keep every straight rest that is still clear, then re-pick the others
            var bad = new List<int>();
            _hoseGap = HoseTouch;
            foreach (int h in free)
            {
                var hv = hoses[h];
                if (!animate || !RestsStraight(hv)) { bad.Add(h); continue; }
                Vector3 r = hv.rope.RestWorld; Vector2 dir = hv.rope.RestRotWorld * Vector3.right;
                hv.rope.PredictSpline(r, dir, tmp);
                RestRoom(tmp, hv.d.anchorElement, out float body, out float end);
                if (RestOk(body, end)) { for (int i = 1; i < tmp.Count; i += 2) _hoseRestPts.Add(tmp[i]); }
                else bad.Add(h);
            }
            _hoseGap = HoseGap;
            if (!animate) RestFallbacks = 0;
            foreach (int h in bad)
            {
                var hv = hoses[h];
                if (!FindRest(hv.d, hv.rope, h, out Vector3 rest, out Vector2 rdir, out var pts) && !animate) RestFallbacks++;
                if (pts != null) for (int i = 1; i < pts.Count; i += 2) _hoseRestPts.Add(pts[i]);
                if (animate && ((Vector2)(rest - hv.rope.RestWorld)).magnitude < 0.05f * PipeWorld
                    && Vector2.Angle(rdir, hv.rope.RestRotWorld * Vector3.right) < 2f) continue;   // nothing better: stays as it is
                hv.rope.SetRestWorld(rest, Quaternion.Euler(0f, 0f, Mathf.Atan2(rdir.y, rdir.x) * Mathf.Rad2Deg), animate);
                if (animate) Repicks++;
            }
        }

        /// <summary>Room kept to another hose (pipe widths, on top of the room to a wall); in a tight corner two hoses may lie side by side.</summary>
        const float HoseGap = 0.55f, HoseTouch = 0.25f;
        float _hoseGap = HoseGap;

        bool FindRest(HoseData d, CorrugatedHose rope, int index, out Vector3 rest, out Vector2 rdir, out List<Vector3> pts)
        {
            if (SearchRest(d, rope, index, out rest, out rdir, out pts)) return true;
            _hoseGap = HoseTouch;
            bool ok = SearchRest(d, rope, index, out rest, out rdir, out pts);
            _hoseGap = HoseGap;
            return ok;
        }

        /// <summary>Free hoses moved to a new rest pose since the puzzle was built.</summary>
        public int Repicks { get; private set; }
        bool _repickWhenSettled;

        bool RotationsSettled()
        {
            foreach (var e in elems) if (e.rotTween != null && e.rotTween.IsActive() && e.rotTween.IsPlaying()) return false;
            return true;
        }

        /// <summary>Where the plug sprite lands relative to the target point (frame: up = target outward).</summary>
        void CalibratePlug(Hose hv)
        {
            var rope = hv.rope;
            if (!rope || !rope.movableConnectorMesh) return;
            hv.plugHalf = HalfLength(rope.movableConnectorMesh);
            hv.endT.position = rope.transform.position + Vector3.right * 5f;
            hv.endT.rotation = Quaternion.identity;   // up = +Y
            rope.SnapToInstant(hv.endT);
            Vector3 dc = SpriteCenter(rope.movableConnectorMesh) - hv.endT.position;
            hv.plugAlong = dc.y; hv.plugSide = dc.x;
            rope.ResetToRestInstant();
        }

        // ------------------------------------------------------------------ clearance check (editor / autoplay)

        public struct Clearance
        {
            /// <summary>Smallest gap between two elements' sprite boxes over every reachable rotation, in pipe widths
            /// (negative = overlap). Target ≥ 0.5.</summary>
            public float elemMin;
            /// <summary>Smallest gap between a resting hose (spline minus its half thickness) and another element, in pipe widths.
            /// Target ≥ 0.</summary>
            public float hoseMin;
            public int elemBad, hoseBad;
            public string worstElem, worstHose;
        }

        bool UnderHose(Transform t)
        {
            foreach (var h in hoses) if (h.rope && t.IsChildOf(h.rope.transform)) return true;
            return false;
        }

        /// <summary>Leak / flow VFX sprites (VFX_* under a mouth) are transient state, not element art.</summary>
        static bool IsVfx(Transform t)
        {
            for (; t; t = t.parent) if (t.name.StartsWith("vfx_", System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        List<Bounds> ElementBoxes(Elem e, bool allRotations)
        {
            var list = new List<Bounds>();
            float keep = e.angle;
            int n = allRotations && e.d.rotatable ? 4 : 1;
            for (int r = 0; r < n; r++)
            {
                if (n > 1) Place(e, -90f * r);
                foreach (var sr in e.go.GetComponentsInChildren<SpriteRenderer>(false))
                    if (sr.enabled && sr.sprite && !UnderHose(sr.transform) && !IsVfx(sr.transform) && !PipeShadow.Is(sr)) list.Add(sr.bounds);
            }
            if (n > 1) Place(e, keep);
            return list;
        }

        static float BoxGap(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x), dy = Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y);
            if (dx < 0f && dy < 0f) return Mathf.Max(dx, dy);          // overlap: penetration (negative)
            return Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
        }

        // ------------------------------------------------------------------ overlap check on rendered geometry

        /// <summary>Oriented sprite rectangle (world).</summary>
        struct Obb { public Vector2 c, u, v; public float hu, hv; public string name; }

        static bool TryObb(SpriteRenderer sr, out Obb o)
        {
            o = default;
            if (!sr || !sr.enabled || !sr.sprite || !sr.gameObject.activeInHierarchy) return false;
            var t = sr.transform;
            Vector3 lc, le;
            if (sr.drawMode == SpriteDrawMode.Simple) { lc = sr.sprite.bounds.center; le = sr.sprite.bounds.extents; }
            else
            {
                // sliced / tiled: size around the pivot
                var pv = sr.sprite.pivot; var rc = sr.sprite.rect;
                Vector2 pn = new Vector2(pv.x / rc.width, pv.y / rc.height);
                lc = new Vector3((0.5f - pn.x) * sr.size.x, (0.5f - pn.y) * sr.size.y, 0f); le = new Vector3(sr.size.x * 0.5f, sr.size.y * 0.5f, 0f);
            }
            Vector2 ax = t.TransformVector(new Vector3(le.x, 0f, 0f)), ay = t.TransformVector(new Vector3(0f, le.y, 0f));
            o.c = t.TransformPoint(lc); o.hu = ax.magnitude; o.hv = ay.magnitude;
            if (o.hu < 1e-5f || o.hv < 1e-5f) return false;
            o.u = ax / o.hu; o.v = ay / o.hv; o.name = sr.sprite.name;
            return true;
        }

        /// <summary>SAT: penetration depth of two OBBs (≤ 0 = apart).</summary>
        static float ObbDepth(in Obb a, in Obb b)
        {
            float depth = float.MaxValue;
            Vector2 d = b.c - a.c;
            foreach (var ax in new[] { a.u, a.v, b.u, b.v })
            {
                float ra = a.hu * Mathf.Abs(Vector2.Dot(a.u, ax)) + a.hv * Mathf.Abs(Vector2.Dot(a.v, ax));
                float rb = b.hu * Mathf.Abs(Vector2.Dot(b.u, ax)) + b.hv * Mathf.Abs(Vector2.Dot(b.v, ax));
                depth = Mathf.Min(depth, ra + rb - Mathf.Abs(Vector2.Dot(d, ax)));
                if (depth <= 0f) return depth;
            }
            return depth;
        }

        static float ObbPointDist(in Obb o, Vector2 p)
        {
            Vector2 d = p - o.c;
            float x = Vector2.Dot(d, o.u), y = Vector2.Dot(d, o.v);
            float dx = Mathf.Max(Mathf.Abs(x) - o.hu, 0f), dy = Mathf.Max(Mathf.Abs(y) - o.hv, 0f);
            if (dx == 0f && dy == 0f) return -Mathf.Min(o.hu - Mathf.Abs(x), o.hv - Mathf.Abs(y));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        public struct OverlapStats
        {
            /// <summary>Part overlaps between two different elements (plumber and the shared frame count as elements).</summary>
            public int elemElem;
            /// <summary>Hose clamp / plug overlapping an element that is not its anchor or the port it is plugged into.</summary>
            public int hosePartElem;
            /// <summary>Hose clamp / plug overlapping another hose's clamp / plug.</summary>
            public int plugPlug;
            /// <summary>Hose body (spline swept by its width) over another element's parts.</summary>
            public int hoseBodyElem;
            /// <summary>Hose body over another hose's clamp / plug.</summary>
            public int hoseBodyPart;
            /// <summary>Hose body crossing / touching another hose body (allowed, reported).</summary>
            public int hoseCross;
            public int Bad => elemElem + hosePartElem + plugPlug + hoseBodyElem + hoseBodyPart;
            public void Add(OverlapStats o)
            {
                elemElem += o.elemElem; hosePartElem += o.hosePartElem; plugPlug += o.plugPlug;
                hoseBodyElem += o.hoseBodyElem; hoseBodyPart += o.hoseBodyPart; hoseCross += o.hoseCross;
            }
            public override string ToString() =>
                "elem-elem " + elemElem + ", hosePart-elem " + hosePartElem + ", plug-plug " + plugPlug + ", hoseBody-elem " + hoseBodyElem +
                ", hoseBody-plug " + hoseBodyPart + ", hose crossings " + hoseCross;
        }

        bool UnderHighlight(Transform t)
        {
            foreach (var g in _highlights) if (g && t.IsChildOf(g.transform)) return true;
            return false;
        }

        /// <summary>
        /// Overlaps on the rendered geometry of the current state: every sprite as an oriented rectangle, every hose as its
        /// settled spline swept by its width. Exempt: a hose's clamp on its anchor element, its plug on the element it is
        /// plugged into, the plumber behind the tub's tap pipe, the customers inside the shared frame. Leak VFX and
        /// drag highlights are ignored.
        /// </summary>
        public OverlapStats MeasureOverlaps(System.Text.StringBuilder log = null, string tag = "")
        {
            var st = new OverlapStats();
            float tol = 0.03f * PipeWorld, hoseHalf = HoseClash.HoseR * PipeSize * K;
            // owners: 0..E-1 elements, E = plumber, E+1 = shared frame
            int E = elems.Count;
            var parts = new List<KeyValuePair<int, Obb>>();
            var tubPipe = new HashSet<int>();   // indices in parts: tub tap pipes (plumber stands behind them)
            for (int i = 0; i < E; i++)
                foreach (var sr in elems[i].go.GetComponentsInChildren<SpriteRenderer>(false))
                    if (!UnderHose(sr.transform) && !IsVfx(sr.transform) && !UnderHighlight(sr.transform) && !PipeShadow.Is(sr) && TryObb(sr, out var o))
                    {
                        if (elems[i].d.kind == ElementKinds.Tub && IsPipePart(sr)) tubPipe.Add(parts.Count);
                        parts.Add(new KeyValuePair<int, Obb>(i, o));
                    }
            if (_plumber)
                foreach (var sr in _plumber.GetComponentsInChildren<SpriteRenderer>(false))
                    if (TryObb(sr, out var o)) parts.Add(new KeyValuePair<int, Obb>(E, o));
            var frame = _root ? _root.Find(ElementKinds.CustomerGroup + "/CustomerFrame") : null;
            if (frame)
                foreach (var sr in frame.GetComponentsInChildren<SpriteRenderer>(false))
                    if (!PipeShadow.Is(sr) && TryObb(sr, out var o)) parts.Add(new KeyValuePair<int, Obb>(E + 1, o));
            string Who(int k) => k == E ? "plumber" : k == E + 1 ? "frame" : "e" + elems[k].d.id + ":" + elems[k].d.prefabId;
            bool Exempt(int a, int b, int ia, int ib)
            {
                if (a == b) return true;
                int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                if (hi == E && (tubPipe.Contains(ia) || tubPipe.Contains(ib))) return true;       // plumber behind the tap pipe
                if (hi == E + 1 && lo < E && ElementKinds.InFrame(elems[lo].d)) return true;  // customer panel in the frame
                return false;
            }
            int Note(string kind, string what) { if (log != null) log.AppendLine("  " + tag + " " + kind + ": " + what); return 1; }

            // 1. element parts vs element parts (one hit per element pair)
            var seen = new HashSet<long>();
            for (int i = 0; i < parts.Count; i++)
                for (int j = i + 1; j < parts.Count; j++)
                {
                    int a = parts[i].Key, b = parts[j].Key;
                    if (Exempt(a, b, i, j)) continue;
                    long key = Mathf.Min(a, b) * 1000L + Mathf.Max(a, b);
                    if (seen.Contains(key)) continue;
                    float dep = ObbDepth(parts[i].Value, parts[j].Value);
                    if (dep > tol) { seen.Add(key); st.elemElem += Note("elem-elem", Who(a) + " " + parts[i].Value.name + " / " + Who(b) + " " + parts[j].Value.name + " " + (dep / PipeWorld).ToString("0.00") + " pipe"); }
                }

            // hoses: parts + settled body
            int H = hoses.Count;
            var hp = new List<Obb>[H]; var body = new List<Vector3>[H];
            for (int h = 0; h < H; h++)
            {
                hp[h] = new List<Obb>(); body[h] = new List<Vector3>();
                var rope = hoses[h].rope; if (!rope) continue;
                foreach (var sr in rope.GetComponentsInChildren<SpriteRenderer>(false)) if (!IsVfx(sr.transform) && !PipeShadow.Is(sr) && TryObb(sr, out var o)) hp[h].Add(o);
                Vector3 behind = rope.lastPoint.position - rope.lastDirection.position;
                rope.PredictSpline(rope.lastPoint.position, behind, body[h]);
            }
            for (int h = 0; h < H; h++)
            {
                var hv = hoses[h]; int anchor = hv.d.anchorElement, target = hv.plugE;
                // 2. clamp / plug vs elements
                var hitE = new HashSet<int>();
                foreach (var o in hp[h])
                    for (int j = 0; j < parts.Count; j++)
                    {
                        int k = parts[j].Key;
                        if (k == anchor || k == target || hitE.Contains(k)) continue;
                        if (ObbDepth(o, parts[j].Value) > tol) { hitE.Add(k); st.hosePartElem += Note("hosePart-elem", "h" + h + " " + o.name + " / " + Who(k) + " " + parts[j].Value.name); }
                    }
                // 4. body vs elements (one hit per element)
                var hitB = new HashSet<int>();
                foreach (var q in body[h])
                    for (int j = 0; j < parts.Count; j++)
                    {
                        int k = parts[j].Key;
                        if (k == anchor || k == target || hitB.Contains(k)) continue;
                        float d = ObbPointDist(parts[j].Value, q) - hoseHalf;
                        if (d < -tol) { hitB.Add(k); st.hoseBodyElem += Note("hoseBody-elem", "h" + h + " (e" + anchor + (target >= 0 ? "→e" + target : " rest") + ") over " + Who(k) + " " + parts[j].Value.name + " by " + (-d / PipeWorld).ToString("0.00") + " pipe"); }
                    }
                for (int g = h + 1; g < H; g++)
                {
                    // 3. clamp / plug vs clamp / plug
                    bool pp = false;
                    foreach (var a in hp[h]) { foreach (var b in hp[g]) if (ObbDepth(a, b) > tol) { pp = true; break; } if (pp) break; }
                    if (pp) st.plugPlug += Note("plug-plug", "h" + h + " / h" + g);
                    // 5. body crossings (allowed, counted)
                    bool cross = false;
                    foreach (var a in body[h]) { foreach (var b in body[g]) if (Vector2.Distance(a, b) < 2f * hoseHalf - tol) { cross = true; break; } if (cross) break; }
                    if (cross) st.hoseCross += Note("hose-cross (allowed)", "h" + h + " / h" + g);
                }
                // 6. body vs other hoses' clamps / plugs
                for (int g = 0; g < H; g++)
                {
                    if (g == h) continue;
                    bool hit = false;
                    foreach (var o in hp[g]) { foreach (var q in body[h]) if (ObbPointDist(o, q) - hoseHalf < -tol) { hit = true; break; } if (hit) break; }
                    // a hose leaving a joint passes its neighbour's clamp on the same joint: same anchor is not counted
                    if (hit && hoses[g].d.anchorElement != anchor && hoses[g].d.anchorElement != target) st.hoseBodyPart += Note("hoseBody-plug", "h" + h + " over h" + g + " clamp/plug");
                }
            }
            return st;
        }

        /// <summary>Measure element / hose clearance of the built puzzle (rotations restored afterwards).</summary>
        public Clearance MeasureClearance(float elemTarget = 0.5f)
        {
            var c = new Clearance { elemMin = float.MaxValue, hoseMin = float.MaxValue };
            float pw = PipeWorld;
            var boxes = new List<KeyValuePair<string, List<Bounds>>>();
            foreach (var e in elems) boxes.Add(new KeyValuePair<string, List<Bounds>>("e" + e.d.id + ":" + e.d.prefabId, ElementBoxes(e, true)));
            if (_plumber)
            {
                var pl = new List<Bounds>();
                foreach (var sr in _plumber.GetComponentsInChildren<SpriteRenderer>(false)) if (sr.enabled && sr.sprite) pl.Add(sr.bounds);
                boxes.Add(new KeyValuePair<string, List<Bounds>>("plumber", pl));
            }
            // the plumber stands behind the tub's tap pipe on purpose: plumber vs tub = body only
            List<Bounds> tubBody = null;
            foreach (var e in elems)
                if (e.d.kind == ElementKinds.Tub)
                {
                    tubBody = new List<Bounds>();
                    foreach (var sr in e.go.GetComponentsInChildren<SpriteRenderer>(false))
                        if (sr.enabled && sr.sprite && !IsPipePart(sr) && !IsVfx(sr.transform) && !UnderHose(sr.transform) && !PipeShadow.Is(sr)) tubBody.Add(sr.bounds);
                }
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    float g = float.MaxValue;
                    var A = boxes[i].Value; var B = boxes[j].Value;
                    if (tubBody != null && boxes[j].Key == "plumber" && boxes[i].Key.Contains(":tub_")) A = tubBody;
                    // top-floor customers are panels of ONE shared frame (ref): no gap between them to check
                    if (i < elems.Count && j < elems.Count && ElementKinds.InFrame(elems[i].d) && ElementKinds.InFrame(elems[j].d)) continue;
                    foreach (var a in A) foreach (var b in B) g = Mathf.Min(g, BoxGap(a, b));
                    g /= pw;
                    if (g < elemTarget) c.elemBad++;
                    if (g < c.elemMin) { c.elemMin = g; c.worstElem = boxes[i].Key + " / " + boxes[j].Key + " " + g.ToString("0.00"); }
                }
            // hoses at rest (not plugged): spline vs the other elements at their current rotation
            CollectObstacles(true);
            float hoseHalf = 0.55f * pw;
            for (int h = 0; h < hoses.Count; h++)
            {
                var hv = hoses[h];
                if (!hv.rope || hv.plugE >= 0) continue;
                float g = float.MaxValue; string who = "";
                var sp = hv.rope.SplineWorld;
                for (int i = Mathf.Max(2, sp.Count / 8); i < sp.Count; i++)   // first stretch sits on the anchor's own mouth
                {
                    var p = sp[i];
                    foreach (var kv in _obstacles)
                    {
                        if (kv.Key == hv.d.anchorElement) continue;
                        float dd = BoxDist(kv.Value, p);
                        if (dd < g) { g = dd; who = kv.Key == -2 ? "plumber" : "e" + kv.Key; }
                    }
                    // other resting hoses (body to body)
                    for (int o = h + 1; o < hoses.Count; o++)
                    {
                        var ov = hoses[o];
                        if (!ov.rope || ov.plugE >= 0) continue;
                        var sq = ov.rope.SplineWorld;
                        for (int k = Mathf.Max(2, sq.Count / 8); k < sq.Count; k++)
                        {
                            float dd = Vector2.Distance(p, sq[k]) - hoseHalf;   // second half-thickness subtracted below
                            if (dd < g) { g = dd; who = "h" + o; }
                        }
                    }
                }
                if (g == float.MaxValue) continue;
                g = (g - hoseHalf) / pw;
                if (g < 0f) c.hoseBad++;
                if (g < c.hoseMin) { c.hoseMin = g; c.worstHose = "h" + h + " (anchor e" + hv.d.anchorElement + ") / " + who + " " + g.ToString("0.00"); }
            }
            if (c.hoseMin == float.MaxValue) c.hoseMin = 99f;
            return c;
        }

        // ------------------------------------------------------------------ port geometry

        public Vector2 PortOutward(Elem e, int p)
        {
            if (p >= 0 && p < e.mouth.Length && e.mouth[p]) return ((Vector2)e.mouth[p].right).normalized;
            return DirVec(Dir.Rotate(e.d.ports[p].dir, Dir.Mod4(Mathf.RoundToInt(-e.angle / 90f))));
        }

        /// <summary>World centre of the port's mouth art (o_1 / c_1), or the engine port position.</summary>
        public Vector3 MouthCenter(Elem e, int p)
        {
            if (p >= 0 && p < e.mouth.Length && e.mouth[p])
            {
                var sr = e.mouth[p].GetComponent<SpriteRenderer>();
                return sr ? SpriteCenter(sr) : e.mouth[p].position;
            }
            Engine.GetPortPosition(e.d.id, p, out float x, out float y);
            return B2W(x, y);
        }

        /// <summary>World centre of a sprite (works on inactive renderers, unlike Renderer.bounds).</summary>
        /// <remarks>A pulsing cap (ConnectorBlink) grows about this point, so it does not move.</remarks>
        public static Vector3 SpriteCenter(Renderer r)
        {
            var sr = r as SpriteRenderer;
            if (!sr || !sr.sprite) return r ? r.transform.position : Vector3.zero;
            var c = sr.drawMode == SpriteDrawMode.Simple ? sr.sprite.bounds.center : Vector3.zero;
            var w = sr.transform.TransformPoint(c); w.z = 0f; return w;
        }

        /// <summary>Where the plug centre of a connected hose sits: always IN FRONT of the pipe cap, the two wide faces touching,
        /// both collars whole (ref art, Flow Legends). Never on top of the cap.</summary>
        public Vector3 PlugPoint(int h, int e, int p) =>
            MouthCenter(elems[e], p) + (Vector3)(PortOutward(elems[e], p) * (CapHalf(elems[e], p) + hoses[h].plugHalf - capOverlap * PipeSize * K));

        /// <summary>Contact point of the pipe cap and the plug.</summary>
        Vector3 JunctionPoint(int e, int p) => MouthCenter(elems[e], p) + (Vector3)(PortOutward(elems[e], p) * CapHalf(elems[e], p));

        public static float HalfLength(Renderer r) =>
            r is SpriteRenderer sr && sr && sr.sprite ? sr.sprite.bounds.extents.x * Mathf.Abs(sr.transform.lossyScale.x) * ConnectorBlink.RestRatio(sr) : 0f;
        static float CapHalf(Elem e, int p) => p < e.mouth.Length && e.mouth[p] ? HalfLength(e.mouth[p].GetComponent<SpriteRenderer>()) : 0f;

        public Vector3 EyeWorld(int h)
        {
            var hv = hoses[h];
            if (hv.rope && hv.rope.movableConnectorMesh) { var c = SpriteCenter(hv.rope.movableConnectorMesh); c.z = 0f; return c; }
            return hv.rope ? hv.rope.lastPoint.position : Vector3.zero;
        }

        public Vector3 AnchorWorld(int h) => MouthCenter(elems[hoses[h].d.anchorElement], hoses[h].d.anchorPort);

        void AimEnd(Hose hv, int e, int p)
        {
            // plugged while the joint still turns: aim at the mouth where it will stop
            float seen = elems[e].angle;
            Place(elems[e], -90f * Engine.State.rot[elems[e].d.id]);
            Vector2 up = PortOutward(elems[e], p);
            Vector2 side = new Vector2(up.y, -up.x);
            Vector3 D = PlugPoint(hv.d.id, e, p);
            Vector3 T = D - (Vector3)(up * hv.plugAlong) - (Vector3)(side * hv.plugSide);
            T.z = 0f;
            hv.endT.position = T;
            hv.endT.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg - 90f);
            Place(elems[e], seen);
        }

        // ------------------------------------------------------------------ refresh

        /// <summary>Mirror engine state + flow. animate: rotations / hose snaps tween.</summary>
        public void Refresh(bool animate)
        {
            if (Engine == null) return;
            var st = Engine.State;
            var flow = Engine.Flow;
            // rotations
            foreach (var e in elems)
            {
                float target = -90f * st.rot[e.d.id];
                if (Mathf.Abs(Mathf.DeltaAngle(e.angle, target)) < 0.5f && (e.rotTween == null || !e.rotTween.IsActive())) { if (e.angle != target) Place(e, target); continue; }
                e.rotTween?.Kill();
                if (!animate) { Place(e, target); continue; }
                float from = e.angle, to = from + Mathf.DeltaAngle(from, target);
                var ee = e;
                float a = from;
                _repickWhenSettled = true;
                e.rotTween = DOTween.To(() => a, v => { a = v; Place(ee, v); }, to, 0.22f).SetEase(Ease.OutBack)
                    .OnComplete(() => Place(ee, target)).SetLink(e.go);
            }
            // valve / customers / fills
            foreach (var e in elems)
            {
                var d = e.d;
                var v = e.view;
                if (!v) continue;
                if (d.kind == ElementKinds.TankCorner && !string.IsNullOrEmpty(d.valve))
                {
                    bool open = st.valveOpen[d.id];
                    if (d.valve == ElementIds.ValveDecoy) v.SetState(open ? ElementState.OpenLeaking : ElementState.Locked);
                    else v.SetState(open ? ElementState.Open : ElementState.Locked);
                }
                ShowPipeState(v, d, st.valveOpen[d.id]);
            }
            // hoses
            bool plugsChanged = false;
            for (int h = 0; h < hoses.Count; h++)
            {
                var hv = hoses[h];
                if (!hv.rope || hv.dragging) continue;
                int ee = st.eyeElement[h], ep = st.eyePort[h];
                if (ee >= 0)
                {
                    if (hv.plugE != ee || hv.plugP != ep)
                    {
                        AimEnd(hv, ee, ep);
                        plugsChanged = true;
                        if (animate)
                        {
                            // Snap-start (drag loop off), connection tween, connect FX + pop on land
                            var fx = VfxAudio.Instance;
                            if (fx) fx.PlayHoseSnapStart();
                            var hh = hv; int te = ee, tp = ep;
                            hv.landed = false;
                            Transform eye = hv.rope.movableConnector, port = ep < elems[ee].leakAnchor.Length ? elems[ee].leakAnchor[ep] : null;
                            Transform from = Pours(eye) ? eye : Pours(port) ? port : null;
                            hv.pouring = from;
                            hv.pourLiquid = from && _leakLiquid.TryGetValue(from, out var lid) ? lid : ElementIds.Water;
                            hv.rope.SnapTo(hv.endT, HoverRoom(hv, ee, ep), () => OnHoseLanded(hh, te, tp));
                            _busyUntil = Mathf.Max(_busyUntil, Time.time + 0.6f);
                        }
                        else { hv.rope.SnapToInstant(hv.endT); hv.landed = true; }
                        hv.plugE = ee; hv.plugP = ep;
                    }
                }
                else if (hv.plugE != -1)
                {
                    plugsChanged = true;
                    if (animate)
                    {
                        // plugged before and not dragged: a rotation / undo popped it out (knocked-out feedback)
                        if (hv.plugE >= 0) OnHosePopped(hv);
                        hv.rope.ReturnToRest(); _busyUntil = Mathf.Max(_busyUntil, Time.time + 0.4f);
                    }
                    else hv.rope.ResetToRestInstant();
                    hv.plugE = -1; hv.plugP = -1; hv.landed = false;
                }
            }
            // free hoses re-posed for the new board (after the rotation tweens land, or right away)
            if (_repickWhenSettled) { } else if (plugsChanged || !animate) RepickRests(animate);
            UpdateMouths();
            UpdateViewFlow();
            // liquid front (WaterFlowController port): joints, customers and leaks follow it; instant on build / undo
            if (!animate) StepFlow(1e4f);
        }

        // ------------------------------------------------------------------ feel (hose feedback)

        /// <summary>How far in front of the port the plug may hover before it plunges: one cap length, less when the hose's
        /// own fixed end is close (one-cell gaps), so the hose never folds over its anchor.</summary>
        float HoverRoom(Hose hv, int e, int p)
        {
            float s = hv.rope.feelScale;
            Vector2 toAnchor = AnchorWorld(hv.d.id) - PlugPoint(hv.d.id, e, p), up = PortOutward(elems[e], p);
            float along = Vector2.Dot(toAnchor, up), side = Mathf.Abs(up.x * toAnchor.y - up.y * toAnchor.x);
            float room = HoseSettings.SnapHover * s;
            return along > 0f && side < 2f * PipeWorld ? Mathf.Clamp(along * 0.35f, 0.25f * s, room) : room;
        }

        /// <summary>End of the connection tween: VFX_PipeConnect_Water when either end pours (our leak at the eye or
        /// at the target port), VFX_PipeConnect_Empty otherwise, plus the pop sound; both blinks stop.</summary>
        void OnHoseLanded(Hose hv, int e, int p)
        {
            if (!hv.rope || hv.dragging || hv.plugE != e || hv.plugP != p) return;
            hv.landed = true;
            UpdateViewFlow();
            var plug = PlugBlink(hv); if (plug) plug.Pop();
            var cap = MouthBlink(e, p); if (cap) cap.Pop();
            var fx = VfxAudio.Instance;
            if (!fx) return;
            var mc = hv.rope.movableConnector;
            Transform root = mc && mc.childCount > 0 ? mc.GetChild(0) : mc;
            fx.PlayHoseConnect(root, JunctionPoint(e, p), hv.rope.feelScale, hv.pouring, hv.pourLiquid == ElementIds.Water ? null : Liquid(hv.pourLiquid));
        }

        bool Pours(Transform end) => end && _leaking.Contains(end);

        /// <summary>Out of time: every customer still without water plays its lose animation, if it has one.</summary>
        public void PlayLose()
        {
            foreach (var e in elems)
                if (e.anim && e.anim.lose.Length > 0 && e.view && e.view.CurrentState != ElementState.Happy) e.anim.Show(CustomerMood.Lose);
        }

        /// <summary>Joint tap: the knob presses in and springs back (ConnectorBlink-style OutCubic/InCubic) with the
        /// valve click (red_valve); the joint itself turns with the 0.22 s OutBack rotation tween in Refresh.</summary>
        public void PlayJointTap(int e)
        {
            if (e < 0 || e >= elems.Count) return;
            var k = elems[e].knob;
            if (k)
            {
                k.DOKill(true);
                Vector3 s0 = k.localScale;
                DOTween.Sequence().Append(k.DOScale(s0 * 0.82f, 0.07f).SetEase(Ease.OutCubic))
                    .Append(k.DOScale(s0, 0.18f).SetEase(Ease.OutBack)).SetLink(k.gameObject).SetTarget(k);
            }
            var fx = VfxAudio.Instance;
            if (fx) fx.OneShot(fx.valveClick, fx.valveVolume * 0.8f);
        }

        /// <summary>Valve toggle: the wheel turns a quarter (open = counter-clockwise) while VfxAudio.PlayValve plays
        /// red_valve + VFX_Valve_Connection (called by the controller).</summary>
        public void PlayValveTurn(int e, bool open)
        {
            if (e < 0 || e >= elems.Count) return;
            foreach (var t in elems[e].taps)
            {
                t.DOKill(true);
                t.DOPunchScale(t.localScale * 0.25f, 0.3f, 6, 0.6f).SetLink(t.gameObject);
            }
            var w = elems[e].wheel;
            if (!w || elems[e].taps.Count > 0) return;
            w.DOKill(true);
            w.DOLocalRotate(new Vector3(0f, 0f, open ? 90f : -90f), 0.3f, RotateMode.LocalAxisAdd).SetEase(Ease.OutBack).SetLink(w.gameObject);
        }

        /// <summary>Ring of a timer valve: turns once from open (0) to shut (1), red for the last 30 %.</summary>
        public void SetTimerRing(int e, float t)
        {
            if (e < 0 || e >= elems.Count) return;
            foreach (var r in elems[e].go.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!r.name.StartsWith(ElementPart.TimerRing)) continue;
                r.transform.localRotation = Quaternion.Euler(0f, 0f, -360f * t);
                r.color = t > 0.7f ? new Color(1f, 0.35f, 0.3f) : Color.white;
            }
        }

        /// <summary>A plugged hose knocked out by a rotation: HoseToHoseCollisionHandler sound (gofra_collision).</summary>
        void OnHosePopped(Hose hv)
        {
            var fx = VfxAudio.Instance;
            if (fx) fx.PlayHoseCollision();
        }

        /// <summary>Feedback counters (feel verification).</summary>

        // ------------------------------------------------------------------ liquid front (WaterFlowController port)
        // Flow rules (RECOVERED): sources are full; a reached pipe fills over Length / WaterSpeed
        // (linear); a full pipe passes the rest of the frame budget on to its outlets. Cut off from the source, the pipes empty
        // one after the other, away from the source (OnDrained calls DrainPipe on the next ones): a pipe starts when the pipe
        // that fed it is dry or disconnected. Here the pipes are the hoses (elements are short and count as instant): an element is reached
        // when it is an active source or when a hose leading into it is full. Joints, customers and leaks follow the front.

        // The view runs on what is really connected on screen: a hose being dragged, or still on its way to the port, is open
        // (the original links the two ends only when the connection tween completes).
        BoardState _viewState;
        FlowResult _viewFlow;

        void UpdateViewFlow()
        {
            _viewState = Engine.State; _viewFlow = Engine.Flow;
            BoardState open = null;
            for (int h = 0; h < hoses.Count; h++)
            {
                if (Engine.State.eyeElement[h] < 0 || (hoses[h].landed && !hoses[h].dragging)) continue;
                open ??= Engine.State.Clone();
                open.eyeElement[h] = -1; open.eyePort[h] = -1;
            }
            if (open == null) return;
            _viewState = open; _viewFlow = LiquidFlow.Evaluate(Engine.Board, open);
        }

        /// <summary>A hose is plugged in the engine but its plug has not touched the port yet.</summary>
        public bool PlugInFlight
        {
            get
            {
                if (Engine == null) return false;
                for (int h = 0; h < hoses.Count; h++) if (Engine.State.eyeElement[h] >= 0 && !hoses[h].landed) return true;
                return false;
            }
        }

        bool[] _hReached = new bool[0];
        readonly Queue<(int e, int lane, float budget)> _flowQ = new Queue<(int, int, float)>();

        float FlowDuration(Hose hv)
        {
            // fill time = FlowLength / WaterSpeed; FlowLength is mesh-local, so the hose scale
            // cancels out and a hose fills in the same time at any board scale
            if (hv.pipeWater != null) return Mathf.Max(0.02f, hv.pipeWater.Length / (ElementScale / HoseArtScale) * 0.45f / HoseSettings.WaterSpeed);
            float len = hv.rope ? hv.rope.FlowLength : 1f;
            return Mathf.Max(0.12f, len / HoseSettings.WaterSpeed);
        }

        /// <summary>The front has arrived everywhere it can reach. Water still running out of pipes that were cut off does not count.</summary>
        public bool FlowSettled
        {
            get
            {
                if (Engine == null) return true;
                if (PlugInFlight) return false;
                for (int h = 0; h < hoses.Count; h++) if (h < _hReached.Length && _hReached[h] && hoses[h].fill < 1f) return false;
                foreach (var e in elems)
                    for (int l = 0; l < e.fill.Length; l++) if (e.wet[l] && e.fill[l] < 1f) return false;
                var flow = _viewFlow;
                for (int e = 0; e < elems.Count; e++)
                    if (flow.elementLiquid != null && flow.elementLiquid[e] != 0 && !elems[e].reached[0]
                        && Engine.Board.SourceActive(e, _viewState)) return false;
                return true;
            }
        }

        float LaneDuration(Elem e, int port)
        {
            // same speed as in the hoses (their length is counted in hose units x dynamicLengthMultiplier)
            var water = e.WaterOf(port);
            float len = water.Any ? water.Length / (e.scale / HoseArtScale) * 0.45f : 0f;
            return Mathf.Max(0.05f, len / HoseSettings.WaterSpeed);
        }

        /// <summary>The front arrives at a port: it runs through the element's pipes, then on into the hoses behind it.</summary>
        void Enter(int i, int port, float budget)
        {
            var e = elems[i];
            int lane = e.lanes[port];
            if (e.wet[lane]) return;
            e.wet[lane] = true;
            if (e.tail[lane] > 0f) e.fill[lane] = e.tail[lane] = 0f;   // already running dry: fills anew from the inlet
            if (e.fill[lane] <= 0f || e.fill[lane] >= 1f) e.inPort[lane] = port;
            e.liquid[lane] = _viewFlow.portLiquid[i][port];
            if (e.fill[lane] < 1f)
            {
                float time = LaneDuration(e, port);
                e.fill[lane] += budget / time;
                if (e.fill[lane] < 1f) { e.fill[lane] = Mathf.Max(e.fill[lane], 1e-3f); return; }
                budget = (e.fill[lane] - 1f) * time;
                e.fill[lane] = 1f;
            }
            e.reached[lane] = true;
            _flowQ.Enqueue((i, lane, budget));
        }

        void ShowWater(Elem e)
        {
            var lanes = e.lanes;
            for (int w = 0; w < e.water.Length; w++)
            {
                // the fullest lane of this pipe, a supplied one first; arms of the other lanes stay empty behind the valve
                int lane = -1;
                for (int p = 0; p < lanes.Length; p++)
                    if (e.WaterOf(p) == e.water[w] && e.fill[lanes[p]] > 0f && (lane < 0 || Shown(lanes[p]) > Shown(lane))) lane = lanes[p];
                if (lane < 0) { e.water[w].Hide(); continue; }
                int m = e.liquid[lane];
                _shut.Clear();
                for (int p = 0; p < lanes.Length; p++) if (lanes[p] != lane && e.WaterOf(p) == e.water[w]) _shut.Add(PortOutward(e, p));
                Vector2 inlet = e.inPort[lane] >= 0 ? (Vector2)MouthCenter(e, e.inPort[lane]) : (Vector2)e.go.transform.position;
                e.water[w].Show(Liquid(ElementIds.LiquidOfBit(m & -m)), inlet, e.fill[lane], _shut, e.tail[lane]);
            }
            float Shown(int l) => e.fill[l] + (e.wet[l] ? 1f : 0f);
        }

        readonly List<Vector2> _shut = new List<Vector2>();

        void StepFlow(float dt)
        {
            if (Engine == null) return;
            var st = _viewState; var flow = _viewFlow; var b = Engine.Board;
            int n = elems.Count, H = hoses.Count;
            if (_hReached.Length != H) _hReached = new bool[H];
            System.Array.Clear(_hReached, 0, H);
            for (int e = 0; e < n; e++) UpdateLanes(elems[e], flow, b);
            foreach (var el in elems) { System.Array.Clear(el.wet, 0, el.wet.Length); System.Array.Clear(el.reached, 0, el.reached.Length); }
            _flowQ.Clear();
            for (int e = 0; e < n; e++)
                if (b.SourceActive(e, st) && flow.elementLiquid[e] != 0) { var el = elems[e]; el.reached[0] = el.wet[0] = true; el.fill[0] = 1f; el.tail[0] = 0f; el.liquid[0] = flow.elementLiquid[e]; el.inPort[0] = -1; _flowQ.Enqueue((e, 0, dt)); }
            var fx = VfxAudio.Instance;
            while (_flowQ.Count > 0)
            {
                var (e, lane, budget) = _flowQ.Dequeue();
                for (int h = 0; h < H; h++)
                {
                    if (_hReached[h] || flow.hoseLiquid[h] == 0) continue;
                    var hv = hoses[h];
                    int a = hv.d.anchorElement, eye = st.eyeElement[h];
                    bool fromAnchor = a == e && elems[a].lanes[hv.d.anchorPort] == lane;
                    if (!fromAnchor && (eye != e || elems[e].lanes[st.eyePort[h]] != lane)) continue;
                    int other = fromAnchor ? eye : a, port = fromAnchor ? st.eyePort[h] : hv.d.anchorPort;
                    _hReached[h] = true;
                    string lid = ElementIds.LiquidOfBit(flow.hoseLiquid[h] & -flow.hoseLiquid[h]);
                    hv.liquidId = lid;
                    LiquidColors(lid, out var core, out hv.border);
                    var liq = Liquid(lid);
                    if (liq) { hv.look = liq.Look; hv.items = liq.material ? liq.material.GetTexture(ItemTexId) : null; }
                    // FillPipe: a new input, or a hose already running dry, fills anew from that end; a full hose just goes on
                    bool turned = hv.inputElem != e || hv.reverse == fromAnchor;
                    if (hv.tail > 0f || (turned && (hv.fill < 1f || hv.core != core))) hv.fill = 0f;
                    hv.tail = 0f; hv.core = core;
                    if (turned)
                    {
                        if (hv.filling && hv.rope) hv.rope.OnDrainStart();   // the bubbles turn round
                        hv.inputElem = e; hv.reverse = !fromAnchor; hv.filling = false;
                    }
                    if (!hv.filling) { hv.filling = true; if (hv.rope) hv.rope.OnFillStart(hv.reverse); }
                    if (hv.fill < 1f)
                    {
                        hv.fill += budget / FlowDuration(hv);
                        if (hv.fill < 1f) continue;
                        float rest = (hv.fill - 1f) * FlowDuration(hv);
                        hv.fill = 1f;
                        if (fx && dt < 1f && hv.rope) fx.PlayPipeFilled();   // RECOVERED tube_full_up_01..05 per filled pipe
                        if (other >= 0) Enter(other, port, rest);
                    }
                    else if (other >= 0) Enter(other, port, budget);
                }
            }
            Drain(dt);
            bool anyFlow = System.Array.IndexOf(_hReached, true) >= 0;
            if (fx && dt < 1f) { if (anyFlow) fx.StartWaterLoop(); else fx.StopWaterLoop(); }
            ApplyFlowView(flow, dt < 1f);
        }

        /// <summary>Lanes of the element's ports. A valve that splits or joins them leaves the water in the arms that still hang
        /// on the inlet; the arm behind a shut valve is empty.</summary>
        void UpdateLanes(Elem e, FlowResult flow, PuzzleBoard b)
        {
            int i = e.d.id;
            var now = flow.lane[i];
            if (e.lanes == null) { e.lanes = (int[])now.Clone(); return; }
            // a one-way pipe counts as open only while its inlet is wet: let it run dry first
            if (b.OneWay(i) && now[1] != 0 && e.lanes[1] == 0 && e.fill[0] > 0f && flow.portLiquid[i][1] == 0) return;
            bool same = true;
            for (int p = 0; p < now.Length; p++) same &= now[p] == e.lanes[p];
            if (same) return;
            var was = e.lanes; var fill = (float[])e.fill.Clone(); var tail = (float[])e.tail.Clone();
            var liquid = (int[])e.liquid.Clone(); var inPort = (int[])e.inPort.Clone();
            e.lanes = (int[])now.Clone();
            for (int l = 0; l < fill.Length; l++) { e.fill[l] = e.tail[l] = 0f; e.liquid[l] = 0; e.inPort[l] = -1; }
            for (int p = 0; p < now.Length; p++)
            {
                int o = was[p], l = now[p];
                if (fill[o] <= e.fill[l] || (inPort[o] >= 0 && now[inPort[o]] != l)) continue;
                e.fill[l] = fill[o]; e.tail[l] = tail[o]; e.liquid[l] = liquid[o]; e.inPort[l] = inPort[o];
            }
        }

        /// <summary>The pipe that fed this hose is still joined to it and still holds water.</summary>
        bool HoseSupplied(int h)
        {
            var hv = hoses[h];
            if (hv.inputElem < 0 || (hv.reverse && _viewState.eyeElement[h] != hv.inputElem)) return false;
            var e = elems[hv.inputElem];
            return e.fill[e.lanes[hv.reverse ? _viewState.eyePort[h] : hv.d.anchorPort]] > 0f;
        }

        bool LaneSupplied(Elem e, int lane)
        {
            int p = e.inPort[lane];
            if (p < 0 || e.lanes[p] != lane) return false;
            for (int h = 0; h < hoses.Count; h++)
            {
                var hv = hoses[h];
                bool feeds = hv.reverse ? hv.d.anchorElement == e.d.id && hv.d.anchorPort == p : _viewState.eyeElement[h] == e.d.id && _viewState.eyePort[h] == p;
                if (feeds) return hv.fill > 0f;
            }
            return false;
        }

        readonly List<Hose> _dryHoses = new List<Hose>();
        readonly List<(Elem e, int lane)> _dryLanes = new List<(Elem, int)>();

        /// <summary>WaterFlowController.DrainPipe / OnDrained: water cut off from its source runs out pipe by pipe, from the end
        /// nearest to the source; the pipes behind stay full until it is their turn.</summary>
        void Drain(float dt)
        {
            _dryHoses.Clear(); _dryLanes.Clear();
            bool waiting = false, filling = false, instant = dt >= 1f;
            for (int h = 0; h < hoses.Count; h++)
            {
                var hv = hoses[h];
                if (_hReached[h]) { filling |= hv.fill < 1f; continue; }
                if (hv.fill <= 0f) { hv.inputElem = -1; hv.filling = false; continue; }
                if (instant || hv.tail > 0f || !HoseSupplied(h)) _dryHoses.Add(hv); else waiting = true;
            }
            foreach (var e in elems)
                for (int l = 0; l < e.fill.Length; l++)
                {
                    if (e.wet[l]) { filling |= e.fill[l] < 1f; continue; }
                    if (e.fill[l] <= 0f) { e.inPort[l] = -1; continue; }
                    if (instant || e.tail[l] > 0f || !LaneSupplied(e, l)) _dryLanes.Add((e, l)); else waiting = true;
                }
            if (waiting && !filling && _dryHoses.Count == 0 && _dryLanes.Count == 0)
            {
                // nothing moves and nothing feeds them: never leave water standing in a cut off pipe
                for (int h = 0; h < hoses.Count; h++) if (!_hReached[h] && hoses[h].fill > 0f) _dryHoses.Add(hoses[h]);
                foreach (var e in elems) for (int l = 0; l < e.fill.Length; l++) if (!e.wet[l] && e.fill[l] > 0f) _dryLanes.Add((e, l));
            }
            float step = dt * Feel.drainSpeed;
            foreach (var hv in _dryHoses)
            {
                if (hv.filling) { hv.filling = false; if (hv.rope) hv.rope.OnDrainStart(); }
                hv.tail += step / FlowDuration(hv);
                if (instant || hv.tail >= hv.fill) { hv.fill = hv.tail = 0f; hv.inputElem = -1; }
            }
            foreach (var (e, l) in _dryLanes)
            {
                e.tail[l] += step / LaneDuration(e, e.inPort[l] >= 0 ? e.inPort[l] : l);
                if (instant || e.tail[l] >= e.fill[l]) { e.fill[l] = e.tail[l] = 0f; e.liquid[l] = 0; e.inPort[l] = -1; }
            }
        }

        /// <summary>Joints fill, customers turn happy, leaks start only where the front has arrived.</summary>
        void ApplyFlowView(FlowResult flow, bool live)
        {
            var fx = VfxAudio.Instance;
            for (int i = 0; i < elems.Count; i++)
            {
                var e = elems[i]; var d = e.d; var v = e.view;
                bool reached = System.Array.IndexOf(e.reached, true) >= 0;
                ShowWater(e);
                bool holds = System.Array.Exists(e.fill, f => f > 0f);
                if (ElementKinds.IsCustomer(d.kind))
                {
                    bool was = v && v.CurrentState == ElementState.Happy;
                    // cut off from the source, the customer stays happy until the water in its pipe is gone
                    bool fed = (reached && flow.fedCustomers.Contains(d.id)) || (was && holds && flow.elementLiquid[d.id] == 0);
                    if (v && (fed || Time.time >= e.wrongUntil || !v.SetState(ElementState.Wrong))) v.SetState(fed ? ElementState.Happy : ElementState.Waiting);
                    if (e.anim) e.anim.Show(fed ? CustomerMood.Win : CustomerMood.Idle);
                    if (e.badge) e.badge.SetState(fed ? ElementState.Done : ElementState.WaitingOne);
                    if (fed && !was && live) HappyCount++;
                    e.fed = fed;
                }
                else if (d.kind == ElementKinds.Joint && v)
                {
                    int m = 0;
                    for (int l = 0; l < e.fill.Length; l++) if (e.fill[l] > 0f) m |= e.liquid[l];
                    if (e.shape?.wetStates != null) v.SetState(e.shape.wetStates[Mathf.Min(2, LiquidFlow.BitCount(m))]);
                    else if (!v.HasState(ElementState.Filled)) { }
                    else if (m != 0)
                    {
                        var liq = Liquid(ElementIds.LiquidOfBit(m & -m));
                        if (liq) { v.liquid = liq; ApplyTint(v, liq); }
                        v.SetState(ElementState.Filled);
                    }
                    else v.SetState(ElementState.Empty);
                }
            }
            UpdateLeaks(flow);
        }

        /// <summary>Every customer has got its liquid and shows it (the front has arrived).</summary>
        public bool CustomersHappy => !elems.Exists(e => ElementKinds.IsCustomer(e.d.kind) && !e.fed);

        /// <summary>A customer is still being filled (CustomerAnim.preWin).</summary>
        public bool CustomerFilling => elems.Exists(e => e.anim && e.anim.Filling);

        /// <summary>Customers served so far (the front reached them).</summary>
        public int HappyCount { get; private set; }

        /// <summary>The fixed end of a hose has its own clamp, so the pipe cap under it is hidden. A plugged port keeps its cap:
        /// the hose plug sits in front of it.</summary>
        void UpdateMouths()
        {
            foreach (var e in elems)
                for (int p = 0; p < e.mouth.Length; p++)
                {
                    var m = e.mouth[p]; if (!m) continue;
                    var sr = m.GetComponent<SpriteRenderer>(); if (!sr) continue;
                    // hoseCap: a hose clamps its own cap over this port. bare: a rigid pipe runs straight out of it,
                    // nothing is drawn there at all - and with no collar there is nothing to throw a contact shadow.
                    bool hoseCap = false, bare = false;
                    foreach (var h in hoses)
                    {
                        if (h.d.Rigid)
                        {
                            if (!h.capB && h.plugE == e.d.id && h.plugP == p || !h.capA && h.d.anchorElement == e.d.id && h.d.anchorPort == p) { bare = true; break; }
                        }
                        else if (h.d.anchorElement == e.d.id && h.d.anchorPort == p) { hoseCap = true; break; }
                    }
                    sr.enabled = !(hoseCap || bare);
                    // a collar that is not drawn throws no shadow either (the hose's clamp has its own)
                    foreach (Transform c in m) if (PipeShadow.Is(c)) c.gameObject.SetActive(sr.enabled);
                }
        }

        void ApplyTint(ElementView v, LiquidDefinition liq)
        {
            if (v.liquidTinted == null) return;
            foreach (var sr in v.liquidTinted) ElementView.Paint(sr, liq);
        }

        static readonly int ItemTexId = Shader.PropertyToID("_ItemTex");

        void LiquidColors(string id, out Color core, out Color border)
        {
            var liq = Liquid(id);
            core = liq ? liq.color : Color.cyan;
            border = liq ? liq.colorDark : Color.blue;
        }

        readonly Dictionary<Transform, string> _leakLiquid = new Dictionary<Transform, string>();
        readonly Dictionary<Transform, string> _leakLiquidNow = new Dictionary<Transform, string>();

        /// <summary>Leak prefab of a liquid mask: the lowest liquid bit (a mix uses its first component).</summary>
        GameObject LeakPrefab(string lid)
        {
            var liq = Liquid(lid);
            return liq ? liq.leakFxPrefab : null;
        }

        /// <summary>The hose is on its way into its port: both ends stop leaking before the plug-in motion plays.</summary>
        static bool Plugging(Hose hv) => hv.plugE >= 0 && !hv.landed && !hv.dragging;

        bool PluggingInto(int e, int p)
        {
            foreach (var hv in hoses) if (Plugging(hv) && hv.plugE == e && hv.plugP == p) return true;
            return false;
        }

        bool PluggingEnd(Transform end)
        {
            foreach (var hv in hoses)
                if (Plugging(hv) && ((hv.rope && hv.rope.movableConnector == end)
                    || (hv.plugP < elems[hv.plugE].leakAnchor.Length && elems[hv.plugE].leakAnchor[hv.plugP] == end))) return true;
            return false;
        }

        void UpdateLeaks(FlowResult flow)
        {
            var fx = VfxAudio.Instance;
            _leakNow.Clear(); _leakLiquidNow.Clear();
            foreach (var lk in flow.leaks)
            {
                Transform t = null;
                if (lk.hose >= 0)
                {
                    var hv = hoses[lk.hose];
                    // the open eye pours once the front has run the whole hose (full pipe with an open outlet)
                    if (hv.rope && hv.rope.movableConnector && hv.fill >= 1f && !hv.reverse && !Plugging(hv)) t = hv.rope.movableConnector;
                }
                else if (lk.element >= 0 && lk.element < elems.Count && elems[lk.element].reached[elems[lk.element].lanes[lk.port]])
                {
                    var e = elems[lk.element];
                    if (lk.port >= 0 && lk.port < e.leakAnchor.Length && e.leakAnchor[lk.port] && !PluggingInto(lk.element, lk.port)) t = e.leakAnchor[lk.port];
                }
                if (!t) continue;
                _leakNow.Add(t);
                _leakLiquidNow[t] = lk.liquidMask != 0 ? ElementIds.LiquidOfBit(lk.liquidMask & -lk.liquidMask) : ElementIds.Water;
            }
            // a fed customer: its liquid keeps pouring out of the spout into the picture
            foreach (var e in elems)
            {
                if (!e.showerTip || !e.view || e.view.CurrentState != ElementState.Happy) continue;
                int m = 0;
                for (int l = 0; l < e.fill.Length; l++) if (e.fill[l] > 0f) m |= e.liquid[l];
                if (m == 0) continue;
                _leakNow.Add(e.showerTip);
                _leakLiquidNow[e.showerTip] = ElementIds.LiquidOfBit(m & -m);
            }
            // a leak whose liquid changed restarts with the new liquid's prefab
            var gone = new List<Transform>();
            foreach (var t in _leaking)
                if (!_leakNow.Contains(t) || (_leakLiquid.TryGetValue(t, out var was) && was != _leakLiquidNow[t])) gone.Add(t);
            foreach (var t in gone) { _leaking.Remove(t); _leakLiquid.Remove(t); if (fx) fx.StopLeak(t, PluggingEnd(t)); }
            foreach (var t in _leakNow)
                if (_leaking.Add(t))
                {
                    string lid = _leakLiquidNow[t];
                    _leakLiquid[t] = lid;
                    if (!fx) continue;
                    var fed = elems.Find(x => x.showerTip == t);
                    if (fed != null) { fx.StartShower(t, LeakPrefab(lid), fed.showerWidth, t.parent.GetComponent<SpriteRenderer>(), ShowerOrder, ShowerBox(fed)); continue; }
                    bool hose = t.GetComponentInParent<CorrugatedHose>();
                    fx.StartLeakFx(t, LeakPrefab(lid), hose);
                }
        }

        void Update()
        {
            if (_repickWhenSettled && RotationsSettled()) { _repickWhenSettled = false; RepickRests(true); }
            if (Engine != null && _viewState != null) StepFlow(Time.deltaTime);
            FollowFinger(Time.deltaTime);
            foreach (var hv in hoses)
            {
                if (hv.pipeWater != null) ShowPipeWater(hv);
                if (!hv.rope) continue;
                hv.rope.showLiquid = hv.fill > 0f;
                hv.rope.liquidFill = hv.fill;
                hv.rope.liquidTail = hv.tail;
                hv.rope.liquidReverse = hv.reverse;
                hv.rope.liquidCore = hv.core;
                hv.rope.liquidBorder = hv.border;
                hv.rope.liquidLook = hv.look;
                hv.rope.liquidItems = hv.items;
            }
        }

        // ------------------------------------------------------------------ input helpers

        public int PickHoseEye(Vector3 world, float radius)
        {
            int best = -1; float bd = radius * radius;
            for (int h = 0; h < hoses.Count; h++)
            {
                if (!hoses[h].rope) continue;
                float d = ((Vector2)(EyeWorld(h) - world)).sqrMagnitude;
                if (d < bd) { bd = d; best = h; }
            }
            return best;
        }

        public int PickJoint(Vector3 world, float radius)
        {
            int best = -1; float bd = float.MaxValue;
            foreach (var e in elems)
            {
                if (e.d.kind != ElementKinds.Joint || !e.d.rotatable) continue;
                float d = ((Vector2)(e.center - world)).magnitude;
                if (e.knob) d = Mathf.Min(d, ((Vector2)(e.knob.position - world)).magnitude);
                if (d <= radius && d < bd) { bd = d; best = e.d.id; }
            }
            return best;
        }

        public int PickValve(Vector3 world, float radius)
        {
            int best = -1; float bd = float.MaxValue;
            foreach (var e in elems)
            {
                if (string.IsNullOrEmpty(e.d.valve)) continue;
                foreach (var t in e.taps)
                {
                    float dt = ((Vector2)(t.position - world)).magnitude;
                    if (dt <= radius && dt < bd) { bd = dt; best = e.d.id; }
                }
                if (e.d.kind != ElementKinds.TankCorner) continue;
                Vector3 p = e.wheel ? e.wheel.position : B2W(e.d.valveX, e.d.valveY);
                float d = ((Vector2)(p - world)).magnitude;
                if (d <= radius && d < bd) { bd = d; best = e.d.id; }
            }
            return best;
        }

        public Vector3 KnobWorld(int e) => elems[e].knob ? elems[e].knob.position : elems[e].center;
        public Vector3 ValveWorld(int e) => elems[e].d.kind == ElementKinds.Joint ? elems[e].taps.Count > 0 ? elems[e].taps[0].position : elems[e].center : elems[e].wheel ? elems[e].wheel.position : B2W(elems[e].d.valveX, elems[e].d.valveY);

        /// <summary>
        /// Drawing order of a hose: order body with its liquid, + 1 bubbles in the liquid and contact shadows, + 2 plug and flange,
        /// above that its leak. Its drop shadow stays under all pipe art, with the shadows of the pipes. Everything keeps its place relative to the body.
        /// </summary>
        void SetOrder(CorrugatedHose rope, int order)
        {
            int by = order - rope.sortingOrder2D;
            foreach (var r in rope.GetComponentsInChildren<Renderer>(true)) if (r.name != PipeShadow.Name) r.sortingOrder += by;
            rope.SetSorting2D("Default", order, pipeShadowOrder);
        }

        /// <summary>A dragged hose is drawn over all others.</summary>
        const int DragOrder = 100;

        public void BeginDrag(int h)
        {
            var hv = hoses[h];
            hv.dragging = true; hv.landed = false;
            hv.plugE = -2; hv.plugP = -2;   // unknown: the next Refresh re-snaps / returns
            hv.rope.dragging = true;
            hv.hasGoal = false; hv.nearE = -1; hv.nearP = -1;
            SetOrder(hv.rope, DragOrder);
            hv.rope.SetSelected(true);
            ShowHighlights(h);
            UpdateViewFlow();   // grabbing a plugged hose opens both ends at once
        }

        /// <summary>
        /// Finger moved while dragging (HoseMovementHandler.TryDrag): the plug target is the finger lifted by
        /// HoseSettings.HoseMovementOffset (hose units, x the hose scale) so the plug stays visible above the finger, limited
        /// to the hose reach around its anchor; the end follows it in FollowFinger.
        /// </summary>
        public void DragTo(int h, Vector3 world)
        {
            var hv = hoses[h];
            Vector3 a = AnchorWorld(h);
            Vector3 lift = (Vector3)HoseSettings.HoseMovementOffset * HoseUnit;
            Vector3 v = world + lift - a; v.z = 0f;
            float max = (hv.d.Reach + 0.15f) * K;
            if (v.magnitude > max) v = v.normalized * max;
            hv.dragGoal = a + v;     // where the finger wants the plug centre
            hv.finger = world;
            hv.hasGoal = true;
            UpdateNearestBlink(h);
            // the hose itself gives less, unless there is a port to stretch to: as far as its zone goes. Near a port the plug goes on following the
            // finger, over the collar too (Flow Legends); it only lines up with the collar when it is let go
            float free = FreeLength(hv, v);
            if (hv.nearE >= 0) free = Mathf.Max(free, ((Vector2)(PlugPoint(h, hv.nearE, hv.nearP) - a)).magnitude + Feel.snapRange * PipeWorld);
            hv.plugGoal = a + Vector3.ClampMagnitude(v, free);
        }

        /// <summary>
        /// How far a dragged hose gives: its own length (HoseData.Reach), the same whichever way it is pulled and whatever ports are
        /// free at the moment. It used to be shorter in the open and longer towards a port it could go into, so the same hose came
        /// out longer after a joint had been turned.
        /// </summary>
        float FreeLength(Hose hv, Vector2 pull) => hv.d.Reach * K;

        /// <summary>HoseMovementHandler.FixedUpdate: pos += (target - pos) * 0.22 per 0.02 s step. Done per drawn frame with the
        /// same speed, because fixed steps and frames do not line up and the dragged plug would shake.</summary>
        void FollowFinger(float dt)
        {
            float k = 1f - Mathf.Pow(1f - HoseSettings.FingerFollowCoeff, dt / 0.02f);
            foreach (var hv in hoses)
            {
                if (!hv.dragging || !hv.hasGoal || !hv.rope) continue;
                hv.rope.aimAngle = AimAt(hv.d.id, hv.nearE, hv.nearP);
                Vector3 eye = hv.rope.movableConnectorMesh ? SpriteCenter(hv.rope.movableConnectorMesh) : hv.rope.lastPoint.position;
                Vector3 lp = hv.rope.lastPoint.position;
                Vector3 t = hv.plugGoal + (lp - eye); t.z = lp.z;
                if (((Vector2)(t - lp)).sqrMagnitude < Mathf.Epsilon) continue;
                hv.rope.DragTowards(t, k);
            }
        }

        // ---- connector blink (HoseConnector.FixedUpdate): the port the hose would connect to if released now
        // pulses with the star sparkle, and the dragged plug pulses with it
        ConnectorBlink MouthBlink(int e, int p)
        {
            if (e < 0 || e >= elems.Count || p < 0 || p >= elems[e].mouth.Length || !elems[e].mouth[p]) return null;
            var r = elems[e].mouth[p].GetComponent<SpriteRenderer>();
            var fx = VfxAudio.Instance;
            return r ? ConnectorBlink.On(r, fx ? fx.connectorStar : null) : null;
        }

        ConnectorBlink PlugBlink(Hose hv)
        {
            var fx = VfxAudio.Instance;
            return hv.rope && hv.rope.movableConnectorMesh ? ConnectorBlink.On(hv.rope.movableConnectorMesh, fx ? fx.connectorStar : null) : null;
        }

        void UpdateNearestBlink(int h)
        {
            var hv = hoses[h];
            if (Engine == null) return;
            FindSnap(h, out int be, out int bp);
            if (be != hv.nearE || bp != hv.nearP)
            {
                var ob = MouthBlink(hv.nearE, hv.nearP); if (ob) ob.StopBlink();
                var nb = MouthBlink(be, bp); if (nb) nb.StartBlink();
                hv.nearE = be; hv.nearP = bp;
            }
            var own = PlugBlink(hv);
            if (own) { if (be >= 0) { if (!own.IsBlinking) own.StartBlink(); } else own.StopBlink(); }
        }

        /// <summary>
        /// Flow Legends: while a port is the target the dragged plug LOOKS AT its collar from wherever it is - from the left it
        /// faces right, from the right left, from in front straight into it - and turns along as it moves round the collar.
        /// Without a target (NaN) it turns after the finger (CorrugatedHose).
        /// </summary>
        float AimAt(int h, int e, int p)
        {
            if (e < 0) return float.NaN;
            Vector2 into = -PortOutward(elems[e], p);
            // a point just inside the pipe: right in front of the collar the plug then already lines up with it
            Vector2 look = (Vector2)MouthCenter(elems[e], p) + into * (AimDepth * PipeWorld) - (Vector2)EyeWorld(h);
            // dragged over the collar or past it, it looks at a point still a little ahead: it never turns back out of the
            // pipe and does not flip from one side to the other
            float ahead = Mathf.Max(Vector2.Dot(look, into), AimAhead * PipeWorld), side = into.x * look.y - into.y * look.x;
            float off = Mathf.Clamp(Mathf.Atan2(side, ahead) * Mathf.Rad2Deg, -AimMax, AimMax);
            return Mathf.Atan2(into.y, into.x) * Mathf.Rad2Deg + off;
        }

        /// <summary>MEASURED on the recording: beside the collar the plug is turned up to 80 degrees from the pipe.</summary>
        const float AimDepth = 0.5f, AimMax = 80f;
        /// <summary>Pipe widths the point the plug looks at stays ahead of it at least.</summary>
        const float AimAhead = 0.75f;
        /// <summary>Pipe widths the plug has to go past the edge of a port's zone before it loses it.</summary>
        const float SnapKeep = 0.25f;

        void StopNearestBlink(Hose hv)
        {
            if (hv.rope) hv.rope.aimAngle = float.NaN;
            var ob = MouthBlink(hv.nearE, hv.nearP); if (ob) ob.StopBlink();
            hv.nearE = -1; hv.nearP = -1;
            var own = PlugBlink(hv); if (own) own.StopBlink();
        }

        /// <summary>
        /// Port the dragged plug connects to when released: a free port within the hose length with the plug in its zone (the
        /// place the finger holds the plug at, above the finger). Like the trigger boxes of the original the zone is a box round the connected
        /// position: HoseConfig.snapRange to either side and behind, snapAhead out in front of the mouth. Of several ports the one whose mouth is nearest: two mouths facing each other across one cell share
        /// almost the same plug position.
        /// </summary>
        public bool FindSnap(int h, out int e, out int p)
        {
            e = -1; p = -1;
            if (Engine == null) return false;
            var hv = hoses[h];
            // where the finger holds the plug, not where the plug is: that is still catching up.
            // The plug floats above the finger, but players put the finger itself on the mouth just as often: both count
            Vector2 at = hv.hasGoal ? (Vector2)hv.dragGoal : EyeWorld(h);
            // a short hose stops at its full length while the finger goes on past the mouth: the plug seen in front of the port counts too
            Vector2 from = AnchorWorld(h), held = hv.hasGoal ? from + Vector2.ClampMagnitude(at - from, FreeLength(hv, at - from)) : at;
            float range = Feel.snapRange * PipeWorld, ahead = Mathf.Max(range, Feel.snapAhead * PipeWorld);
            float best = float.MaxValue;
            foreach (var t in Engine.GetPlugTargets(h)) Try(t.element, t.port, ref e, ref p);
            // its current port (the engine lists only free ports)
            if (Engine.State.eyeElement[h] >= 0) Try(Engine.State.eyeElement[h], Engine.State.eyePort[h], ref e, ref p);
            return e >= 0;

            void Try(int te, int tp, ref int be, ref int bp)
            {
                Vector2 plug = PlugPoint(h, te, tp), outward = PortOutward(elems[te], tp);
                // the port already aimed at is let go a little later, so at the edge of its zone it does not flicker
                float keep = hv.dragging && te == hv.nearE && tp == hv.nearP ? SnapKeep * PipeWorld : 0f;
                bool InZone(Vector2 q)
                {
                    float front = Vector2.Dot(q - plug, outward), side = Vector2.Dot(q - plug, Vector2.Perpendicular(outward));
                    return Mathf.Abs(side) <= range + keep && front >= -range - keep && front <= ahead + keep;
                }
                if (hv.hasGoal && InZone(hv.finger))
                {
                    float near = ((Vector2)MouthCenter(elems[te], tp) - hv.finger).magnitude + PipeWorld;   // the plug itself in front of a port goes first
                    if (near < best) { best = near; be = te; bp = tp; }
                }
                bool goal = InZone(at);
                Vector2 seen = goal ? at : held;
                float d = 0f;
                if (!goal && !InZone(held))
                {
                    // pulled on past the port: it still counts, after every port the plug is really at
                    seen = from + Vector2.ClampMagnitude(at - from, (plug - from).magnitude);
                    if (!InZone(seen)) return;
                    d = K;
                }
                d += ((Vector2)MouthCenter(elems[te], tp) - seen).magnitude;
                if (d < best) { best = d; be = te; bp = tp; }
            }
        }

        public void EndDrag(int h)
        {
            var hv = hoses[h];
            hv.hasGoal = false;
            StopNearestBlink(hv);
            hv.dragging = false;
            hv.rope.dragging = false;
            hv.rope.SetSelected(false);
            hv.rope.aimAngle = float.NaN;
            SetOrder(hv.rope, hv.order);
            ClearHighlights();
        }

        void ShowHighlights(int h)
        {
            ClearHighlights();
            if (!Feel.blinkFarPorts || !socketHighlightPrefab || Engine == null) return;
            foreach (var t in Engine.GetPlugTargets(h))
            {
                var e = elems[t.element];
                var m = t.port < e.mouth.Length ? e.mouth[t.port] : null;
                if (!m) continue;
                var g = Instantiate(socketHighlightPrefab, m);
                g.name = "SocketGlow";
                var sr = g.GetComponent<SpriteRenderer>();
                var msr = m.GetComponent<SpriteRenderer>();
                // round the middle of the cap: both pivots are off-centre (the cap's is where it joins the pipe)
                Vector3 cap = msr && msr.sprite ? msr.sprite.bounds.center : Vector3.zero;
                g.transform.localRotation = Quaternion.identity;
                g.transform.localScale = Vector3.one;
                g.transform.localPosition = cap - (sr && sr.sprite ? sr.sprite.bounds.center : Vector3.zero);
                if (sr)
                {
                    sr.sortingLayerName = "Default";
                    sr.sortingOrder = (msr ? msr.sortingOrder : 3) + 1;
                    sr.DOFade(0.35f, 0.35f).SetLoops(-1, LoopType.Yoyo).SetLink(g);
                }
                _highlights.Add(g);
            }
        }

        void ClearHighlights()
        {
            foreach (var g in _highlights) if (g) Destroy(g);
            _highlights.Clear();
        }

        // ------------------------------------------------------------------ feedback

        /// <param name="wrongLiquid">A customer got a liquid it does not want: it shows its own picture for that, if it has one.</param>
        public void PlayOops(int element, float duration, GameObject oopsFxPrefab, bool wrongLiquid = false)
        {
            if (_root) _root.DOShakePosition(0.45f, 0.25f * K * 0.4f, 18).SetLink(_root.gameObject);
            Vector3 at = Origin + new Vector3(N * 0.5f * K, N * 0.5f * K, 0f);
            if (element >= 0 && element < elems.Count)
            {
                var e = elems[element];
                at = e.center;
                if (wrongLiquid && ElementKinds.IsCustomer(e.d.kind) && e.view && e.view.SetState(ElementState.Wrong)) e.wrongUntil = Time.time + duration * 0.95f;
                foreach (var sr in e.go.GetComponentsInChildren<SpriteRenderer>())
                {
                    if (PipeShadow.Is(sr)) continue;
                    var c0 = sr.color;
                    var s = sr;
                    s.DOColor(new Color(1f, 0.35f, 0.35f, c0.a), 0.2f).SetLoops(Mathf.Max(2, Mathf.RoundToInt(duration / 0.2f) & ~1), LoopType.Yoyo)
                        .SetLink(sr.gameObject).OnComplete(() => { if (s) s.color = c0; }).OnKill(() => { if (s) s.color = c0; });
                }
            }
            if (oopsFxPrefab)
            {
                var fx = Instantiate(oopsFxPrefab, _root);
                fx.name = "OopsFx";
                fx.transform.position = at + new Vector3(0f, 0.35f * K, -0.1f);
                fx.transform.localScale = Vector3.zero;
                fx.transform.DOScale(ElementScale * 5f, 0.3f).SetEase(Ease.OutBack).SetLink(fx);
                foreach (var r in fx.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder += 100;
                Destroy(fx, duration);
            }
        }
    }
}
