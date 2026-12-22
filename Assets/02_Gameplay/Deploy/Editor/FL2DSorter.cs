using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.EditorTools
{
    /// <summary>
    /// Painter's order of a 2D segment built from piece prefabs. Every baked renderer carries FLSort2D (3D depth, render
    /// queue, order inside its piece); hoses, characters and loose particle systems are added here. Overlapping items are
    /// ordered pairwise like the original 3D frame:
    ///  - same piece: the bake order (each sprite was cut by the ones drawn before it in 3D);
    ///  - otherwise farther first; at equal depth (|dz| &lt;= Eps) the 3D order: shadows, then queue, couplers / joints
    ///    after the pipe bodies they sit on (their sprites hold only the part that was in front of the bodies);
    ///  - stencil masks before everything (they only write stencil).
    /// A topological sort over those pairs (ties / cycles broken by depth) gives the order. Sorting layers
    /// Background / Pipes / Water / Hose / Characters are assigned monotonically along it (runtime renderers without a
    /// layer land on Default above them, FX above Default).
    /// </summary>
    public static class FL2DSorter
    {
        public static readonly string[] LayersBelowDefault = { "Background", "Pipes", "Water", "Hose", "Characters" };
        public static readonly string[] LayersAboveDefault = { "FX" };
        public const int OrderStep = 10;   // room for "just above" items (pipe bubbles = water order + 1, hose bubbles)
        const float Eps = 0.05f;

        sealed class Item
        {
            public string name;
            public float depth;               // world z (camera looks along +z: larger = farther)
            public int rank;                  // 0 stencil masks, 1 everything else
            public int queue, piece, local, sub, block = -1, hier;
            public float front = float.NaN, srcDepth = float.NaN;     // nearest surface z; depth without the shadow offset (3D sort distance)
            public bool shadow, connector, transparent = true, zwrite = true;
            public FLSort2D.Category cat;
            public Rect rect;
            public Action<int, int> apply;    // (sorting layer id, order)
            public bool pipeLike;             // pipe / hose art (FLCharacterArt2D sorts against these)
            public int outLayer, outOrder;
        }

        /// <summary>Assigns sorting layers / orders to everything under the segment. order = running order across segments
        /// (incremented); returns a one-line summary.</summary>
        public static string Sort(FLLevelSegment seg, Dictionary<string, int> layers, ref int order) =>
            Sort(seg.transform, seg.hoses, layers, ref order);

        /// <summary>Same order for any root whose children (or Root/ children) are pieces, e.g. the level editor view.</summary>
        public static string Sort(Transform root, IEnumerable<FLCorrugatedHose> hoses, Dictionary<string, int> layers, ref int order)
        {
            var seg = root;
            var items = Collect(root, hoses ?? Enumerable.Empty<FLCorrugatedHose>());
            s_cycles = 0;
            var sorted = Order(items);
            int cat = 0;
            var counts = new int[LayersBelowDefault.Length];
            foreach (var it in sorted)
            {
                cat = Mathf.Max(cat, (int)it.cat);
                counts[cat]++;
                order += OrderStep;
                it.outLayer = layers[LayersBelowDefault[cat]]; it.outOrder = order;
                it.apply(it.outLayer, order);
            }
            SortCharacterArt(root, sorted);
            var s = $"{seg.name}: {sorted.Count} sorted items, layers " +
                    string.Join(", ", LayersBelowDefault.Select((n, i) => $"{n} {counts[i]}")) + $", last order {order}, cycles broken {s_cycles}";
            order += 100;   // gap between segments
            return s;
        }

        // ------------------------------------------------------------------ items

        static List<Item> Collect(Transform root, IEnumerable<FLCorrugatedHose> hoses)
        {
            var items = new List<Item>();
            var pieceIndex = new Dictionary<Transform, int>();
            int PieceOf(Transform t)
            {
                for (var x = t; x && x != root; x = x.parent)
                    if (x.parent == root || (x.parent && x.parent.parent == root && x.parent.name == "Root"))
                    {
                        if (!pieceIndex.TryGetValue(x, out int k)) pieceIndex[x] = k = pieceIndex.Count;
                        return k;
                    }
                return -1;
            }
            int hier = 0;
            var hoseCaps = new Dictionary<FLCorrugatedHose, List<FLSort2D>>();
            foreach (var s in root.GetComponentsInChildren<FLSort2D>(true))
            {
                if (!s.target) continue;
                if (s.kind == FLSort2D.Kind.HoseCap || s.kind == FLSort2D.Kind.HoseCapShadow)
                {
                    var h = s.GetComponentInParent<FLCorrugatedHose>(true);
                    if (h)
                    {
                        if (!hoseCaps.TryGetValue(h, out var l)) hoseCaps[h] = l = new List<FLSort2D>();
                        l.Add(s);
                        continue;
                    }
                }
                var r = s.target;
                items.Add(new Item
                {
                    name = s.name, depth = s.Depth, rank = s.kind == FLSort2D.Kind.StencilMask ? 0 : 1, queue = s.queue,
                    piece = PieceOf(s.transform), local = s.localOrder, hier = hier++, cat = s.category,
                    shadow = s.kind == FLSort2D.Kind.Shadow, connector = s.kind == FLSort2D.Kind.Connector,
                    transparent = s.queue > 2500, zwrite = s.writesDepth, front = s.Front, srcDepth = s.Depth - s.depthBias,
                    rect = WorldRect(r), apply = SetterOf(s),
                    pipeLike = s.kind != FLSort2D.Kind.Shadow && s.kind != FLSort2D.Kind.StencilMask && s.GetComponentInParent<FLPipe>(true)
                });
            }
            // particle systems placed in the pieces (tank bubbles); not the ones inside characters
            foreach (var pr in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (pr.GetComponentInParent<FLCharacter>(true) || pr.GetComponent<FLSort2D>()) continue;
                var p = pr.transform.position;
                var pipe = pr.GetComponentInParent<FLPipe>(true);
                items.Add(new Item
                {
                    name = pr.name, depth = p.z, rank = 1, queue = 3000, piece = PieceOf(pr.transform), local = int.MaxValue, hier = hier++,
                    cat = pipe && !pipe.isHose ? FLSort2D.Category.Water : FLSort2D.Category.Background,
                    rect = new Rect(p.x - 2f, p.y - 2f, 4f, 4f), apply = Setter(pr)
                });
            }
            // hoses: one block = ribbon + caps (caps over the tube end, 3D: transparent caps drawn after the opaque tube),
            // at the depth of the tube's front surface; tube shadow (TubeShader pass 1, z + _ShadowRangeZ) and cap shadows apart
            int block = 0;
            foreach (var h in hoses)
            {
                if (!h) continue;
                int b = block++;
                Vector3 a = h.firstPoint ? h.firstPoint.position : h.transform.position, e = h.lastPoint ? h.lastPoint.position : a;
                float front = (a.z + e.z) * 0.5f - h.largeRadius;
                float reach = h.maxDragDistance + h.largeRadius + 2.5f;
                var rect = new Rect(h.transform.position.x - reach, h.transform.position.y - reach, reach * 2f, reach * 2f);
                var caps = hoseCaps.TryGetValue(h, out var cl) ? cl : new List<FLSort2D>();
                foreach (var c in caps) rect = Union(rect, WorldRect(c.target));
                var hh = h;
                items.Add(new Item { name = h.name, depth = front, rank = 1, queue = 3000, piece = -1, block = b, sub = 0, hier = hier++, cat = FLSort2D.Category.Hose, rect = rect,
                                     pipeLike = true, apply = (l, o) => SetHose(hh, false, l, o) });
                int sub = 1;
                foreach (var c in caps.Where(c => c.kind == FLSort2D.Kind.HoseCap).OrderBy(c => c.localOrder))
                {
                    var r = c.target;
                    items.Add(new Item { name = c.name, depth = front, rank = 1, queue = c.queue, piece = -1, block = b, sub = sub++, hier = hier++,
                                         cat = FLSort2D.Category.Hose, rect = WorldRect(r), pipeLike = true, apply = Setter(r) });
                }
                float shZ = h.material2D && h.material2D.HasProperty("_ShadowRangeZ") ? h.material2D.GetFloat("_ShadowRangeZ") : 6f;
                items.Add(new Item { name = h.name + " shadow", depth = front + h.largeRadius + shZ, rank = 1, queue = 3000, piece = -1, hier = hier++,
                                     shadow = true, srcDepth = front, cat = FLSort2D.Category.Background, rect = rect, apply = (l, o) => SetHose(hh, true, l, o) });
                foreach (var c in caps.Where(c => c.kind == FLSort2D.Kind.HoseCapShadow))
                {
                    var r = c.target;
                    items.Add(new Item { name = c.name, depth = c.Depth, srcDepth = c.Depth - c.depthBias, rank = 1, queue = c.queue, piece = -1, hier = hier++, shadow = true,
                                         cat = FLSort2D.Category.Background, rect = rect, apply = Setter(r) });
                }
            }
            // characters: one block each (inner order = their 3D order: queue, then back to front)
            foreach (var ch in root.GetComponentsInChildren<FLCharacter>(true))
            {
                int b = block++;
                var art = ch.GetComponentInChildren<FLCharacterArt2D>(true);
                var rs = ch.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer) && r.enabled
                                                                              && (!art || (r != art.behind && r != art.over))).ToList();
                if (rs.Count == 0) continue;
                var bb = rs[0].bounds;
                foreach (var r in rs) bb.Encapsulate(r.bounds);
                int sub = 0;
                foreach (var r in rs.OrderBy(r => r.sharedMaterial ? r.sharedMaterial.renderQueue : 2000).ThenByDescending(r => r.bounds.center.z))
                    items.Add(new Item { name = r.name, depth = bb.center.z, rank = 1, queue = 3000, piece = -1, block = b, sub = sub++, hier = hier++,
                                         cat = FLSort2D.Category.Characters, rect = Rect2D(bb), apply = Setter(r) });
            }
            foreach (var it in items)
            {
                if (float.IsNaN(it.srcDepth)) it.srcDepth = it.depth;
                if (float.IsNaN(it.front)) it.front = it.depth;
            }
            return items;
        }

        /// <summary>FLCharacterArt2D: the body goes just under the lowest pipe / hose art it overlaps, the hands just over the
        /// highest one (same sorting layer as that item); with nothing overlapping both stay above the segment.</summary>
        static void SortCharacterArt(Transform root, List<Item> sorted)
        {
            foreach (var art in root.GetComponentsInChildren<FLCharacterArt2D>(true))
            {
                Item lo = null, hi = null, last = sorted.Count > 0 ? sorted[sorted.Count - 1] : null;
                int Cmp(Item a, Item b)
                {
                    int c = SortingLayer.GetLayerValueFromID(a.outLayer).CompareTo(SortingLayer.GetLayerValueFromID(b.outLayer));
                    return c != 0 ? c : a.outOrder.CompareTo(b.outOrder);
                }
                Rect Of(SpriteRenderer r) => r && r.sprite ? WorldRect(r) : default;
                var rb = Of(art.behind); var ro = Of(art.over);
                foreach (var it in sorted)
                {
                    if (!it.pipeLike) continue;
                    if (art.behind && it.rect.Overlaps(rb) && (lo == null || Cmp(it, lo) < 0)) lo = it;
                    if (art.over && it.rect.Overlaps(ro) && (hi == null || Cmp(it, hi) > 0)) hi = it;
                }
                if (art.behind) { var b = lo ?? last; if (b != null) Setter(art.behind)(b.outLayer, b.outOrder - (lo != null ? 3 : -3)); }
                if (art.over) { var o = hi ?? last; if (o != null) Setter(art.over)(o.outLayer, o.outOrder + 4); }
            }
        }

        /// <summary>Water sprites also place their pipe's mask bubbles (PipeMaskInfo.effect) just above them.</summary>
        static Action<int, int> SetterOf(FLSort2D s)
        {
            var set = Setter(s.target);
            if (s.kind != FLSort2D.Kind.Water) return set;
            var pipe = s.GetComponentInParent<FLPipe>(true);
            var r = s.target;
            return (l, o) =>
            {
                set(l, o);
                if (pipe && pipe.waterRenderer == r) { pipe.fxSortingLayerId = l; pipe.fxSortingOrder = o + 1; EditorUtility.SetDirty(pipe); }
            };
        }

        static Action<int, int> Setter(Renderer r) => (l, o) => { r.sortingLayerID = l; r.sortingOrder = o; EditorUtility.SetDirty(r); };

        static void SetHose(FLCorrugatedHose h, bool shadow, int layerId, int order)
        {
            string name = SortingLayer.IDToName(layerId);
            if (shadow) { h.shadowSortingLayerName2D = name; h.shadowSortingOrder2D = order; }
            else { h.sortingLayerName2D = name; h.sortingOrder2D = order; }
            EditorUtility.SetDirty(h);
        }

        /// <summary>World xy rect of a renderer, also when it is inactive (Renderer.bounds is empty then).</summary>
        static Rect WorldRect(Renderer r)
        {
            Bounds lb;
            if (r is SpriteRenderer sr) { if (!sr.sprite) return new Rect(r.transform.position, Vector2.zero); lb = sr.sprite.bounds; }
            else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh) lb = mf.sharedMesh.bounds;
            else return Rect2D(r.bounds);
            var m = r.transform.localToWorldMatrix;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            for (int k = 0; k < 8; k++)
            {
                var c = lb.center + Vector3.Scale(lb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                Vector2 w = m.MultiplyPoint3x4(c);
                min = Vector2.Min(min, w); max = Vector2.Max(max, w);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static Rect Rect2D(Bounds b) => Rect.MinMaxRect(b.min.x, b.min.y, b.max.x, b.max.y);
        static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        // ------------------------------------------------------------------ order

        /// <summary>Draw order of two items (negative: a first). Also the global priority for non-overlapping items and
        /// cycle breaking.</summary>
        static int Priority(Item a, Item b)
        {
            int c = a.rank.CompareTo(b.rank);
            if (c != 0) return c;
            if (a.block >= 0 && a.block == b.block) return a.sub.CompareTo(b.sub);
            if (a.shadow || b.shadow)
            {
                // vertical shadows lie far behind (z + 30..43): under anything that wrote depth; against passes that did
                // not (pipe cores, curtains, other shadows) the 3D draw order decides, as nothing hid them there
                if (a.shadow && b.shadow) return Order3D(a, b);
                var x = a.shadow ? b : a;
                var sh = a.shadow ? a : b;
                // a pipe core of another piece is always inside its glass body, which wrote depth in front of the shadow
                int r = !x.zwrite && x.cat == FLSort2D.Category.Pipes && x.piece != sh.piece && x.depth < sh.depth - Eps ? -1
                      : !x.zwrite ? Order3D(sh, x) : x.depth > sh.depth + Eps ? 1 : -1;   // the backdrop (z 50) stays under them
                return a.shadow ? r : -r;
            }
            if (a.piece >= 0 && a.piece == b.piece) return a.local.CompareTo(b.local);
            if (Mathf.Abs(a.depth - b.depth) > Eps) return b.depth.CompareTo(a.depth);
            // same depth (interpenetrating parts of neighbouring pieces): the nearer front surface ends on top
            if (a.zwrite && b.zwrite && Mathf.Abs(a.front - b.front) > Eps) return b.front.CompareTo(a.front);
            // a depth-writing surface in front of a pass that does not write depth hides it whatever the draw order
            if (a.zwrite != b.zwrite)
            {
                var z = a.zwrite ? a : b; var n = a.zwrite ? b : a;
                if (z.front < n.front - Eps) return a == z ? 1 : -1;
            }
            c = (a.connector ? 1 : 0).CompareTo(b.connector ? 1 : 0);               // couplers / joints over the bodies
            if (c != 0) return c;
            return Order3D(a, b);
        }

        /// <summary>Built-in forward order: queue, then back to front (transparent) / front to back (opaque), then hierarchy.</summary>
        static int Order3D(Item a, Item b)
        {
            int c = a.queue.CompareTo(b.queue);
            if (c != 0) return c;
            if (a.srcDepth != b.srcDepth) return a.transparent ? b.srcDepth.CompareTo(a.srcDepth) : a.srcDepth.CompareTo(b.srcDepth);
            c = (b.shadow ? 1 : 0).CompareTo(a.shadow ? 1 : 0);                     // pass 0 (shadow) before pass 1
            if (c != 0) return c;
            c = a.piece.CompareTo(b.piece);
            if (c != 0) return c;
            c = a.local.CompareTo(b.local);
            return c != 0 ? c : a.hier.CompareTo(b.hier);
        }

        /// <summary>True if a must be drawn before b (only asked for overlapping items).</summary>
        static bool Before(Item a, Item b) => Priority(a, b) < 0;

        static int s_cycles;

        static List<Item> Order(List<Item> items)
        {
            int n = items.Count;
            var succ = new List<int>[n];
            var indeg = new int[n];
            for (int i = 0; i < n; i++) succ[i] = new List<int>();
            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                var a = items[i]; var b = items[j];
                bool related = (a.block >= 0 && a.block == b.block) || (a.piece >= 0 && a.piece == b.piece) || a.rank != b.rank
                               || a.rect.Overlaps(b.rect);
                if (!related) continue;
                if (Before(a, b)) { succ[i].Add(j); indeg[j]++; }
                else { succ[j].Add(i); indeg[i]++; }
            }
            // Kahn, ready set by priority; a cycle (non-transitive ties) is broken by taking the best remaining item
            var done = new bool[n];
            var outList = new List<Item>(n);
            // (Priority is not transitive across ties, so no sorted container: linear best-of scan)
            int Cmp(int x, int y) { int c = Priority(items[x], items[y]); return c != 0 ? c : x.CompareTo(y); }
            var ready = new List<int>();
            for (int i = 0; i < n; i++) if (indeg[i] == 0) ready.Add(i);
            while (outList.Count < n)
            {
                int pick = -1;
                if (ready.Count > 0)
                {
                    int bi = 0;
                    for (int k = 1; k < ready.Count; k++) if (Cmp(ready[k], ready[bi]) < 0) bi = k;
                    pick = ready[bi];
                    ready.RemoveAt(bi);
                }
                else
                {
                    s_cycles++;
                    for (int i = 0; i < n; i++) if (!done[i] && (pick < 0 || Cmp(i, pick) < 0)) pick = i;
                }
                done[pick] = true;
                outList.Add(items[pick]);
                foreach (var s in succ[pick])
                    if (!done[s] && --indeg[s] == 0) ready.Add(s);
            }
            return outList;
        }

        // ------------------------------------------------------------------ sorting layers

        /// <summary>Background..Characters below Default, FX above it: runtime renderers created without a sorting
        /// layer (hose bubbles, drops, spawned VFX) land on Default = over the level, under FX. Stable ids (name hash).</summary>
        public static Dictionary<string, int> EnsureSortingLayers(List<string> log)
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var arr = tm.FindProperty("m_SortingLayers");
            var cur = new List<(string name, uint id, bool locked)>();
            for (int i = 0; i < arr.arraySize; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                var lk = e.FindPropertyRelative("locked");
                bool locked = lk != null && (lk.propertyType == SerializedPropertyType.Boolean ? lk.boolValue : lk.intValue != 0);
                cur.Add((e.FindPropertyRelative("name").stringValue, e.FindPropertyRelative("uniqueID").uintValue, locked));
            }
            var mine = new HashSet<string>(LayersBelowDefault.Concat(LayersAboveDefault)) { "Default" };
            var used = new HashSet<uint>(cur.Select(c => c.id));
            (string, uint, bool) Get(string nm)
            {
                foreach (var c in cur) if (c.name == nm) return c;
                uint id = Fnv(nm);
                while (id == 0 || used.Contains(id)) id++;
                used.Add(id);
                return (nm, id, false);
            }
            var want = new List<(string name, uint id, bool locked)>();
            foreach (var nm in LayersBelowDefault) want.Add(Get(nm));
            want.Add(Get("Default"));
            foreach (var c in cur) if (!mine.Contains(c.name)) want.Add(c);
            foreach (var nm in LayersAboveDefault) want.Add(Get(nm));
            bool same = want.Count == cur.Count && want.Zip(cur, (a, b) => a.name == b.name && a.id == b.id).All(x => x);
            if (!same)
            {
                arr.arraySize = want.Count;
                for (int i = 0; i < want.Count; i++)
                {
                    var e = arr.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("name").stringValue = want[i].name;
                    e.FindPropertyRelative("uniqueID").uintValue = want[i].id;
                    var lk = e.FindPropertyRelative("locked");
                    if (lk != null) { if (lk.propertyType == SerializedPropertyType.Boolean) lk.boolValue = want[i].locked; else lk.intValue = want[i].locked ? 1 : 0; }
                }
                tm.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                log?.Add("sorting layers: " + string.Join(" < ", want.Select(w => w.name)));
            }
            var map = new Dictionary<string, int>();
            foreach (var w in want) map[w.name] = unchecked((int)w.id);
            return map;
        }

        static uint Fnv(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h;
        }
    }
}
