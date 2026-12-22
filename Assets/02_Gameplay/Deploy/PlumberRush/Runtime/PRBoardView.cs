using System.Collections.Generic;
using DG.Tweening;
using FlowLegend.PlumberRush.Model;
using UnityEngine;

namespace FlowLegend.PlumberRush
{
    /// <summary>
    /// View of one Plumber Rush puzzle. Board units (PRGeometry: 1 cell = 1, origin = bottom-left of the grid) map to world
    /// by <see cref="K"/> + <see cref="Origin"/>, fitted into the portrait camera under the HUD.
    /// Every element is its PR_* prefab (art lives in the prefab); this class only places roots, turns RotationRoot,
    /// switches PRElementView states / liquid and spawns the FL leak VFX. Hoses are the FL corrugated hose (FLCorrugatedHose,
    /// PR green / purple prefabs): fixed start on the anchor port's mouth, eye end snapped onto the plugged port's mouth.
    /// Rules live in PRPuzzleEngine; <see cref="Refresh"/> mirrors engine state + flow.
    /// </summary>
    public class PRBoardView : MonoBehaviour
    {
        [Header("Data")]
        public PRElementLibrary elementLibrary;
        public PRLiquidLibrary liquidLibrary;
        [Header("Prefabs")]
        [Tooltip("FL corrugated hose, green (hose_spring).")] public GameObject hoseGreenPrefab;
        [Tooltip("FL corrugated hose, purple (hose_spring_preplugged).")] public GameObject hosePurplePrefab;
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
        [Tooltip("Top floor: inlet at N + 0.3; frame fits this width (fraction of a customer slot) and height (cells).")]
        public float customerSlotFill = 0.88f, customerMaxW = 1.45f, customerMaxH = 0.78f;
        [Tooltip("Customer in a grid cell (customer_mid): max size in cells.")]
        public float midCustomerMaxW = 0.8f, midCustomerMaxH = 0.5f;
        [Tooltip("Top of the floor strip (board y); tub / tanks / plumber stand on it.")]
        public float floorTopY = -0.95f;
        public float plumberScale = 0.8f;
        [Tooltip("Hose plug sits this far (board units) out from the mouth centre.")]
        public float plugInset = 0.02f;
        [Tooltip("Rest pose bend of free hoses (deg, alternating sign).")]
        public float restBend = 22f;

        // prefab geometry: element prefabs at scale 0.55 have 1 board unit = 1.1 world (2 prefab units per cell:
        // pipe d_1 0.4 u = 0.2 cell, joint arms 0.58 u = PRGeometry.ArmLen 0.29 -> mouth pivots)
        const float PrefabBaseScale = 0.55f, PrefabWorldPerBoard = 1.1f;
        /// <summary>World thickness of a rigid pipe (d_1, 0.4 prefab units).</summary>
        public float PipeWorld => 0.4f * ElementScale;
        // PR part sprites (PPU 140) at scale 1 <-> FL piece sprites drawn at 2.76: FL hose at scale (elementScale / 2.76)
        const float FLArtScale = 2.76f;

        public float K { get; private set; } = 1f;
        public Vector3 Origin { get; private set; }
        public float ElementScale { get; private set; } = 1f;
        public int N { get; private set; } = 3;
        public float ScreenWorldWidth { get; private set; } = 10f;
        public PRPuzzleEngine Engine { get; private set; }
        public Transform BoardRoot => _root;

        public class Elem
        {
            public PRElementData d;
            public GameObject go;
            public PRElementView view;
            public Transform rotRoot, knob, wheel;
            public Vector3 center, offset0;
            public float angle, scale;
            public Transform[] mouth;
            public Transform[] leakAnchor;
            public PRElementView badge;
            public Tween rotTween;
        }

        public class Hose
        {
            public PRHoseData d;
            public FLCorrugatedHose fl;
            public FLEnd end;
            public Transform endT;
            public int plugE = -1, plugP = -1;
            public bool dragging;
            public float plugAlong, plugSide;
            public float fill, fillTarget;
            public int inputElem = -1, nearE = -1, nearP = -1;
            public Vector3 dragGoal;
            public bool hasGoal;
            public bool reverse, filling, draining;
            public Color core, border;
            public Material flowMat;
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
                foreach (var h in hoses) if (h.fl && (h.fl.IsSnapping || h.fl.IsReturning)) return true;
                return false;
            }
        }

        // ------------------------------------------------------------------ mapping

        public Vector3 B2W(float bx, float by) => Origin + new Vector3(bx * K, by * K, 0f);
        public Vector2 W2B(Vector3 w) => new Vector2((w.x - Origin.x) / K, (w.y - Origin.y) / K);
        static Vector2 DirVec(int dir) => new Vector2(PRDir.Dx(dir), PRDir.Dy(dir));

        void Layout(int n)
        {
            if (!cam) cam = Camera.main;
            N = n;
            float h = cam.orthographicSize * 2f, w = h * cam.aspect;
            ScreenWorldWidth = w;
            Vector3 c = cam.transform.position;
            float availW = w * (1f - 2f * sideMargin), availH = h * (1f - topReserved - bottomReserved);
            float bw = n + boundLeft + boundRight, bh = n + boundBottom + boundTop;
            K = Mathf.Min(availW / bw, availH / bh);
            // floor strip anchored to the bottom of the screen; the inlet stubs take up whatever is left up to the frame
            float bottomW = c.y - h * 0.5f + h * bottomReserved;
            float midBx = (-boundLeft + n + boundRight) * 0.5f;
            Origin = new Vector3(c.x - midBx * K, bottomW + boundBottom * K, 0f);
            ElementScale = PrefabBaseScale * K / PrefabWorldPerBoard;
            FrameTopW = c.y + h * 0.5f - h * frameTop;
            FrameBottomW = c.y + h * 0.5f - h * frameBottom;
        }

        /// <summary>World y of the shared customer frame edges.</summary>
        public float FrameTopW { get; private set; }
        public float FrameBottomW { get; private set; }

        // ------------------------------------------------------------------ build

        public void Clear()
        {
            ClearHighlights();
            var fx = FLVfxAudio.Instance;
            if (fx) foreach (var t in _leaking) fx.StopLeak(t);
            _leaking.Clear(); _leakLiquid.Clear();
            foreach (var e in elems) e.rotTween?.Kill();
            elems.Clear();
            hoses.Clear();
            if (_root) { _root.DOKill(); Destroy(_root.gameObject); }
            _root = null;
            Engine = null;
        }

        public void Build(PRPuzzleEngine engine)
        {
            Clear();
            Engine = engine;
            var data = engine.Data;
            Layout(Mathf.Max(1, data.gridSize));
            _root = new GameObject("PRBoard").transform;
            _root.SetParent(transform, false);

            BuildDecor(data);
            int topCustomers = 0;
            foreach (var d in data.elements) if (d.kind == PRKinds.Customer) topCustomers++;
            BuildCustomerFrame(topCustomers);
            foreach (var d in data.elements) elems.Add(BuildElement(d, topCustomers));
            PlacePlumber();
            CollectObstacles();
            _hoseRestPts.Clear();
            RestFallbacks = 0; Repicks = 0; _repickWhenSettled = false;
            for (int i = 0; i < data.hoses.Count; i++) hoses.Add(BuildHose(data.hoses[i], i));
            Refresh(false);
        }

        GameObject _plumber;

        void BuildDecor(PRPuzzleData data)
        {
            if (floorPrefab)
            {
                var f = Instantiate(floorPrefab, _root);
                f.name = "Floor";
                f.transform.localScale = Vector3.one * ElementScale;
                var sr = f.GetComponent<SpriteRenderer>();
                if (sr && sr.drawMode != SpriteDrawMode.Simple)
                    sr.size = new Vector2((N + boundLeft + boundRight + 0.6f) * K / ElementScale, sr.size.y);
                float half = sr && sr.sprite ? sr.size.y * 0.5f * ElementScale : 0.1f * K;
                f.transform.position = B2W(N * 0.5f, floorTopY) - new Vector3(0f, half, 0f);
            }
            _plumber = null;
            if (plumberPrefab)
            {
                _plumber = Instantiate(plumberPrefab, _root);
                _plumber.name = "Plumber";
                _plumber.transform.localScale = Vector3.one * (ElementScale * plumberScale);
                // in front of the tub's tap pipe (ref), behind the hoses (order 30+)
                foreach (var r in _plumber.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder += 12;
            }
        }

        static bool TryBounds(GameObject go, out Bounds b, System.Func<Renderer, bool> skip = null)
        {
            b = default; bool any = false;
            foreach (var r in go.GetComponentsInChildren<SpriteRenderer>(false))
            {
                if (!r.enabled || !r.sprite || (skip != null && skip(r))) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>Ref layout: the plumber stands on the floor right of the tub, in front of the tub's tap pipe (which runs
        /// right along the floor, then up), between the tub body and the riser. Shrinks to the room if needed; with no tub
        /// he stands at the default tub spot.</summary>
        void PlacePlumber()
        {
            if (!_plumber) return;
            _plumber.transform.position = Vector3.zero;
            if (!TryBounds(_plumber, out var pb)) return;
            float left = B2W(-boundLeft, 0f).x, right = B2W(1.2f, 0f).x;
            foreach (var e in elems)
            {
                if (e.d.kind != PRKinds.Tub) continue;
                if (TryBounds(e.go, out var tb, IsPipePart)) left = tb.max.x;
                // riser = the tap whose mouth is furthest right
                float rx = float.MinValue;
                foreach (var m in e.mouth) if (m) rx = Mathf.Max(rx, m.position.x);
                if (rx > float.MinValue) right = rx - 0.5f * PipeWorld;
            }
            float floorW = B2W(0f, floorTopY).y, gap = 0.35f * PipeWorld;
            float room = right - left - 2f * gap;
            if (pb.size.x > room && room > 0.15f * K)
            {
                _plumber.transform.localScale *= room / pb.size.x;
                _plumber.transform.position = Vector3.zero;
                TryBounds(_plumber, out pb);
            }
            float x = (left + right) * 0.5f - pb.center.x;
            _plumber.transform.position = new Vector3(x, floorW - pb.min.y, 0f);
        }

        // obstacles for hose rest poses (element sprite boxes, current rotation)
        readonly List<KeyValuePair<int, Bounds>> _obstacles = new List<KeyValuePair<int, Bounds>>();

        void CollectObstacles(bool skipHoses = false)
        {
            _obstacles.Clear();
            foreach (var e in elems)
                foreach (var r in e.go.GetComponentsInChildren<SpriteRenderer>(false))
                    if (r.enabled && r.sprite && !(skipHoses && UnderHose(r.transform)) && !IsVfx(r.transform)) _obstacles.Add(new KeyValuePair<int, Bounds>(e.d.id, r.bounds));
            if (_plumber)
                foreach (var r in _plumber.GetComponentsInChildren<SpriteRenderer>(false))
                    if (r.enabled && r.sprite) _obstacles.Add(new KeyValuePair<int, Bounds>(-2, r.bounds));
        }

        readonly List<Vector3> _hoseRestPts = new List<Vector3>();
        /// <summary>Hoses of the current puzzle for which no clear rest pose exists (most-room pose used).</summary>
        public int RestFallbacks { get; private set; }

        /// <summary>Approximation of the FL rope at rest: cubic from the mouth (tangent = port outward) to the plug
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
            foreach (var q in _hoseRestPts) best = Mathf.Min(best, Vector2.Distance(p, q) - 0.55f * PipeWorld);
            return best;
        }

        static float BoxDist(Bounds b, Vector2 p)
        {
            float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dy = Mathf.Max(b.min.y - p.y, 0f, p.y - b.max.y);
            if (dx == 0f && dy == 0f) return -Mathf.Min(Mathf.Min(p.x - b.min.x, b.max.x - p.x), Mathf.Min(p.y - b.min.y, b.max.y - p.y));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }


        PRElementDefinition Def(string id) => elementLibrary ? elementLibrary.Find(id) : null;
        public PRLiquidDefinition Liquid(string id) => liquidLibrary ? liquidLibrary.Find(id) : null;

        Elem BuildElement(PRElementData d, int topCustomers)
        {
            var e = new Elem { d = d };
            string pid = d.prefabId;
            if (d.kind == PRKinds.TankCorner && !string.IsNullOrEmpty(d.valvePrefabId)) pid = d.valvePrefabId;
            if (d.kind == PRKinds.CustomerMid && !string.IsNullOrEmpty(d.customerId) && Def(d.customerId)?.prefab2D) pid = d.customerId;
            var def = Def(pid);
            GameObject go;
            if (def != null && def.prefab2D) go = Instantiate(def.prefab2D, _root);
            else
            {
                Debug.LogError("[PRBoardView] no prefab for " + pid);
                go = new GameObject(pid);
                go.transform.SetParent(_root, false);
                new GameObject("RotationRoot").transform.SetParent(go.transform, false);
            }
            go.name = "E" + d.id + "_" + pid;
            e.go = go;
            e.view = go.GetComponent<PRElementView>();
            e.rotRoot = e.view && e.view.rotationRoot ? e.view.rotationRoot : go.transform.Find("RotationRoot");
            if (!e.rotRoot) e.rotRoot = go.transform;

            float scale = ElementScale;
            e.scale = scale;
            go.transform.localScale = Vector3.one * scale;
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            e.rotRoot.localRotation = Quaternion.identity;

            if (e.view)
            {
                e.view.ApplyAll();
                e.rotRoot.localRotation = Quaternion.identity;
                if (d.kind == PRKinds.TankCorner || d.kind == PRKinds.TankMid)
                {
                    var liq = Liquid(d.liquid);
                    if (liq && e.view.HasState(liq.id)) e.view.SetState(liq.id);
                    if (pid != d.prefabId) MatchValveBody(e, d.liquid);
                }
            }

            // ports -> mouths (rot 0 frame)
            int np = d.ports != null ? d.ports.Count : 0;
            e.mouth = new Transform[np];
            e.leakAnchor = new Transform[np];
            var cands = new List<Transform>();
            foreach (var t in go.GetComponentsInChildren<Transform>(false))
                if (t.name.StartsWith("PipeMouth") || t.name.StartsWith("PipeFlange")) cands.Add(t);
            Vector3 sum = Vector3.zero; int cnt = 0;
            for (int p = 0; p < np; p++)
            {
                var pd = d.ports[p];
                Vector2 dv = DirVec(pd.dir);
                Vector3 want = new Vector3(pd.dx * K, pd.dy * K, 0f);
                Transform best = null; float bd = float.MaxValue;
                foreach (var t in cands)
                {
                    if (!PRKinds.IsCustomer(d.kind) && Vector2.Dot(t.right, dv) < 0.7f) continue;   // customer inlets are re-laid by FinishCustomer
                    bool used = false;
                    for (int q = 0; q < p; q++) if (e.mouth[q] == t) used = true;
                    if (used) continue;
                    float dd = (t.position - want).sqrMagnitude;
                    if (dd < bd) { bd = dd; best = t; }
                }
                e.mouth[p] = best;
                if (best) { sum += want - best.position; cnt++; }
            }
            e.offset0 = cnt > 0 ? sum / cnt : Vector3.zero;
            e.offset0.z = 0f;
            for (int p = 0; p < np; p++)
            {
                var m = e.mouth[p];
                if (!m) continue;
                var la = new GameObject("LeakAnchor").transform;
                la.SetParent(m, false);
                var sr = m.GetComponent<SpriteRenderer>();
                float len = sr && sr.sprite ? sr.sprite.bounds.max.x : 0.4f;
                la.localPosition = new Vector3(len * 0.85f, 0f, 0f);
                la.localRotation = Quaternion.Euler(0f, 0f, -90f);   // up = mouth +X (outward)
                la.localScale = Vector3.one / FLArtScale;
                e.leakAnchor[p] = la;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (!e.knob && t.name.StartsWith("RotKnob")) e.knob = t;
                if (!e.wheel && t.name.StartsWith("ValveWheel")) e.wheel = t;
            }

            e.center = B2W(d.x, d.y);
            e.angle = -90f * PRDir.Mod4(d.rot);
            Place(e, e.angle);
            if (PRKinds.IsCustomer(d.kind)) FinishCustomer(e, topCustomers);
            else if (d.kind == PRKinds.TankMid) FrameMidTank(e);

            if (!string.IsNullOrEmpty(d.badgePrefabId) || (d.recipe != null && d.recipe.Count >= 2))
            {
                var bdef = Def(string.IsNullOrEmpty(d.badgePrefabId) ? PRIds.MixBadge : d.badgePrefabId);
                if (bdef != null && bdef.prefab2D)
                {
                    var b = Instantiate(bdef.prefab2D, go.transform);
                    b.name = "MixBadge";
                    b.transform.localScale = Vector3.one * (0.45f * bdef.prefab2D.transform.localScale.x / PrefabBaseScale); // corner tag, must not hide the name
                    b.transform.localPosition = new Vector3(0.7f, 0.52f, 0f);   // inside the customer's panel
                    e.badge = b.GetComponent<PRElementView>();
                    foreach (var r in b.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder += 12;
                }
            }
            return e;
        }

        /// <summary>The valve prefabs carry one corner-tank body (valve_lock: gas, valve_open_decoy: soap). Show the tank's
        /// real liquid: take the body sprite of tank_corner's state for that liquid.</summary>
        void MatchValveBody(Elem e, string liquid)
        {
            var tank = Def(PRIds.TankCorner);
            if (tank == null || !tank.prefab2D || string.IsNullOrEmpty(liquid)) return;
            var src = tank.prefab2D.transform.Find("RotationRoot/" + liquid + "/body_" + liquid);
            var dst = e.go.transform.Find("RotationRoot/Base/body");
            var ss = src ? src.GetComponent<SpriteRenderer>() : null;
            var ds = dst ? dst.GetComponent<SpriteRenderer>() : null;
            if (ss && ds && ds.sprite != ss.sprite) ds.sprite = ss.sprite;
        }

        // ------------------------------------------------------------------ ref layout: shared customer frame, mid frames

        static bool IsPipePart(Renderer r) => r.name.StartsWith("Pipe");

        /// <summary>World rect of the shared customer frame (outer edge): board x 0..N, screen y frameTop..frameBottom.</summary>
        public Rect FrameRect()
        {
            float x0 = B2W(-boundLeft * 0.5f, 0f).x, x1 = B2W(N + boundRight * 0.5f, 0f).x;
            return Rect.MinMaxRect(x0, FrameBottomW, x1, FrameTopW);
        }

        /// <summary>Panel i of k inside the shared frame (picture area of one customer).</summary>
        Rect PanelRect(int slot, int count)
        {
            var f = FrameRect();
            float pad = 0.07f * K, gap = 0.05f * K;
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
        void FinishCustomer(Elem e, int topCount)
        {
            var go = e.go;
            var pd = e.d.ports != null && e.d.ports.Count > 0 ? e.d.ports[0] : null;
            if (pd == null) return;
            Vector3 port = B2W(e.d.x + pd.dx, e.d.y + pd.dy);
            Vector2 dir = DirVec(pd.dir);
            Rect box;
            if (e.d.kind == PRKinds.Customer) box = PanelRect(e.d.slot, topCount);
            else
            {
                var c = B2W(e.d.x, e.d.y);
                box = Rect.MinMaxRect(c.x - 0.6f * K, c.y - 0.42f * K, c.x + 0.48f * K, port.y - 0.08f * K);
            }
            go.transform.localScale = Vector3.one * ElementScale;
            go.transform.position = Vector3.zero;
            e.rotRoot.localRotation = Quaternion.identity;
            if (!TryBounds(go, out var b, IsPipePart) || b.size.x < 1e-4f || b.size.y < 1e-4f) return;
            float s = ElementScale * Mathf.Min(box.width / b.size.x, box.height / b.size.y);
            go.transform.localScale = Vector3.one * s;
            TryBounds(go, out b, IsPipePart);
            Vector3 shift = (Vector3)(box.center - (Vector2)b.center); shift.z = 0f;
            go.transform.position += shift;
            if (e.d.kind == PRKinds.CustomerMid)
            {
                // picture right under the inlet: top edge just below the port
                TryBounds(go, out b, IsPipePart);
                go.transform.position += new Vector3(0f, box.yMax - b.max.y, 0f);
            }
            TryBounds(go, out b, IsPipePart);
            e.scale = s; e.center = go.transform.position; e.offset0 = Vector3.zero; e.angle = 0f;

            // inlet: mouth on the port + rigid stub from the picture edge, both at the common element scale
            var inlet = new GameObject("Inlet").transform;
            inlet.SetParent(e.rotRoot, false);
            inlet.localScale = Vector3.one * (ElementScale / s);
            var mouth = e.mouth.Length > 0 ? e.mouth[0] : null;
            if (mouth)
            {
                mouth.SetParent(inlet, false);
                mouth.localScale = Vector3.one;
                mouth.SetPositionAndRotation(new Vector3(port.x, port.y, mouth.position.z), Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg));
            }
            SpriteRenderer arm = null;
            foreach (var r in go.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.name.StartsWith("PipeStraight")) { if (!arm) arm = r; else r.gameObject.SetActive(false); }
            if (arm)
            {
                float edgeY = e.d.kind == PRKinds.Customer ? FrameBottomW + 0.03f * K : b.max.y - 0.03f * K;
                if (e.d.kind == PRKinds.CustomerMid) edgeY = b.max.y - 0.03f * K;
                Vector3 start = new Vector3(port.x, edgeY, arm.transform.position.z);
                Vector3 end = new Vector3(port.x, port.y, start.z);
                Vector3 v = end - start; float len = v.magnitude;
                arm.transform.SetParent(inlet, false);
                arm.transform.localScale = Vector3.one;
                if (len < 1e-3f) arm.gameObject.SetActive(false);
                else
                {
                    Vector3 u = v / len;
                    float px = arm.sprite ? arm.sprite.pivot.x / arm.sprite.rect.width : 0.5f;
                    arm.transform.SetPositionAndRotation(start + u * (len * px), Quaternion.Euler(0f, 0f, Mathf.Atan2(u.y, u.x) * Mathf.Rad2Deg));
                    if (arm.drawMode != SpriteDrawMode.Simple) arm.size = new Vector2(len / ElementScale, arm.size.y);
                }
            }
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
            foreach (var r in e.go.GetComponentsInChildren<SpriteRenderer>(true)) minOrder = Mathf.Min(minOrder, r.sortingOrder);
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
            holder.SetParent(_root, false);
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
            s_round.name = "PR_RoundRect";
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
            var q = Quaternion.Euler(0f, 0f, angle);
            e.go.transform.position = e.center + q * e.offset0;
            e.rotRoot.localRotation = q;
        }

        Hose BuildHose(PRHoseData d, int index)
        {
            var hv = new Hose { d = d, order = 30 + index * 3 };
            var anchor = elems[d.anchorElement];
            bool purple = d.preplugged || d.prefabId == PRIds.HosePreplugged;
            var prefab = purple && hosePurplePrefab ? hosePurplePrefab : hoseGreenPrefab;
            if (!prefab) { Debug.LogError("[PRBoardView] hose prefab missing"); return hv; }

            var holder = new GameObject("HoseHolder");
            holder.SetActive(false);
            holder.transform.SetParent(_root, false);
            var go = Instantiate(prefab, holder.transform);
            go.name = "Hose" + index;
            var fl = go.GetComponent<FLCorrugatedHose>();
            hv.fl = fl;

            float s = ElementScale / FLArtScale;
            Transform par = anchor.rotRoot;
            go.transform.localScale = Vector3.one * s;   // holder + board root are unscaled

            // orientation: prefab start direction is -X; make it the anchor port's outward direction (world, current rot)
            Vector2 outward = PortOutward(anchor, d.anchorPort);
            float ang = Mathf.Atan2(outward.y, outward.x) * Mathf.Rad2Deg + 180f;
            go.transform.rotation = Quaternion.Euler(0f, 0f, ang);
            go.transform.position = Vector3.zero;
            // start cap centre over the anchor mouth
            Vector3 capC = fl.startConnectorMesh ? SpriteCenter(fl.startConnectorMesh) : fl.firstPoint.position;
            Vector3 capOff = capC - go.transform.position; capOff.z = 0f;
            Vector3 anchorC = MouthCenter(anchor, d.anchorPort);
            go.transform.position = anchorC - capOff;

            bool bestOk = SearchRest(d, fl, index, out Vector3 rest, out Vector2 rdir, out var bestPts);
            if (!bestOk) RestFallbacks++;
            if (bestPts != null) for (int i = 1; i < bestPts.Count; i += 2) _hoseRestPts.Add(bestPts[i]);
            rest.z = fl.lastPoint.position.z;
            fl.lastPoint.position = rest;
            fl.lastPoint.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(rdir.y, rdir.x) * Mathf.Rad2Deg);

            fl.minOffsetFromStart = 0.18f * K;
            fl.maxDragDistance = 100f;
            fl.boundAngle = 90f;   // reach is distance only (no wall side)
            fl.feelScale = s;
            fl.sortingLayerName2D = "Default"; fl.sortingOrder2D = hv.order;
            fl.shadowSortingLayerName2D = "Default"; fl.shadowSortingOrder2D = hv.order - 1;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r is SpriteRenderer) { r.sortingLayerName = "Default"; r.sortingOrder = hv.order + 1; }
                else if (r is ParticleSystemRenderer) { r.sortingLayerName = "Default"; r.sortingOrder = hv.order + 2; }

            // parent under the anchor's RotationRoot (turns with the joint), then wake it up
            go.transform.SetParent(par, true);
            Destroy(holder);
            fl.SetSorting2D("Default", hv.order, hv.order - 1);

            hv.endT = new GameObject("HoseTarget" + index).transform;
            hv.endT.SetParent(_root, false);
            hv.end = new FLEnd { hoseVisual = hv.endT };
            CalibratePlug(hv);
            return hv;
        }

        /// <summary>
        /// Rest pose: longest / straightest stub (outward ± up to 80°) whose settled FL rope keeps clear of the other
        /// elements (_obstacles, current rotations) and of the hose points in _hoseRestPts (body ≥ 0.75 pipe, plug end ≥
        /// 0.85 pipe); if none is clear, the one with the most room. Returns whether the pose is clear.
        /// </summary>
        bool SearchRest(PRHoseData d, FLCorrugatedHose fl, int index, out Vector3 rest, out Vector2 rdir, out List<Vector3> bestPts)
        {
            var anchor = elems[d.anchorElement];
            Vector2 outward = PortOutward(anchor, d.anchorPort);
            Vector3 anchorC = MouthCenter(anchor, d.anchorPort);
            float baseLen = Mathf.Max(Mathf.Min(0.5f, d.reach * 0.5f), 0.42f) * K, restLen = baseLen;
            float sign = index % 2 == 0 ? 1f : -1f;
            rdir = Quaternion.Euler(0f, 0f, sign * restBend) * outward;
            float bestScore = float.MinValue; bool bestOk = false;
            bestPts = null;
            foreach (float len in new[] { baseLen, baseLen * 0.8f, baseLen * 0.62f, baseLen * 0.48f })
                foreach (float a in new[] { 10f, -10f, 25f, -25f, 40f, -40f, 60f, -60f, 80f, -80f })
                {
                    Vector2 dir = Quaternion.Euler(0f, 0f, sign * a) * outward;
                    Vector3 tip = anchorC + (Vector3)(dir * len);
                    // the rope's own settled spline for this pose (FL handle/cubic rules), not an approximation
                    var pts = new List<Vector3>(32);
                    fl.PredictSpline(tip, dir, pts);
                    if (pts.Count < 3) pts = RestCurve(anchorC, outward, tip, dir, len);
                    RestRoom(pts, d.anchorElement, out float body, out float end);
                    bool ok = RestOk(body, end);
                    float pw = PipeWorld;
                    float score = ok ? 1000f + len / K * 10f - Mathf.Abs(a) * 0.02f : Mathf.Min(body - 0.75f * pw, end - 0.85f * pw);
                    if (ok && !bestOk) bestScore = float.MinValue;
                    if ((ok || !bestOk) && score > bestScore) { bestScore = score; bestOk = ok; rdir = dir; restLen = len; bestPts = pts; }
                }
            rest = anchorC + (Vector3)(rdir * restLen);
            return bestOk;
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
        /// changes): plugged hoses' landed splines are occupied; a free hose whose rest still has room keeps it,
        /// any other gets a fresh rest pose (same search as at build) and eases there with the FL return tween.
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
                var hv = hoses[h]; if (!hv.fl) continue;
                if (hv.dragging) { tmp.Clear(); tmp.AddRange(hv.fl.SplineWorld); }
                else if (hv.plugE >= 0) hv.fl.PredictConnectedSpline(hv.end, tmp);
                else { free.Add(h); continue; }
                for (int i = 1; i < tmp.Count; i += 2) _hoseRestPts.Add(tmp[i]);
            }
            // keep every rest that is still clear (no needless jumps), then re-pick the others
            var bad = new List<int>();
            foreach (int h in free)
            {
                var hv = hoses[h];
                Vector3 r = hv.fl.RestWorld; Vector2 dir = hv.fl.RestRotWorld * Vector3.right;
                hv.fl.PredictSpline(r, dir, tmp);
                RestRoom(tmp, hv.d.anchorElement, out float body, out float end);
                if (RestOk(body, end)) { for (int i = 1; i < tmp.Count; i += 2) _hoseRestPts.Add(tmp[i]); }
                else bad.Add(h);
            }
            foreach (int h in bad)
            {
                var hv = hoses[h];
                SearchRest(hv.d, hv.fl, h, out Vector3 rest, out Vector2 rdir, out var pts);
                if (pts != null) for (int i = 1; i < pts.Count; i += 2) _hoseRestPts.Add(pts[i]);
                hv.fl.SetRestWorld(rest, Quaternion.Euler(0f, 0f, Mathf.Atan2(rdir.y, rdir.x) * Mathf.Rad2Deg), animate);
                Repicks++;
            }
        }

        /// <summary>Free hoses moved to a new rest pose since the puzzle was built.</summary>
        public int Repicks { get; private set; }
        bool _repickWhenSettled;

        bool RotationsSettled()
        {
            foreach (var e in elems) if (e.rotTween != null && e.rotTween.IsActive() && e.rotTween.IsPlaying()) return false;
            return true;
        }

        /// <summary>Where the plug sprite lands relative to the FLEnd target point (frame: up = target outward).</summary>
        void CalibratePlug(Hose hv)
        {
            var fl = hv.fl;
            if (!fl || !fl.movableConnectorMesh) return;
            hv.endT.position = fl.transform.position + Vector3.right * 5f;
            hv.endT.rotation = Quaternion.identity;   // up = +Y
            hv.end.position = hv.endT.position;
            fl.SnapToInstant(hv.end);
            Vector3 dc = SpriteCenter(fl.movableConnectorMesh) - hv.endT.position;
            hv.plugAlong = dc.y; hv.plugSide = dc.x;
            fl.ResetToRestInstant();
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
            foreach (var h in hoses) if (h.fl && t.IsChildOf(h.fl.transform)) return true;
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
                    if (sr.enabled && sr.sprite && !UnderHose(sr.transform) && !IsVfx(sr.transform)) list.Add(sr.bounds);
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
        /// plugged into, the plumber in front of the tub's tap pipe, the customers inside the shared frame. Leak VFX and
        /// drag highlights are ignored.
        /// </summary>
        public OverlapStats MeasureOverlaps(System.Text.StringBuilder log = null, string tag = "")
        {
            var st = new OverlapStats();
            float tol = 0.03f * PipeWorld, hoseHalf = PRHoseClash.HoseR * K;
            // owners: 0..E-1 elements, E = plumber, E+1 = shared frame
            int E = elems.Count;
            var parts = new List<KeyValuePair<int, Obb>>();
            var tubPipe = new HashSet<int>();   // indices in parts: tub tap pipes (plumber stands in front of them)
            for (int i = 0; i < E; i++)
                foreach (var sr in elems[i].go.GetComponentsInChildren<SpriteRenderer>(false))
                    if (!UnderHose(sr.transform) && !IsVfx(sr.transform) && !UnderHighlight(sr.transform) && TryObb(sr, out var o))
                    {
                        if (elems[i].d.kind == PRKinds.Tub && IsPipePart(sr)) tubPipe.Add(parts.Count);
                        parts.Add(new KeyValuePair<int, Obb>(i, o));
                    }
            if (_plumber)
                foreach (var sr in _plumber.GetComponentsInChildren<SpriteRenderer>(false))
                    if (TryObb(sr, out var o)) parts.Add(new KeyValuePair<int, Obb>(E, o));
            var frame = _root ? _root.Find("CustomerFrame") : null;
            if (frame)
                foreach (var sr in frame.GetComponentsInChildren<SpriteRenderer>(false))
                    if (sr.name != "Shadow" && TryObb(sr, out var o)) parts.Add(new KeyValuePair<int, Obb>(E + 1, o));
            string Who(int k) => k == E ? "plumber" : k == E + 1 ? "frame" : "e" + elems[k].d.id + ":" + elems[k].d.prefabId;
            bool Exempt(int a, int b, int ia, int ib)
            {
                if (a == b) return true;
                int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                if (hi == E && (tubPipe.Contains(ia) || tubPipe.Contains(ib))) return true;       // plumber in front of the tap pipe
                if (hi == E + 1 && lo < E && elems[lo].d.kind == PRKinds.Customer) return true;  // customer panel in the frame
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
                var fl = hoses[h].fl; if (!fl) continue;
                foreach (var sr in fl.GetComponentsInChildren<SpriteRenderer>(false)) if (!IsVfx(sr.transform) && TryObb(sr, out var o)) hp[h].Add(o);
                Vector3 behind = fl.lastPoint.position - fl.lastDirection.position;
                fl.PredictSpline(fl.lastPoint.position, behind, body[h]);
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
            // the plumber stands in front of the tub's tap pipe on purpose (ref): plumber vs tub = body only
            List<Bounds> tubBody = null;
            foreach (var e in elems)
                if (e.d.kind == PRKinds.Tub)
                {
                    tubBody = new List<Bounds>();
                    foreach (var sr in e.go.GetComponentsInChildren<SpriteRenderer>(false))
                        if (sr.enabled && sr.sprite && !IsPipePart(sr) && !IsVfx(sr.transform) && !UnderHose(sr.transform)) tubBody.Add(sr.bounds);
                }
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    float g = float.MaxValue;
                    var A = boxes[i].Value; var B = boxes[j].Value;
                    if (tubBody != null && boxes[j].Key == "plumber" && boxes[i].Key.Contains(":tub_")) A = tubBody;
                    // top-floor customers are panels of ONE shared frame (ref): no gap between them to check
                    if (i < elems.Count && j < elems.Count && elems[i].d.kind == PRKinds.Customer && elems[j].d.kind == PRKinds.Customer) continue;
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
                if (!hv.fl || hv.plugE >= 0) continue;
                float g = float.MaxValue; string who = "";
                var sp = hv.fl.SplineWorld;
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
                        if (!ov.fl || ov.plugE >= 0) continue;
                        var sq = ov.fl.SplineWorld;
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
            return DirVec(PRDir.Rotate(e.d.ports[p].dir, PRDir.Mod4(Mathf.RoundToInt(-e.angle / 90f))));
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
        public static Vector3 SpriteCenter(Renderer r)
        {
            var sr = r as SpriteRenderer;
            if (!sr || !sr.sprite) return r ? r.transform.position : Vector3.zero;
            var c = sr.drawMode == SpriteDrawMode.Simple ? sr.sprite.bounds.center : Vector3.zero;
            var w = sr.transform.TransformPoint(c); w.z = 0f; return w;
        }

        public Vector3 PlugPoint(int e, int p) => MouthCenter(elems[e], p) + (Vector3)(PortOutward(elems[e], p) * plugInset * K);

        public Vector3 EyeWorld(int h)
        {
            var hv = hoses[h];
            if (hv.fl && hv.fl.movableConnectorMesh) { var c = SpriteCenter(hv.fl.movableConnectorMesh); c.z = 0f; return c; }
            return hv.fl ? hv.fl.lastPoint.position : Vector3.zero;
        }

        public Vector3 AnchorWorld(int h) => MouthCenter(elems[hoses[h].d.anchorElement], hoses[h].d.anchorPort);

        void AimEnd(Hose hv, int e, int p)
        {
            Vector2 up = PortOutward(elems[e], p);
            Vector2 side = new Vector2(up.y, -up.x);
            Vector3 D = PlugPoint(e, p);
            Vector3 T = D - (Vector3)(up * hv.plugAlong) - (Vector3)(side * hv.plugSide);
            T.z = 0f;
            hv.endT.position = T;
            hv.endT.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(up.y, up.x) * Mathf.Rad2Deg - 90f);
            hv.end.position = T;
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
                if (d.kind == PRKinds.TankCorner && !string.IsNullOrEmpty(d.valve))
                {
                    bool open = st.valveOpen[d.id];
                    if (d.valve == PRIds.ValveDecoy) v.SetState(open ? "open_leaking" : "locked");
                    else v.SetState(open ? "open" : "locked");
                }
            }
            // hoses
            bool plugsChanged = false;
            for (int h = 0; h < hoses.Count; h++)
            {
                var hv = hoses[h];
                if (!hv.fl || hv.dragging) continue;
                int ee = st.eyeElement[h], ep = st.eyePort[h];
                if (ee >= 0)
                {
                    if (hv.plugE != ee || hv.plugP != ep)
                    {
                        AimEnd(hv, ee, ep);
                        plugsChanged = true;
                        if (animate)
                        {
                            // FLLevelSegment.Connect: snap-start (drag loop off), FL connection tween, connect FX + pop on land
                            var fx = FLVfxAudio.Instance;
                            if (fx) fx.PlayHoseSnapStart();
                            var hh = hv; int te = ee, tp = ep;
                            hv.fl.SnapTo(hv.end, () => OnHoseLanded(hh, te, tp));
                            _busyUntil = Mathf.Max(_busyUntil, Time.time + 0.6f);
                        }
                        else hv.fl.SnapToInstant(hv.end);
                        hv.plugE = ee; hv.plugP = ep;
                    }
                }
                else if (hv.plugE != -1)
                {
                    plugsChanged = true;
                    if (animate)
                    {
                        // plugged before and not dragged: a rotation / undo popped it out (FL HoseKicked feedback)
                        if (hv.plugE >= 0) OnHosePopped(hv);
                        hv.fl.ReturnToRest(); _busyUntil = Mathf.Max(_busyUntil, Time.time + 0.4f);
                    }
                    else hv.fl.ResetToRestInstant();
                    hv.plugE = -1; hv.plugP = -1;
                }
            }
            // free hoses re-posed for the new board (after the rotation tweens land, or right away)
            if (_repickWhenSettled) { } else if (plugsChanged || !animate) RepickRests(animate);
            UpdateMouths(st);
            // liquid front (FL WaterFlowController): joints, customers and leaks follow it; instant on build / undo
            if (!animate) StepFlow(1e4f);
        }

        // ------------------------------------------------------------------ feel (FL hose feedback)

        /// <summary>FLLevelSegment.Connect OnComplete: VFX_PipeConnect_Water when either end pours (our leak at the eye or
        /// at the target port), VFX_PipeConnect_Empty otherwise, plus the pop sound; both blinks stop.</summary>
        void OnHoseLanded(Hose hv, int e, int p)
        {
            var fx = FLVfxAudio.Instance;
            if (!fx || !hv.fl) return;
            bool pouring = (hv.fl.movableConnector && _leaking.Contains(hv.fl.movableConnector))
                           || (e < elems.Count && p < elems[e].leakAnchor.Length && elems[e].leakAnchor[p] && _leaking.Contains(elems[e].leakAnchor[p]));
            var mc = hv.fl.movableConnector;
            Transform root = mc && mc.childCount > 0 ? mc.GetChild(0) : mc;
            fx.PlayHoseConnect(root, pouring);
            ConnectedCount++;
        }

        /// <summary>Puzzle cleared: every customer bubbles and bounces once more (with the FL segment win + confetti).</summary>
        public void PlayClearBurst()
        {
            var fx = FLVfxAudio.Instance;
            foreach (var e in elems)
            {
                if (!PRKinds.IsCustomer(e.d.kind)) continue;
                if (fx) fx.PlayFinalBubbles(e.mouth.Length > 0 && e.mouth[0] ? MouthCenter(e, 0) : e.center);
                if (e.view)
                {
                    var t = e.view.transform;
                    t.DOKill(true);
                    t.DOPunchScale(new Vector3(0f, 0.18f * t.localScale.y, 0f), 0.5f, 5, 0.5f).SetLink(t.gameObject);
                }
            }
        }

        /// <summary>Joint tap: the knob presses in and springs back (FLConnectorBlink-style OutCubic/InCubic) with the FL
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
            var fx = FLVfxAudio.Instance;
            if (fx) fx.OneShot(fx.valveClick, fx.valveVolume * 0.8f);
        }

        /// <summary>Valve toggle: the wheel turns a quarter (open = counter-clockwise) while FLVfxAudio.PlayValve plays
        /// red_valve + VFX_Valve_Connection (called by the controller).</summary>
        public void PlayValveTurn(int e, bool open)
        {
            if (e < 0 || e >= elems.Count) return;
            var w = elems[e].wheel;
            if (!w) return;
            w.DOKill(true);
            w.DOLocalRotate(new Vector3(0f, 0f, open ? 90f : -90f), 0.3f, RotateMode.LocalAxisAdd).SetEase(Ease.OutBack).SetLink(w.gameObject);
        }

        /// <summary>A plugged hose knocked out by a rotation: FL HoseToHoseCollisionHandler sound (gofra_collision).</summary>
        void OnHosePopped(Hose hv)
        {
            var fx = FLVfxAudio.Instance;
            if (fx) fx.PlayHoseCollision();
            PoppedCount++;
        }

        /// <summary>Feedback counters (feel verification).</summary>
        public int ConnectedCount { get; private set; }
        public int PoppedCount { get; private set; }

        // ------------------------------------------------------------------ liquid front (FL WaterFlowController port)
        // RECOVERED FL rules (FLLevelSegment.UpdateFlow): sources are full; a reached pipe fills over Length / WaterSpeed
        // (linear); a full pipe passes the rest of the frame budget on to its outlets; a pipe no longer reached drains over
        // the same duration. Here the pipes are the hoses (elements are short and count as instant): an element is reached
        // when it is an active source or when a hose leading into it is full. Joints, customers and leaks follow the front.

        bool[] _eReached = new bool[0], _eShown = new bool[0], _hReached = new bool[0];
        readonly Queue<(int e, float budget)> _flowQ = new Queue<(int, float)>();

        float FlowDuration(Hose hv)
        {
            // FLPipe.FillDuration = FlowLength / WaterSpeed; FlowLength is mesh-local (FL units), so the PR hose scale
            // cancels out and a PR hose fills exactly like an FL hose of the same drawn shape
            float len = hv.fl ? hv.fl.FlowLength : 1f;
            return Mathf.Max(0.12f, len / FLConstants.WaterSpeed);
        }

        /// <summary>The front has settled: every wet hose full, every dry one empty, every wet element shown.</summary>
        public bool FlowSettled
        {
            get
            {
                if (Engine == null) return true;
                var flow = Engine.Flow;
                for (int h = 0; h < hoses.Count; h++)
                {
                    bool wet = flow.hoseLiquid != null && h < flow.hoseLiquid.Length && flow.hoseLiquid[h] != 0;
                    if (wet && _hReached.Length > h && _hReached[h] && hoses[h].fill < 1f) return false;
                    if (!wet && hoses[h].fill > 0f) return false;
                }
                for (int e = 0; e < elems.Count && e < _eReached.Length; e++)
                    if (flow.elementLiquid != null && flow.elementLiquid[e] != 0 && !_eReached[e]
                        && Engine.Board.SourceActive(e, Engine.State)) return false;
                return true;
            }
        }

        void StepFlow(float dt)
        {
            if (Engine == null) return;
            var st = Engine.State; var flow = Engine.Flow; var b = Engine.Board;
            int n = elems.Count, H = hoses.Count;
            if (_eReached.Length != n) { _eReached = new bool[n]; _eShown = new bool[n]; for (int i = 0; i < n; i++) _eShown[i] = true; }
            if (_hReached.Length != H) _hReached = new bool[H];
            System.Array.Clear(_eReached, 0, n); System.Array.Clear(_hReached, 0, H);
            _flowQ.Clear();
            for (int e = 0; e < n; e++)
                if (b.SourceActive(e, st) && flow.elementLiquid[e] != 0) { _eReached[e] = true; _flowQ.Enqueue((e, dt)); }
            var fx = FLVfxAudio.Instance;
            while (_flowQ.Count > 0)
            {
                var (e, budget) = _flowQ.Dequeue();
                for (int h = 0; h < H; h++)
                {
                    if (_hReached[h] || flow.hoseLiquid[h] == 0) continue;
                    var hv = hoses[h];
                    int a = hv.d.anchorElement, eye = st.eyeElement[h];
                    if (a != e && eye != e) continue;
                    bool fromAnchor = a == e;
                    int other = fromAnchor ? eye : a;
                    _hReached[h] = true;
                    string lid = PRIds.LiquidOfBit(flow.hoseLiquid[h] & -flow.hoseLiquid[h]);
                    LiquidColors(lid, out hv.core, out hv.border);
                    var hl = Liquid(lid); hv.flowMat = hl ? hl.flowMaterial : null;
                    // FillPipe: a new input restarts the fill from that end; a fill resuming over a drain keeps its level
                    if (hv.inputElem != e) { hv.inputElem = e; hv.reverse = !fromAnchor; hv.fill = 0f; }
                    if (!hv.filling) { hv.filling = true; hv.draining = false; if (hv.fl) hv.fl.OnFillStart(hv.reverse); }
                    if (hv.fill < 1f)
                    {
                        hv.fill += budget / FlowDuration(hv);
                        if (hv.fill < 1f) continue;
                        float rest = (hv.fill - 1f) * FlowDuration(hv);
                        hv.fill = 1f;
                        if (fx && dt < 1f) fx.PlayPipeFilled();   // RECOVERED tube_full_up_01..05 per filled pipe
                        if (other >= 0 && !_eReached[other]) { _eReached[other] = true; _flowQ.Enqueue((other, rest)); }
                    }
                    else if (other >= 0 && !_eReached[other]) { _eReached[other] = true; _flowQ.Enqueue((other, budget)); }
                }
            }
            bool anyFlow = false;
            for (int h = 0; h < H; h++)
            {
                var hv = hoses[h];
                if (_hReached[h]) { anyFlow = true; continue; }
                hv.filling = false;
                if (hv.fill <= 0f) { hv.inputElem = -1; continue; }
                if (!hv.draining) { hv.draining = true; if (hv.fl) hv.fl.OnDrainStart(); }
                hv.fill = Mathf.Max(0f, hv.fill - dt / FlowDuration(hv));
                if (hv.fill <= 0f) { hv.inputElem = -1; hv.draining = false; }
            }
            if (fx && dt < 1f) { if (anyFlow) fx.StartWaterLoop(); else fx.StopWaterLoop(); }
            ApplyFlowView(flow, dt < 1f);
        }

        /// <summary>Joints fill, customers turn happy, leaks start only where the front has arrived.</summary>
        void ApplyFlowView(PRFlowResult flow, bool live)
        {
            var fx = FLVfxAudio.Instance;
            for (int i = 0; i < elems.Count; i++)
            {
                var e = elems[i]; var d = e.d; var v = e.view;
                bool reached = _eReached[i];
                if (PRKinds.IsCustomer(d.kind))
                {
                    bool fed = reached && flow.fedCustomers.Contains(d.id);
                    bool was = v && v.CurrentState == "happy";
                    if (v) v.SetState(fed ? "happy" : "waiting");
                    if (e.badge) e.badge.SetState(fed ? "done" : "waiting_one");
                    if (fed && !was && live) PlayCustomerHappy(e);
                }
                else if (d.kind == PRKinds.Joint && v)
                {
                    int m = reached && flow.elementLiquid != null && d.id < flow.elementLiquid.Length ? flow.elementLiquid[d.id] : 0;
                    if (m != 0)
                    {
                        var liq = Liquid(PRIds.LiquidOfBit(m & -m));
                        if (liq) { v.liquid = liq; ApplyTint(v, liq); }
                        v.SetState("filled");
                    }
                    else v.SetState("empty");
                }
            }
            UpdateLeaks(flow);
        }

        /// <summary>Customer served when the front reaches it: FL final bubbles at the customer + a happy punch.</summary>
        void PlayCustomerHappy(Elem e)
        {
            var fx = FLVfxAudio.Instance;
            Vector3 at = e.center;
            if (e.mouth.Length > 0 && e.mouth[0]) at = MouthCenter(e, 0);
            if (fx) fx.PlayFinalBubbles(at);
            if (e.view)
            {
                var t = e.view.transform;
                t.DOKill(true);
                t.DOPunchScale(new Vector3(0f, 0.12f * t.localScale.y, 0f), 0.45f, 6, 0.6f).SetLink(t.gameObject);   // vertical: never into the neighbour panel
            }
            HappyCount++;
        }

        public int HappyCount { get; private set; }

        /// <summary>A port with a hose on it shows the hose's own clamp (anchor) or plug (plugged) instead of the o_1 mouth
        /// cap, so the two never draw on top of each other.</summary>
        void UpdateMouths(PRBoardState st)
        {
            foreach (var e in elems)
                for (int p = 0; p < e.mouth.Length; p++)
                {
                    var m = e.mouth[p]; if (!m) continue;
                    var sr = m.GetComponent<SpriteRenderer>(); if (!sr) continue;
                    bool covered = false;
                    for (int h = 0; h < hoses.Count && !covered; h++)
                    {
                        var hd = hoses[h].d;
                        if (hd.anchorElement == e.d.id && hd.anchorPort == p) covered = true;
                        else if (st.eyeElement[h] == e.d.id && st.eyePort[h] == p && !hoses[h].dragging) covered = true;
                    }
                    sr.enabled = !covered;
                }
        }

        void ApplyTint(PRElementView v, PRLiquidDefinition liq)
        {
            if (v.liquidTinted == null) return;
            foreach (var sr in v.liquidTinted) PRElementView.Paint(sr, liq);
        }

        void LiquidColors(string id, out Color core, out Color border)
        {
            var liq = Liquid(id);
            if (liq && liq.legacyLiquidType == (int)LiquidType.Water) { FLLiquidColors.Get(LiquidType.Water, out border, out core); return; }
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

        void UpdateLeaks(PRFlowResult flow)
        {
            var fx = FLVfxAudio.Instance;
            _leakNow.Clear(); _leakLiquidNow.Clear();
            foreach (var lk in flow.leaks)
            {
                Transform t = null;
                if (lk.hose >= 0)
                {
                    var hv = hoses[lk.hose];
                    // the open eye pours once the front has run the whole hose (FL: full pipe with an open outlet)
                    if (hv.fl && hv.fl.movableConnector && hv.fill >= 1f && !hv.reverse) t = hv.fl.movableConnector;
                }
                else if (lk.element >= 0 && lk.element < elems.Count && lk.element < _eReached.Length && _eReached[lk.element])
                {
                    var e = elems[lk.element];
                    if (lk.port >= 0 && lk.port < e.leakAnchor.Length && e.leakAnchor[lk.port]) t = e.leakAnchor[lk.port];
                }
                if (!t) continue;
                _leakNow.Add(t);
                _leakLiquidNow[t] = lk.liquidMask != 0 ? PRIds.LiquidOfBit(lk.liquidMask & -lk.liquidMask) : PRIds.Water;
            }
            // a leak whose liquid changed restarts with the new liquid's prefab
            var gone = new List<Transform>();
            foreach (var t in _leaking)
                if (!_leakNow.Contains(t) || (_leakLiquid.TryGetValue(t, out var was) && was != _leakLiquidNow[t])) gone.Add(t);
            foreach (var t in gone) { _leaking.Remove(t); _leakLiquid.Remove(t); if (fx) fx.StopLeak(t); }
            foreach (var t in _leakNow)
                if (_leaking.Add(t))
                {
                    string lid = _leakLiquidNow[t];
                    _leakLiquid[t] = lid;
                    if (!fx) continue;
                    bool hose = t.GetComponentInParent<FLCorrugatedHose>();
                    fx.StartLeakFx(t, LeakPrefab(lid), hose);
                }
        }

        public int LeakingCount => _leaking.Count;

        void Update()
        {
            if (_repickWhenSettled && RotationsSettled()) { _repickWhenSettled = false; RepickRests(true); }
            if (Engine != null) StepFlow(Time.deltaTime);
            foreach (var hv in hoses)
            {
                if (!hv.fl) continue;
                hv.fl.externalLiquid = hv.fill > 0f;
                hv.fl.externalFill = hv.fill;
                hv.fl.externalReverse = hv.reverse;
                hv.fl.externalCore = hv.core;
                hv.fl.externalBorder = hv.border;
                hv.fl.externalFlowMaterial = hv.flowMat;
            }
        }

        // ------------------------------------------------------------------ input helpers

        public int PickHoseEye(Vector3 world, float radius)
        {
            int best = -1; float bd = radius * radius;
            for (int h = 0; h < hoses.Count; h++)
            {
                if (!hoses[h].fl) continue;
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
                if (e.d.kind != PRKinds.Joint || !e.d.rotatable) continue;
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
                if (e.d.kind != PRKinds.TankCorner || string.IsNullOrEmpty(e.d.valve)) continue;
                Vector3 p = e.wheel ? e.wheel.position : B2W(e.d.valveX, e.d.valveY);
                float d = ((Vector2)(p - world)).magnitude;
                if (d <= radius && d < bd) { bd = d; best = e.d.id; }
            }
            return best;
        }

        public Vector3 KnobWorld(int e) => elems[e].knob ? elems[e].knob.position : elems[e].center;
        public Vector3 ValveWorld(int e) => elems[e].wheel ? elems[e].wheel.position : B2W(elems[e].d.valveX, elems[e].d.valveY);

        public void BeginDrag(int h)
        {
            var hv = hoses[h];
            hv.dragging = true;
            hv.plugE = -2; hv.plugP = -2;   // unknown: the next Refresh re-snaps / returns
            hv.fl.dragging = true;
            hv.hasGoal = false; hv.nearE = -1; hv.nearP = -1;
            hv.fl.SetSorting2D("Default", 90, 89);
            foreach (var r in hv.fl.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder = 91;
            ShowHighlights(h);
        }

        /// <summary>
        /// Finger moved while dragging (FL HoseMovementHandler.TryDrag): the plug target is the finger lifted by
        /// FLConstants.HoseMovementOffset (FL units, x the hose scale) so the plug stays visible above the finger, limited
        /// to the hose reach around its anchor; the end follows it in FixedUpdate (FingerFollowCoeff per fixed step).
        /// </summary>
        public void DragTo(int h, Vector3 world)
        {
            var hv = hoses[h];
            Vector3 a = AnchorWorld(h);
            Vector3 lift = (Vector3)FLConstants.HoseMovementOffset * (hv.fl ? hv.fl.feelScale : 1f);
            Vector3 v = world + lift - a; v.z = 0f;
            float max = (hv.d.reach + 0.15f) * K;
            if (v.magnitude > max) v = v.normalized * max;
            hv.dragGoal = a + v;     // where the plug centre should go
            hv.hasGoal = true;
            UpdateNearestBlink(h);
        }

        /// <summary>Test driver: put the dragged plug exactly on the goal (no follow lag).</summary>
        public void SettleDrag(int h)
        {
            var hv = hoses[h];
            if (!hv.hasGoal || !hv.fl) return;
            Vector3 eye = EyeWorld(h), lp = hv.fl.lastPoint.position;
            Vector3 t = hv.dragGoal + (lp - eye); t.z = lp.z;
            hv.fl.SetFree(t);
        }

        /// <summary>RECOVERED HoseMovementHandler.FixedUpdate: pos += (target - pos) * 0.22 per fixed step.</summary>
        void FixedUpdate()
        {
            foreach (var hv in hoses)
            {
                if (!hv.dragging || !hv.hasGoal || !hv.fl) continue;
                Vector3 eye = hv.fl.movableConnectorMesh ? SpriteCenter(hv.fl.movableConnectorMesh) : hv.fl.lastPoint.position;
                Vector3 lp = hv.fl.lastPoint.position;
                Vector3 t = hv.dragGoal + (lp - eye); t.z = lp.z;
                if (((Vector2)(t - lp)).sqrMagnitude < Mathf.Epsilon) continue;
                hv.fl.SetFree(lp + (t - lp) * FLConstants.FingerFollowCoeff);
            }
        }

        // ---- FL connector blink (HoseConnector.FixedUpdate): the nearest free valid port within reach pulses with the
        // star sparkle, and the dragged plug pulses while it has one
        FLConnectorBlink MouthBlink(int e, int p)
        {
            if (e < 0 || e >= elems.Count || p < 0 || p >= elems[e].mouth.Length || !elems[e].mouth[p]) return null;
            var r = elems[e].mouth[p].GetComponent<SpriteRenderer>();
            var fx = FLVfxAudio.Instance;
            return r ? FLConnectorBlink.On(r, fx ? fx.connectorStar : null) : null;
        }

        FLConnectorBlink PlugBlink(Hose hv)
        {
            var fx = FLVfxAudio.Instance;
            return hv.fl && hv.fl.movableConnectorMesh ? FLConnectorBlink.On(hv.fl.movableConnectorMesh, fx ? fx.connectorStar : null) : null;
        }

        void UpdateNearestBlink(int h)
        {
            var hv = hoses[h];
            if (Engine == null) return;
            Vector3 eye = EyeWorld(h), a = AnchorWorld(h);
            float reach = (hv.d.reach + 0.15f) * K, bd = float.MaxValue;
            int be = -1, bp = -1;
            foreach (var t in Engine.GetPlugTargets(h))
            {
                Vector3 c = PlugPoint(t.element, t.port);
                if (((Vector2)(c - a)).magnitude > reach) continue;
                float d = ((Vector2)(c - eye)).magnitude;
                if (d < bd) { bd = d; be = t.element; bp = t.port; }
            }
            if (be != hv.nearE || bp != hv.nearP)
            {
                var ob = MouthBlink(hv.nearE, hv.nearP); if (ob) ob.StopBlink();
                var nb = MouthBlink(be, bp); if (nb) nb.StartBlink();
                hv.nearE = be; hv.nearP = bp;
            }
            var own = PlugBlink(hv);
            if (own) { if (be >= 0) { if (!own.IsBlinking) own.StartBlink(); } else own.StopBlink(); }
        }

        void StopNearestBlink(Hose hv)
        {
            var ob = MouthBlink(hv.nearE, hv.nearP); if (ob) ob.StopBlink();
            hv.nearE = -1; hv.nearP = -1;
            var own = PlugBlink(hv); if (own) own.StopBlink();
        }

        /// <summary>Snap target for the dragged eye: nearest valid port whose plug point is within radius of eye or finger.</summary>
        public bool FindSnap(int h, Vector3 finger, float radius, out int e, out int p)
        {
            e = -1; p = -1;
            if (Engine == null) return false;
            Vector3 eye = EyeWorld(h);
            // the lifted target the plug is heading for counts like the plug itself (the end may still be catching up)
            Vector3 goal = hoses[h].hasGoal ? hoses[h].dragGoal : eye;
            float bd = radius;
            foreach (var t in Engine.GetPlugTargets(h))
            {
                Vector3 c = PlugPoint(t.element, t.port);
                float d = Mathf.Min(Mathf.Min(((Vector2)(c - eye)).magnitude, ((Vector2)(c - finger)).magnitude), ((Vector2)(c - goal)).magnitude);
                if (d <= bd) { bd = d; e = t.element; p = t.port; }
            }
            // its current port (engine lists only free ports)
            int ce = Engine.State.eyeElement[h], cp = Engine.State.eyePort[h];
            if (ce >= 0)
            {
                Vector3 c = PlugPoint(ce, cp);
                float d = Mathf.Min(Mathf.Min(((Vector2)(c - eye)).magnitude, ((Vector2)(c - finger)).magnitude), ((Vector2)(c - goal)).magnitude);
                if (d <= bd) { e = ce; p = cp; }
            }
            return e >= 0;
        }

        public void EndDrag(int h)
        {
            var hv = hoses[h];
            hv.hasGoal = false;
            StopNearestBlink(hv);
            hv.dragging = false;
            hv.fl.dragging = false;
            hv.fl.SetSorting2D("Default", hv.order, hv.order - 1);
            foreach (var r in hv.fl.GetComponentsInChildren<SpriteRenderer>(true)) r.sortingOrder = hv.order + 1;
            ClearHighlights();
        }

        void ShowHighlights(int h)
        {
            ClearHighlights();
            if (!socketHighlightPrefab || Engine == null) return;
            foreach (var t in Engine.GetPlugTargets(h))
            {
                var e = elems[t.element];
                var m = t.port < e.mouth.Length ? e.mouth[t.port] : null;
                if (!m) continue;
                var g = Instantiate(socketHighlightPrefab, m);
                g.name = "SocketGlow";
                g.transform.localPosition = Vector3.zero;
                g.transform.localRotation = Quaternion.identity;
                g.transform.localScale = Vector3.one;
                var sr = g.GetComponent<SpriteRenderer>();
                var msr = m.GetComponent<SpriteRenderer>();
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

        public void PlayOops(int element, float duration, GameObject oopsFxPrefab)
        {
            if (_root) _root.DOShakePosition(0.45f, 0.25f * K * 0.4f, 18).SetLink(_root.gameObject);
            Vector3 at = Origin + new Vector3(N * 0.5f * K, N * 0.5f * K, 0f);
            if (element >= 0 && element < elems.Count)
            {
                var e = elems[element];
                at = e.center;
                foreach (var sr in e.go.GetComponentsInChildren<SpriteRenderer>())
                {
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
