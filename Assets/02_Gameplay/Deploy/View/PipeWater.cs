using System.Collections.Generic;
using UnityEngine;

namespace WaterFlow
{
    /// <summary>
    /// Liquid inside the rigid pipes of one element: every pipe sprite gets a "fill" sprite, and the liquid runs along the
    /// pipe axis (round the elbows) from the inlet to the outlets, with a front that advances like in the hoses.
    /// Uses the *_fill renderers of the prefab when it has them, otherwise adds them (tub / tank taps, customer inlets, ...).
    /// </summary>
    public class PipeWater
    {
        class Piece
        {
            public SpriteRenderer sr;
            public Vector2[] ends;      // arm ends, renderer-local (the pivot is the crossing of the pipe axes)
            public float start;         // distance of the piece's inlet from the element's inlet (world units)
            public int inlet;
            public bool placed;
        }

        /// <summary>Half width of the liquid in the pipe art (sprite units): the inside of the glass walls.</summary>
        const float HalfWidth = 16f / 140f;
        /// <summary>Centre-line radius of the elbow art (sprite units).</summary>
        const float ElbowRadius = 0.2f;
        static readonly int ModeId = Shader.PropertyToID("_PathMode"), CornerId = Shader.PropertyToID("_PathCorner"),
            DirId = Shader.PropertyToID("_PathDir"), ParamsId = Shader.PropertyToID("_PathParams"), CutId = Shader.PropertyToID("_PathCut"),
            TailId = Shader.PropertyToID("_PathTail");

        readonly List<Piece> _pieces = new List<Piece>();
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        readonly List<(Vector2 at, float s)> _open = new List<(Vector2, float)>();

        public bool Any => _pieces.Count > 0;
        /// <summary>Length of the longest way through the element (world units), valid after <see cref="Show"/>.</summary>
        public float Length { get; private set; } = 1f;

        /// <param name="mine">Set for an element with several pipes: only these pipe sprites, and the liquid art of the prefab's
        /// own states is left alone.</param>
        public PipeWater(GameObject root, Sprite[] fills, System.Predicate<SpriteRenderer> mine = null)
        {
            var all = root.GetComponentsInChildren<SpriteRenderer>(true);
            all = System.Array.FindAll(all, r => !PipeShadow.Is(r));   // the shadows are a copy of the pipe art, not a pipe
            if (mine != null) all = System.Array.FindAll(all, r => r.gameObject.activeInHierarchy && mine(r));
            else foreach (var sr in all) if (sr.sprite && sr.sprite.name.EndsWith("_fill")) Add(sr);
            if (Any) return;
            foreach (var sr in all)
            {
                if (!sr.sprite) continue;
                Sprite fill = null;
                foreach (var f in fills) if (f && f.name == sr.sprite.name + "_fill") fill = f;
                if (!fill) continue;
                var go = new GameObject(sr.name + "_Water");
                go.transform.SetParent(sr.transform, false);
                var w = go.AddComponent<SpriteRenderer>();
                w.sprite = CutLike(fill, sr.sprite);
                w.drawMode = sr.drawMode;
                if (sr.drawMode != SpriteDrawMode.Simple) w.size = sr.size;
                w.sortingLayerID = sr.sortingLayerID;
                w.sortingOrder = sr.sortingOrder + 1;
                Add(w);
            }
        }

        void Add(SpriteRenderer sr)
        {
            var b = sr.sprite.bounds;
            var piece = new Piece { sr = sr };
            string n = sr.sprite.name;
            if (n.StartsWith("pipe_straight"))
            {
                float half = (sr.drawMode == SpriteDrawMode.Simple ? b.size.x : sr.size.x) * 0.5f;
                piece.ends = new[] { new Vector2(-half, 0f), new Vector2(half, 0f) };
            }
            else if (n.StartsWith("pipe_elbow")) piece.ends = new[] { new Vector2(b.min.x, 0f), new Vector2(0f, b.min.y) };
            else if (n.StartsWith("joint_tee")) piece.ends = new[] { new Vector2(b.min.x, 0f), new Vector2(b.max.x, 0f), new Vector2(0f, b.min.y) };
            else if (n.StartsWith("joint_cross")) piece.ends = new[] { new Vector2(b.min.x, 0f), new Vector2(b.max.x, 0f), new Vector2(0f, b.min.y), new Vector2(0f, b.max.y) };
            else return;
            _pieces.Add(piece);
            sr.enabled = false;
        }

        /// <summary>Draw the liquid entering at world point <paramref name="inlet"/>, filled up to <paramref name="fill"/> (0..1).</summary>
        /// <param name="shut">World directions of the arms behind a closed valve: the liquid stops at the valve.</param>
        /// <param name="tail">Draining: empty again from the inlet up to here (0..1).</param>
        public void Show(LiquidDefinition liquid, Vector2 inlet, float fill, List<Vector2> shut = null, float tail = 0f)
        {
            if (!Any) return;
            Route(inlet);
            foreach (var p in _pieces)
            {
                p.sr.enabled = fill > 0f && liquid;
                if (!p.sr.enabled) continue;
                ElementView.Paint(p.sr, liquid);
                var t = p.sr.transform;
                Vector2 corner = t.position;
                Vector2 a = ((Vector2)t.TransformPoint(p.ends[p.inlet]) - corner).normalized;
                Vector2 b = -a;
                float mode = 1f, radius = 0f;
                if (p.ends.Length == 2)
                {
                    b = ((Vector2)t.TransformPoint(p.ends[1 - p.inlet]) - corner).normalized;
                    if (Vector2.Dot(a, b) > -0.5f) { mode = 2f; radius = ElbowRadius * Mathf.Abs(t.lossyScale.x); }
                }
                else mode = 3f;
                p.sr.GetPropertyBlock(_mpb);
                _mpb.SetFloat(ModeId, mode);
                _mpb.SetVector(CutId, shut == null || shut.Count == 0 ? Vector4.zero : Cut(p, corner, shut));
                _mpb.SetVector(CornerId, corner);
                _mpb.SetVector(DirId, new Vector4(a.x, a.y, b.x, b.y));
                // distance at the corner, elbow radius, visible up to, half width
                float toCorner = p.start + Vector2.Distance(t.TransformPoint(p.ends[p.inlet]), corner);
                _mpb.SetVector(ParamsId, new Vector4(toCorner, radius, fill >= 1f ? 1e6f : fill * Length, HalfWidth * Mathf.Abs(t.lossyScale.y)));
                _mpb.SetFloat(TailId, tail * Length);
                p.sr.SetPropertyBlock(_mpb);
            }
        }

        Vector4 Cut(Piece p, Vector2 corner, List<Vector2> shut)
        {
            Vector2 closed = Vector2.zero, wet = Vector2.zero; int n = 0;
            foreach (var end in p.ends)
            {
                Vector2 d = ((Vector2)p.sr.transform.TransformPoint(end) - corner).normalized;
                if (shut.Exists(s => Vector2.Dot(s, d) > 0.9f)) { closed = d; n++; } else wet = d;
            }
            if (n == 0) return Vector4.zero;
            float half = HalfWidth * Mathf.Abs(p.sr.transform.lossyScale.y);
            Vector2 dir = p.ends.Length == 2 ? (closed - wet).normalized : n == 1 ? closed : -wet;
            return new Vector4(dir.x, dir.y, p.ends.Length == 2 ? 0f : n == 1 ? half : -half, 1f);
        }

        public void Hide()
        {
            foreach (var p in _pieces) p.sr.enabled = false;
        }

        /// <summary>Order the pieces from the inlet outwards: each one starts where the previous one ended.</summary>
        void Route(Vector2 inlet)
        {
            foreach (var p in _pieces) p.placed = false;
            _open.Clear(); _open.Add((inlet, 0f));
            float longest = 0f;
            for (int k = 0; k < _pieces.Count; k++)
            {
                Piece best = null; int bestEnd = 0; float bd = float.MaxValue, s = 0f;
                foreach (var p in _pieces)
                {
                    if (p.placed) continue;
                    for (int i = 0; i < p.ends.Length; i++)
                    {
                        Vector2 w = p.sr.transform.TransformPoint(p.ends[i]);
                        foreach (var o in _open)
                        {
                            float d = (w - o.at).sqrMagnitude;
                            if (d < bd) { bd = d; best = p; bestEnd = i; s = o.s; }
                        }
                    }
                }
                if (best == null) break;
                best.placed = true; best.inlet = bestEnd; best.start = s;
                Vector2 corner = best.sr.transform.position;
                float inLen = Vector2.Distance(best.sr.transform.TransformPoint(best.ends[bestEnd]), corner);
                for (int i = 0; i < best.ends.Length; i++)
                {
                    if (i == bestEnd) continue;
                    Vector2 w = best.sr.transform.TransformPoint(best.ends[i]);
                    float end = s + inLen + Vector2.Distance(w, corner);
                    _open.Add((w, end));
                    longest = Mathf.Max(longest, end);
                }
            }
            Length = Mathf.Max(0.01f, longest);
        }

        // ------------------------------------------------------------------ thicker pipes, shorter arms

        /// <summary>Art mounted on a pipe: it grows with the pipe about its own pivot.</summary>
        static readonly string[] s_mounted = { "pipe_mouth", "pipe_flange", "end_cap", "rotate_knob", "valve_closed", "valve_open", "valve_lever", "arrow", "timer_ring" };

        /// <summary>Draws the pipework of an element (pipes, joints, collars, everything mounted on them and the liquid art in them)
        /// <paramref name="k"/> times as thick. Every arm still ends where it did: the straight pipes get a shorter tiled size,
        /// the ends of elbow / tee / cross art are cut off. Collars grow about the end of their pipe.</summary>
        public static void Thicken(GameObject root, float k)
        {
            float cut = 1f - 1f / k;
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!sr.sprite || PipeShadow.Is(sr)) continue;
                string n = sr.sprite.name;
                var b = sr.sprite.bounds;
                if (n.StartsWith("pipe_straight")) sr.size = new Vector2(sr.size.x / k, sr.size.y);
                else if (n.StartsWith("pipe_elbow")) sr.sprite = Cut(sr.sprite, -b.min.x * cut, 0f, -b.min.y * cut, 0f);
                else if (n.StartsWith("joint_tee")) sr.sprite = Cut(sr.sprite, -b.min.x * cut, b.max.x * cut, -b.min.y * cut, 0f);
                else if (n.StartsWith("joint_cross")) sr.sprite = Cut(sr.sprite, -b.min.x * cut, b.max.x * cut, -b.min.y * cut, b.max.y * cut);
                else if (System.Array.IndexOf(s_mounted, n) < 0) continue;
                sr.transform.localScale *= k;
            }
        }

        static readonly Dictionary<(Sprite, RectInt), Sprite> s_short = new Dictionary<(Sprite, RectInt), Sprite>();

        /// <summary>Shorten every open arm of a one-cell pipe by <paramref name="trim"/> sprite units: straight pipes by their
        /// tiled size, elbow / tee / cross art by cutting the straight ends off.</summary>
        public static void ShortenArms(GameObject root, float trim)
        {
            foreach (var sr in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (!sr.sprite || PipeShadow.Is(sr)) continue;
                string n = sr.sprite.name;
                if (n.StartsWith("pipe_straight")) { if (sr.size.x > 3f * trim) sr.size = new Vector2(sr.size.x - 2f * trim, sr.size.y); }
                else if (n.StartsWith("pipe_elbow")) sr.sprite = Cut(sr.sprite, trim, 0f, trim, 0f);
                else if (n.StartsWith("joint_tee")) sr.sprite = Cut(sr.sprite, trim, trim, trim, 0f);
                else if (n.StartsWith("joint_cross")) sr.sprite = Cut(sr.sprite, trim, trim, trim, trim);
            }
        }

        /// <summary>The sprite without so much (sprite units) of each side.</summary>
        static Sprite Cut(Sprite src, float left, float right, float bottom, float top)
        {
            int Px(float trim) => Mathf.RoundToInt(trim * src.pixelsPerUnit);
            var r = src.rect;
            int x = (int)r.xMin + Px(left), y = (int)r.yMin + Px(bottom);
            return Part(src, new RectInt(x, y, (int)r.xMax - Px(right) - x, (int)r.yMax - Px(top) - y));
        }

        /// <summary>The liquid art cut like the pipe art it lies in (both are drawn on the same canvas).</summary>
        static Sprite CutLike(Sprite fill, Sprite pipe)
        {
            var r = pipe.rect;
            return r.size == fill.rect.size ? fill : Part(fill, new RectInt((int)r.x, (int)r.y, (int)r.width, (int)r.height));
        }

        static Sprite Part(Sprite src, RectInt cut)
        {
            if (s_short.TryGetValue((src, cut), out var done) && done) return done;
            Vector2 pivot = src.rect.position + src.pivot - cut.position;
            var s = Sprite.Create(src.texture, new Rect(cut.x, cut.y, cut.width, cut.height), new Vector2(pivot.x / cut.width, pivot.y / cut.height), src.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            s.name = src.name;
            s_short[(src, cut)] = s;
            return s;
        }
    }
}
