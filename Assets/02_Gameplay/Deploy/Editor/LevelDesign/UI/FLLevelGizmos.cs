using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Encodings FLLevelGizmos can draw in the Scene (UX spec §4.3). <see cref="FLLevelGizmos.Drawn"/> holds the set drawn in
    /// the last Scene repaint, so the legend overlay (S5a) lists only what is on screen (A11).
    /// </summary>
    [Flags]
    public enum FLGizmoItem
    {
        None = 0,
        Selected = 1 << 0,     // cyan outline + corner handles
        Source = 1 << 1,       // blue outline + "NGUỒN"
        Final = 1 << 2,        // purple outline + "ĐÍCH" + down arrow at the đầu ra
        Coupler = 1 << 3,      // green solid dot (đầu cắm trống)
        SnapPreview = 1 << 4,  // green solid line + "sẽ nối" while dragging / placing
        Hose = 1 << 5,         // teal tube + translucent half-ring (vùng với tới)
        Reachable = 1 << 6,    // teal ring on a reachable đầu cắm
        Marginal = 1 << 7,     // teal dotted ring (sát giới hạn)
        Error = 1 << 8,        // red ✕ (pins, thick outline, gốc chưa gắn, mảnh hỏng)
        Warning = 1 << 9,      // orange ▲ (pins, outline, near-limit gap number)
        Link = 1 << 10,        // light-grey khớp nối line
        Solution = 1 << 11,    // white dashed numbered arrows (cách giải)
        Ghost = 1 << 12,       // white 60 % dashed outline + đầu ống ticks (đang đặt)
        Marker = 1 << 13,      // pink ring + cross + name (điểm đánh dấu)
        Frame916 = 1 << 14,    // white solid "Màn 9:16"
        Frame9195 = 1 << 15,   // white dotted "Màn dài 9:19.5"
    }

    /// <summary>One legend row: swatch shape + colour (+ optional short swatch text) and its meaning, in spec order.</summary>
    public sealed class FLLegendRow
    {
        public FLGizmoItem item;
        public FLShape shape;
        public Color color;
        public string swatch;    // short text drawn next to / instead of the swatch ("NGUỒN", "ĐÍCH ↓", "sẽ nối", "1 2 3"), may be ""
        public string meaning;   // GD text
    }

    /// <summary>
    /// Scene view drawing of the Level Editor (Repaint only), colour language of UX spec §4.3 (FLEditorColors only):
    /// one meaning per colour, every colour paired with a shape or a label.
    /// Outlines (selection / ống đích / bồn nước / problems), tags NGUỒN / ĐÍCH, đầu cắm dots, khớp nối lines (gap number only
    /// near the limit), hose tube + vùng với tới + reachable đầu cắm, numbered cách giải arrows, khung màn hình, điểm đánh dấu
    /// (pieces without a renderer), snap "sẽ nối" line, placing ghost, hover outline + name, problem pins (✕ / ▲, hover = title,
    /// click = Tới chỗ lỗi + checklist scroll) and the pulsing "Tới chỗ lỗi" pin.
    /// Nothing here decides gameplay: links / reach come from the validator (runtime) or from FLLevelGeometry.PreviewLinks.
    /// Owner: S5b.
    /// </summary>
    public static class FLLevelGizmos
    {
        public static bool ShowSolution;
        public static int SolutionIndex;
        public static bool ShowAllHoseReach;
        public static bool ShowPorts = true;

        // ---------------- GD text (FLGlossary.Tag*)
        const string TagSource = FLGlossary.TagSource;
        const string TagFinal = FLGlossary.TagFinal;
        const string TagWillLink = FLGlossary.TagWillLink;
        const string TagNotAttached = FLGlossary.TagNotAttached;
        const string TagMarginal = FLGlossary.TagMarginal;
        const string TagFrame916 = FLGlossary.TagFrame916;
        const string TagFrame9195 = FLGlossary.TagFrame9195;

        // =================================================================== legend contract (S5a reads)

        /// <summary>Encodings drawn in the last Scene repaint (S5a legend: show only these rows).</summary>
        public static FLGizmoItem Drawn { get; private set; }

        /// <summary>Raised (during a Scene repaint) when <see cref="Drawn"/> changes. Handlers should only Repaint.</summary>
        public static event Action DrawnChanged;

        /// <summary>Every legend row, in spec §4.12 (c) order. Colours / shapes are exactly the ones the gizmos use.</summary>
        public static readonly IReadOnlyList<FLLegendRow> LegendRows = new List<FLLegendRow>
        {
            Row(FLGizmoItem.Selected, FLShape.Outline, FLEditorColors.Selected, "", "Đang chọn"),
            Row(FLGizmoItem.Source, FLShape.Tag, FLEditorColors.Source, TagSource, FLGlossary.BonNuoc),
            Row(FLGizmoItem.Final, FLShape.Tag, FLEditorColors.Final, TagFinal + " ↓", FLGlossary.OngDich + " · mũi tên = đầu ra"),
            Row(FLGizmoItem.Coupler, FLShape.Dot, FLEditorColors.Coupler, "", FLGlossary.DauCam + ": ống mềm cắm vào"),
            Row(FLGizmoItem.SnapPreview, FLShape.Line, FLEditorColors.Coupler, TagWillLink, "Sẽ nối khi thả"),
            Row(FLGizmoItem.Hose, FLShape.HalfRing, FLEditorColors.Hose, "", FLGlossary.OngMem + " và vùng với tới"),
            Row(FLGizmoItem.Reachable, FLShape.Ring, FLEditorColors.Hose, "", "Với tới được"),
            Row(FLGizmoItem.Marginal, FLShape.DottedRing, FLEditorColors.Hose, "", "Với tới sát giới hạn"),
            Row(FLGizmoItem.Error, FLShape.Cross, FLEditorColors.Error, "", FLGlossary.PhaiSua),
            Row(FLGizmoItem.Warning, FLShape.Triangle, FLEditorColors.Warning, "", FLGlossary.NenSua + " (số cam = khe sát giới hạn)"),
            Row(FLGizmoItem.Link, FLShape.Line, FLEditorColors.Link, "", FLGlossary.KhopNoi),
            Row(FLGizmoItem.Solution, FLShape.DashedLine, FLEditorColors.Solution, "1 2 3", FLGlossary.CachGiai),
            Row(FLGizmoItem.Ghost, FLShape.DottedFrame, FLEditorColors.Ghost, "", "Mảnh đang đặt"),
            Row(FLGizmoItem.Marker, FLShape.Marker, FLEditorColors.Marker, "", FLGlossary.DiemDanhDau + " (nhân vật, chữ hướng dẫn, điểm khung)"),
            Row(FLGizmoItem.Frame916, FLShape.Frame, FLEditorColors.Frame, "", TagFrame916),
            Row(FLGizmoItem.Frame9195, FLShape.DottedFrame, FLEditorColors.Frame, "", TagFrame9195),
        };

        /// <summary>Legend rows of the encodings currently on screen (<see cref="Drawn"/>), in spec order.</summary>
        public static List<FLLegendRow> VisibleLegendRows()
        {
            var list = new List<FLLegendRow>();
            var d = Drawn;
            foreach (var r in LegendRows) if ((d & r.item) != 0) list.Add(r);
            return list;
        }

        static FLLegendRow Row(FLGizmoItem i, FLShape s, Color c, string swatch, string meaning) =>
            new FLLegendRow { item = i, shape = s, color = c, swatch = swatch, meaning = meaning };

        static FLGizmoItem _drawing;
        static void Mark(FLGizmoItem i) => _drawing |= i;

        // =================================================================== caches (invalidated by FLLevelEditSession.Version)

        static int _cacheVersion = -1;
        static FLSegmentData _cacheSeg;
        static readonly Dictionary<string, List<FLWorldPort>> _ports = new Dictionary<string, List<FLWorldPort>>();
        static readonly Dictionary<string, Rect> _rects = new Dictionary<string, Rect>();
        static readonly Dictionary<string, string> _names = new Dictionary<string, string>();
        static readonly HashSet<string> _finals = new HashSet<string>();
        static List<FLPreviewLink> _links;
        static Rect _view916, _view9195;
        static bool _viewValid;
        static bool _outletValid; static string _outletUid; static int _outletPort;   // đầu ra (preview, when no fresh snapshot)
        static string _candUid; static List<int> _candPorts;                          // đầu ra candidates while picking the ống đích

        public static Vector2 HoseRoot(FLPlacedPiece p)
        {
            var def = p.piece;
            if (!def || !def.IsHose || def.hose.node == 0) return p.position;
            return FLLevelEditorUtil.Quiet(() => (Vector2)FLLevelGeometry.NodeMatrix(p, def.hose.node).MultiplyPoint3x4(Vector3.zero),
                                           (Vector2)p.position);
        }

        static void Refresh(FLSegmentData seg)
        {
            if (_cacheVersion == FLLevelEditSession.Version && ReferenceEquals(_cacheSeg, seg)) return;
            _cacheVersion = FLLevelEditSession.Version;
            _cacheSeg = seg;
            _ports.Clear(); _rects.Clear(); _names.Clear(); _finals.Clear();
            _candUid = null; _candPorts = null;
            foreach (var p in seg.pieces)
            {
                if (p == null || !p.piece) continue;
                var list = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
                if (list != null) _ports[p.uid] = list;
            }
            foreach (var f in seg.finalConnectors) if (f != null && !string.IsNullOrEmpty(f.pieceUid)) _finals.Add(f.pieceUid);
            _links = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.PreviewLinks(seg), null);
            _outletValid = FLLevelEditorUtil.Quiet(() => FLFixActions.FinalOutlet(seg, out _outletUid, out _outletPort), false);
            string key = ViewKey(seg);
            if (key != _viewKey) { _viewKey = key; _viewValid = ComputeViews(seg, out _view916, out _view9195); }
            _pinsDirty = true;
        }

        static string _viewKey;
        static string ViewKey(FLSegmentData seg)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append((int)seg.orthoSizeMode).Append('|').Append(seg.cameraOrthosize);
            foreach (var u in seg.cameraBounds) { var p = seg.Find(u); if (p != null) sb.Append('|').Append(p.position.x).Append(',').Append(p.position.y); }
            return sb.ToString();
        }

        static bool TryPort(string uid, int index, out FLWorldPort port)
        {
            port = default;
            if (uid == null || !_ports.TryGetValue(uid, out var list)) return false;
            foreach (var wp in list) if (wp.index == index) { port = wp; return true; }
            return false;
        }

        /// <summary>World footprint (cached per Version); 1x1 around the position when the piece has none (markers).</summary>
        static Rect RectOf(FLPlacedPiece p)
        {
            if (_rects.TryGetValue(p.uid ?? "", out var r)) return r;
            r = p.piece ? FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(p), Rect.zero) : Rect.zero;
            if (r.width <= 0 && r.height <= 0) r = new Rect((Vector2)p.position - Vector2.one * 0.5f, Vector2.one);
            if (p.uid != null) _rects[p.uid] = r;
            return r;
        }

        static string NameOf(FLPlacedPiece p)
        {
            if (p.uid != null && _names.TryGetValue(p.uid, out var n)) return n;
            n = FLFriendlyNames.Piece(p);
            if (p.uid != null) _names[p.uid] = n;
            return n;
        }

        static bool IsBackdrop(FLPlacedPiece p) =>
            p.piece && (p.piece.category == FLPieceCategory.Backdrop || p.piece.category == FLPieceCategory.Floor || p.piece.category == FLPieceCategory.Room);

        // =================================================================== entry

        public static void Draw(SceneView sv)
        {
            var seg = FLLevelEditSession.Segment;
            if (seg == null) { SetDrawn(FLGizmoItem.None); return; }
            Refresh(seg);
            var report = FLLevelEditSession.LastReport;
            bool fresh = FLLevelEditSession.ReportFresh && report != null && report.snapshot != null && !FLLevelEditSession.Interacting;
            AutoHideSolution();

            _drawing = FLGizmoItem.None;
            var oldZ = Handles.zTest;
            var oldColor = Handles.color;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            try
            {
                DrawCameraFrames(fresh ? report.snapshot : null);
                DrawHoses(seg, report, fresh);
                DrawOutlines(seg);
                if (ShowPorts) { if (fresh) DrawSnapshotPorts(report); else DrawPreviewPorts(seg); }
                DrawFinalOutlet(seg, report, fresh);
                if (fresh && ShowSolution) DrawSolution(seg, report);
                DrawMarkers(seg);
                DrawPickFinalCandidates(seg);
                DrawSnapLine(seg);
                DrawGhost();
                DrawNotAttached(seg);
                DrawTags(seg);
                DrawPins(sv, seg, report);
                DrawPulsePin(sv, report);
            }
            finally { Handles.zTest = oldZ; Handles.color = oldColor; }
            SetDrawn(_drawing);
        }

        static void SetDrawn(FLGizmoItem d)
        {
            if (d == Drawn) return;
            Drawn = d;
            DrawnChanged?.Invoke();
        }

        /// <summary>Spec 4.9: "Xem cách giải" turns off automatically on the next edit.</summary>
        static int _solutionVersion = -1;
        static void AutoHideSolution()
        {
            if (!ShowSolution) { _solutionVersion = -1; return; }
            if (_solutionVersion < 0) _solutionVersion = FLLevelEditSession.Version;
            else if (_solutionVersion != FLLevelEditSession.Version) { ShowSolution = false; _solutionVersion = -1; }
        }

        static float Px(Vector3 p) => HandleUtility.GetHandleSize(p);   // ~ world size of 80 GUI px at p

        // =================================================================== outlines

        static void DrawOutlines(FLSegmentData seg)
        {
            string hover = FLLevelEditTool.HoverUid;
            foreach (var p in seg.pieces)
            {
                if (p == null) continue;
                bool sel = FLLevelEditSession.IsSelected(p.uid);
                bool hov = p.uid == hover && !string.IsNullOrEmpty(hover);
                int sev = FLLevelEditSession.SeverityOf(p.uid);
                bool final = _finals.Contains(p.uid);
                bool source = p.piece && p.piece.category == FLPieceCategory.Source;
                bool problem = sev >= (int)FLSeverity.Warning;
                if (!sel && !hov && !problem && !final && !source) continue;

                Rect r = RectOf(p);
                float inset = 0f;
                if (problem)
                {
                    bool err = sev >= (int)FLSeverity.Error;
                    RectOutline(r, FLEditorColors.Severity((FLSeverity)sev), err ? 4f : 2.5f, inset);   // shape: pin ✕ / ▲ (DrawPins)
                    Mark(err ? FLGizmoItem.Error : FLGizmoItem.Warning);
                    inset += 0.12f;
                }
                if (final) { RectOutline(r, FLEditorColors.Final, 3f, inset); Mark(FLGizmoItem.Final); inset += 0.12f; }      // + tag ĐÍCH
                if (source) { RectOutline(r, FLEditorColors.Source, 3f, inset); Mark(FLGizmoItem.Source); inset += 0.12f; }   // + tag NGUỒN
                if (sel)
                {
                    RectOutline(r, FLEditorColors.Selected, 2f, -0.12f);
                    SelectionHandles(r, -0.12f);
                    Mark(FLGizmoItem.Selected);
                }
                // + name tag (DrawTags). A locked backdrop covers the screen: no outline, only the 🔒 name tag.
                else if (hov && !(IsBackdrop(p) && !FLLevelEditTool.PickBackdrop)) RectOutline(r, FLEditorColors.Hover, 1f, -0.08f);
            }
        }

        static void RectOutline(Rect r, Color c, float thick, float inset)
        {
            r = new Rect(r.x + inset, r.y + inset, Mathf.Max(0.01f, r.width - 2 * inset), Mathf.Max(0.01f, r.height - 2 * inset));
            FLEditorColors.WorldRect(r, c, thick);
        }

        static void SelectionHandles(Rect r, float inset)
        {
            r = new Rect(r.x + inset, r.y + inset, r.width - 2 * inset, r.height - 2 * inset);
            float s = Px(r.center) * 0.035f;
            Handles.color = FLEditorColors.Selected;
            foreach (var c in new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax) })
                Handles.DrawSolidRectangleWithOutline(new Rect(c.x - s, c.y - s, 2 * s, 2 * s), FLEditorColors.Selected, FLEditorColors.Selected);
        }

        // =================================================================== đầu ống, khớp nối

        static bool GapNearLimit(float gap) => gap > FLLevelGeometry.GapWarnMax || gap < FLLevelGeometry.GapWarnMin;

        static void DrawLink(Vector3 a, Vector3 b, float gap, bool hoseLink)
        {
            if (hoseLink)
            {
                Handles.color = FLEditorColors.Hose; Handles.DrawLine(a, b, 2f); Mark(FLGizmoItem.Hose);
                return;
            }
            if (GapNearLimit(gap))
            {
                Handles.color = FLEditorColors.Warning; Handles.DrawLine(a, b, 3f);
                FLEditorColors.WorldTag((a + b) * 0.5f, gap.ToString("0.00"), FLEditorColors.Warning);
                Mark(FLGizmoItem.Warning);
            }
            else { Handles.color = FLEditorColors.Link; Handles.DrawLine(a, b, 2f); Mark(FLGizmoItem.Link); }
        }

        static void CouplerDot(Vector3 pos)
        {
            FLEditorColors.WorldDot(pos, 0.18f, FLEditorColors.Coupler);
            Mark(FLGizmoItem.Coupler);
        }

        /// <summary>Validated picture. Open / ambiguous ends (W050 / W053) are shown by their problem pins (DrawPins).</summary>
        static void DrawSnapshotPorts(FLValidationReport report)
        {
            var snap = report.snapshot;
            for (int i = 0; i < snap.ends.Count; i++)
            {
                var e = snap.ends[i];
                Vector3 pos = Flat(e.position);
                if (e.linkedEnd > i)
                {
                    var o = snap.ends[e.linkedEnd];
                    DrawLink(pos, Flat(o.position), Vector2.Distance(e.position, o.position), e.isHose || o.isHose);
                }
                if (e.openCoupler) CouplerDot(pos);
            }
        }

        /// <summary>Preview while the validator has not caught up (same shapes as the validated picture: no hollow / solid switch).</summary>
        static void DrawPreviewPorts(FLSegmentData seg)
        {
            var linked = new HashSet<(string, int)>();
            if (_links != null)
                foreach (var l in _links)
                {
                    linked.Add((l.aUid, l.aPort)); linked.Add((l.bUid, l.bPort));
                    if (!TryPort(l.aUid, l.aPort, out var a) || !TryPort(l.bUid, l.bPort, out var b)) continue;
                    Vector3 pa = Flat(a.position), pb = Flat(b.position);
                    DrawLink(pa, pb, l.gap, false);
                    if (l.ambiguous) { FLEditorColors.WorldTriangle(pa + Vector3.up * 0.35f, 0.18f, FLEditorColors.Warning); Mark(FLGizmoItem.Warning); }
                }
            foreach (var kv in _ports)
            {
                var p = seg.Find(kv.Key);
                if (p == null || !p.piece || p.piece.IsHose) continue;
                foreach (var wp in kv.Value)
                    if (wp.hasCoupler && !linked.Contains((kv.Key, wp.index))) CouplerDot(Flat(wp.position));
            }
        }

        // =================================================================== ống đích: đầu ra arrow

        static void DrawFinalOutlet(FLSegmentData seg, FLValidationReport report, bool fresh)
        {
            bool any = false;
            if (fresh)
                foreach (var e in report.snapshot.ends)
                    if (e.isFinal && e.linkedEnd < 0) { OutletArrow(Flat(e.position)); any = true; }
            if (!any && _outletValid && TryPort(_outletUid, _outletPort, out var wp)) OutletArrow(Flat(wp.position));
        }

        static void OutletArrow(Vector3 pos)
        {
            float len = Mathf.Max(0.8f, Px(pos) * 0.45f);
            FLEditorColors.WorldArrow(pos, pos + Vector3.down * len, FLEditorColors.Final);
            Mark(FLGizmoItem.Final);
        }

        /// <summary>While picking the ống đích (F40): the hovered rigid pipe shows its possible đầu ra before the click.</summary>
        static void DrawPickFinalCandidates(FLSegmentData seg)
        {
            if (FLLevelEditTool.Mode != FLEditMode.PickFinal) return;
            var p = seg.Find(FLLevelEditTool.HoverUid);
            if (p == null || !p.piece || !p.piece.HasPipe || p.piece.IsHose) return;
            if (_candUid != p.uid)
            {
                _candUid = p.uid;
                string u = p.uid;
                _candPorts = FLLevelEditorUtil.Quiet(() => FLLevelEdit.FindOutletPorts(seg, u), null);
            }
            if (_candPorts == null) return;
            foreach (int k in _candPorts)
                if (TryPort(p.uid, k, out var wp))
                {
                    Vector3 pos = Flat(wp.position);
                    FLEditorColors.WorldDottedRing(pos, 0.3f, FLEditorColors.Final);
                    OutletArrow(pos);
                }
        }

        // =================================================================== hoses

        static void DrawHoses(FLSegmentData seg, FLValidationReport report, bool fresh)
        {
            foreach (var p in seg.pieces)
            {
                if (p == null || !p.piece || !p.piece.IsHose) continue;
                Vector2 root = HoseRoot(p);
                Vector2 finish = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseRestFinish(p), root);
                Vector2 rr = FLLevelEditorUtil.Quiet(() =>
                    (Vector2)FLLevelGeometry.NodeMatrix(p, p.piece.hose.rotationRootNode).MultiplyPoint3x4(Vector3.zero), root);
                bool sel = FLLevelEditSession.IsSelected(p.uid);
                FLHoseReach reach = null;
                if ((sel || ShowAllHoseReach) && fresh && report.solve != null) reach = report.solve.reach.Find(h => h.hoseUid == p.uid);
                if (sel || ShowAllHoseReach)
                {
                    Vector2 wallOut; float min, max, bound; Vector2 center;
                    if (reach != null) { center = reach.root; wallOut = reach.wallOut; min = reach.minOffset; max = reach.maxDrag; bound = reach.boundAngle; }
                    else
                    {
                        center = root;
                        wallOut = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseWallOut(p), Vector2.right);
                        min = p.hose.minOffsetFromStart; max = Mathf.Max(min, p.hose.maxDragDistance); bound = p.hose.boundAngle;
                    }
                    DrawReachArea(center, wallOut, min, max, bound, sel ? 1f : 0.5f);
                }
                // tube on top of the area
                Handles.color = FLEditorColors.Hose;
                Handles.DrawAAPolyLine(6f, Flat(root), Flat(rr), Flat(finish));
                FLEditorColors.WorldDot(Flat(finish), 0.12f, FLEditorColors.Hose);
                Mark(FLGizmoItem.Hose);
                if (reach != null) DrawReachTargets(report, reach, sel);
            }
        }

        static void DrawReachArea(Vector2 c, Vector2 wallOut, float min, float max, float bound, float alpha)
        {
            if (wallOut.sqrMagnitude < 1e-6f) return;
            wallOut.Normalize();
            Vector3 center = Flat(c);
            Vector3 from = Quaternion.Euler(0, 0, -(90f + bound)) * (Vector3)wallOut;
            float sweep = 180f + 2f * bound;
            var fill = FLEditorColors.HoseFill; fill.a *= alpha;
            var line = FLEditorColors.Hose; line.a *= Mathf.Lerp(0.5f, 0.9f, alpha);
            Handles.color = fill;
            Handles.DrawSolidArc(center, Vector3.forward, from, sweep, max);
            Handles.color = line;
            Handles.DrawWireArc(center, Vector3.forward, from, sweep, max, 2f);
            Handles.DrawWireArc(center, Vector3.forward, from, sweep, min, 1.5f);
            Vector3 to = Quaternion.Euler(0, 0, sweep) * from;
            Handles.DrawLine(center + from * min, center + from * max, 1.5f);
            Handles.DrawLine(center + to * min, center + to * max, 1.5f);
            Mark(FLGizmoItem.Hose);
        }

        static void DrawReachTargets(FLValidationReport report, FLHoseReach reach, bool selected)
        {
            var snap = report.snapshot;
            foreach (var t in reach.targets)
            {
                if (!t.reachable) continue;
                var e = snap.ends.Find(x => x.pieceUid == t.pieceUid && x.portIndex == t.portIndex);
                if (e == null) continue;
                Vector3 sp = Flat(e.snapPoint);
                if (t.marginal)
                {
                    FLEditorColors.WorldDottedRing(sp, FLConstants.HoseSnapDistance, FLEditorColors.Hose);
                    if (selected) FLEditorColors.WorldTag(sp + Vector3.up * FLConstants.HoseSnapDistance, TagMarginal, FLEditorColors.Hose);
                    Mark(FLGizmoItem.Marginal);
                }
                else
                {
                    FLEditorColors.WorldRing(sp, FLConstants.HoseSnapDistance, FLEditorColors.Hose, 2f);
                    Mark(FLGizmoItem.Reachable);
                }
            }
        }

        // =================================================================== cách giải

        /// <summary>White dashed arrows đầu kéo -> đầu cắm, numbered 1, 2, 3 in the order of the checklist list.</summary>
        static void DrawSolution(FLSegmentData seg, FLValidationReport report)
        {
            var solve = report.solve;
            // B12: only the shown (minimal) cách giải can be picked, same list as the checklist's "Xem cách giải"
            int listed = solve != null ? solve.ShownSolutionsListed : 0;
            if (listed == 0) return;
            int k = Mathf.Clamp(SolutionIndex, 0, listed - 1);
            var sol = solve.solutions[k];
            for (int i = 0; i < sol.Count; i++)
            {
                var a = sol[i];
                var hose = seg.Find(a.hoseUid);
                var e = report.snapshot.ends.Find(x => x.pieceUid == a.targetPieceUid && x.portIndex == a.targetPortIndex);
                if (hose == null || e == null) continue;
                Vector2 from = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseRestFinish(hose), HoseRoot(hose));
                FLEditorColors.WorldArrow(Flat(from), Flat(e.snapPoint), FLEditorColors.Solution, (i + 1).ToString(), dashed: true);
                Mark(FLGizmoItem.Solution);
            }
        }

        // =================================================================== khung màn hình

        static void DrawCameraFrames(FLSegmentSnapshot snap)
        {
            Rect a, b;
            if (snap != null && snap.view916.width > 0) { a = snap.view916; b = snap.view9195; }
            else if (_viewValid) { a = _view916; b = _view9195; }
            else return;
            if (a.width > 0)
            {
                FLEditorColors.WorldRect(a, FLEditorColors.Frame, 2f);
                FLEditorColors.WorldTag(new Vector3(a.center.x, a.yMax), TagFrame916, FLEditorColors.Frame);
                Mark(FLGizmoItem.Frame916);
            }
            if (b.width > 0)
            {
                var dotted = FLEditorColors.Frame; dotted.a *= 0.7f;
                FLEditorColors.WorldRect(b, dotted, 2f, dashed: true);
                // tag inside the bottom edge (the 9:16 tag sits on the top edge)
                Vector3 at = new Vector3(b.center.x, b.yMin);
                FLEditorColors.WorldTag(at + Vector3.up * Px(at) * 0.3f, TagFrame9195, FLEditorColors.Frame);
                Mark(FLGizmoItem.Frame9195);
            }
        }

        /// <summary>Camera rects from the segment settings with the real FLLevelSegment.FitCamera on a hidden camera.</summary>
        static bool ComputeViews(FLSegmentData seg, out Rect r916, out Rect r9195)
        {
            r916 = r9195 = default;
            GameObject camGo = null, segGo = null;
            try
            {
                camGo = new GameObject("__fl_le_fit_cam__") { hideFlags = HideFlags.HideAndDontSave };
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false; cam.orthographic = true;
                camGo.transform.position = new Vector3(0, 0, -50);
                segGo = new GameObject("__fl_le_fit_seg__") { hideFlags = HideFlags.HideAndDontSave };
                var ls = segGo.AddComponent<FLLevelSegment>();
                ls.enabled = false;
                ls.orthoSizeMode = seg.orthoSizeMode;
                ls.cameraOrthosize = seg.cameraOrthosize;
                var bounds = new List<Transform>();
                foreach (var u in seg.cameraBounds) { var v = FLLevelEditSession.ViewOf(u); if (v) bounds.Add(v.transform); }
                ls.cameraBounds = bounds.ToArray();
                ls.targetCamera = cam;
                r916 = Fit(ls, cam, 1242f / 2208f);
                r9195 = Fit(ls, cam, 9f / 19.5f);
                return true;
            }
            catch (Exception e) { FLLevelEditorUtil.LogOnce(e); return false; }
            finally
            {
                if (segGo) Object.DestroyImmediate(segGo);
                if (camGo) Object.DestroyImmediate(camGo);
            }
        }

        static Rect Fit(FLLevelSegment ls, Camera cam, float aspect)
        {
            cam.aspect = aspect;
            ls.FitCamera();
            float h = cam.orthographicSize, w = h * aspect;
            Vector3 c = cam.transform.position;
            return new Rect(c.x - w, c.y - h, 2 * w, 2 * h);
        }

        // =================================================================== điểm đánh dấu, mảnh hỏng

        /// <summary>Pieces without a renderer (spawn points, chữ hướng dẫn, 2 điểm khung...): pink ring + cross + name.
        /// A piece whose definition is gone (E001) gets a red ✕ + name so it can still be found and deleted.</summary>
        static void DrawMarkers(FLSegmentData seg)
        {
            foreach (var p in seg.pieces)
            {
                if (p == null) continue;
                Vector3 pos = Flat(p.position);
                if (!p.piece)
                {
                    FLEditorColors.WorldCross(pos, 0.4f, FLEditorColors.Error, 3f);
                    FLEditorColors.WorldTag(pos + Vector3.up * 0.5f, NameOf(p), FLEditorColors.Error);
                    Mark(FLGizmoItem.Error);
                    continue;
                }
                if (p.piece.IsHose || FLLevelEditorUtil.HasVisual(p.piece)) continue;
                Handles.color = FLEditorColors.Marker;
                Handles.DrawWireDisc(pos, Vector3.forward, 0.4f, 2f);
                Handles.DrawLine(pos + Vector3.left * 0.5f, pos + Vector3.right * 0.5f, 2f);
                Handles.DrawLine(pos + Vector3.down * 0.5f, pos + Vector3.up * 0.5f, 2f);
                FLEditorColors.WorldTag(pos + Vector3.up * 0.55f, NameOf(p), FLEditorColors.Marker);
                Mark(FLGizmoItem.Marker);
            }
        }

        // =================================================================== drag / placing feedback

        static void DrawSnapLine(FLSegmentData seg)
        {
            var info = FLLevelEditTool.LastSnap;
            string mu = FLLevelEditTool.LastSnapMovingUid;
            if (!info.snapped || mu == null) return;
            var moving = FLLevelEditTool.GhostPiece != null && mu == FLLevelEditTool.GhostPiece.uid ? FLLevelEditTool.GhostPiece : seg.Find(mu);
            var target = seg.Find(info.targetUid);
            if (moving == null || target == null) return;
            var mp = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(moving), null);
            if (mp == null || !TryPort(target.uid, info.targetPort, out var b)) return;
            int ai = mp.FindIndex(x => x.index == info.movingPort);
            if (ai < 0) return;
            Vector3 pa = Flat(mp[ai].position), pb = Flat(b.position);
            Handles.color = FLEditorColors.Coupler;
            Handles.DrawLine(pa, pb, 4f);
            FLEditorColors.WorldRing(pb, 0.25f, FLEditorColors.Coupler, 2f);
            FLEditorColors.WorldTag((pa + pb) * 0.5f + Vector3.up * 0.3f, TagWillLink, FLEditorColors.Coupler);
            Mark(FLGizmoItem.SnapPreview);
        }

        static void DrawGhost()
        {
            var g = FLLevelEditTool.GhostPiece;
            if (g == null) return;
            Rect r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(g), new Rect((Vector2)g.position - Vector2.one * 0.5f, Vector2.one));
            FLEditorColors.WorldRect(r, FLEditorColors.Ghost, 2f, dashed: true);
            Mark(FLGizmoItem.Ghost);
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(g), null);
            if (ports == null) return;
            foreach (var wp in ports)
            {
                var pos = Flat(wp.position);
                Handles.color = FLEditorColors.Ghost;
                Handles.DrawLine(pos, pos + (Vector3)(wp.outward * 0.5f), 2f);
                if (wp.hasCoupler) CouplerDot(pos);
            }
        }

        /// <summary>A hose being placed or dragged whose gốc touches no đầu ống: red ✕ + "chưa gắn" at the gốc.</summary>
        static void DrawNotAttached(FLSegmentData seg)
        {
            FLPlacedPiece hose = null;
            var g = FLLevelEditTool.GhostPiece;
            if (g != null && g.piece && g.piece.IsHose) hose = g;
            else if (FLLevelEditTool.IsDragging)
            {
                var p = seg.Find(FLLevelEditSession.Primary);
                if (p != null && p.piece && p.piece.IsHose) hose = p;
            }
            if (hose == null) return;
            var snap = FLLevelEditTool.LastSnap;
            if (snap.snapped && FLLevelEditTool.LastSnapMovingUid == hose.uid) return;
            Vector3 root = Flat(HoseRoot(hose));
            FLEditorColors.WorldCross(root, 0.25f, FLEditorColors.Error, 3f);
            FLEditorColors.WorldTag(root + Vector3.up * 0.35f, TagNotAttached, FLEditorColors.Error);
            Mark(FLGizmoItem.Error);
        }

        // =================================================================== tags (NGUỒN / ĐÍCH always; hover name)

        static void DrawTags(FLSegmentData seg)
        {
            string hover = FLLevelEditTool.HoverUid;
            foreach (var p in seg.pieces)
            {
                if (p == null || !p.piece) continue;
                bool source = p.piece.category == FLPieceCategory.Source, final = _finals.Contains(p.uid);
                if (!source && !final) continue;
                Rect r = RectOf(p);
                Vector3 top = new Vector3(r.center.x, r.yMax);
                if (final) FLEditorColors.WorldTag(top, TagFinal, FLEditorColors.Final);
                else FLEditorColors.WorldTag(top, TagSource, FLEditorColors.Source);
            }
            if (!string.IsNullOrEmpty(hover))
            {
                var h = seg.Find(hover);
                if (h != null)
                {
                    Rect r = RectOf(h);
                    Vector3 top = new Vector3(r.center.x, r.yMax);
                    bool tagged = h.piece && (h.piece.category == FLPieceCategory.Source || _finals.Contains(h.uid));
                    if (tagged) top += Vector3.up * Px(top) * 0.25f;   // above the NGUỒN / ĐÍCH tag
                    string name = NameOf(h);
                    if (IsBackdrop(h) && !FLLevelEditTool.PickBackdrop) name = FLEditorColors.GlyphLock + " " + name;
                    FLEditorColors.WorldTag(top, name, FLEditorColors.Hover);
                }
            }
        }

        // =================================================================== problem pins (✕ Phải sửa / ▲ Nên sửa)

        sealed class Pin
        {
            public Vector3 pos;
            public FLSeverity severity;
            public readonly List<FLValidationMessage> messages = new List<FLValidationMessage>();
        }

        static readonly List<Pin> _pins = new List<Pin>();
        static FLValidationReport _pinReport;
        static bool _pinsDirty = true;
        static readonly Dictionary<int, List<Vector2>> _pinGui = new Dictionary<int, List<Vector2>>();   // SceneView id -> head GUI points
        static int _hoverPin = -1, _hoverPinView;
        const float PinHitPx = 11f;

        static void BuildPins(FLSegmentData seg, FLValidationReport report)
        {
            if (!_pinsDirty && ReferenceEquals(report, _pinReport)) return;
            _pinsDirty = false; _pinReport = report;
            _pins.Clear(); _hoverPin = -1;
            if (report == null) return;
            var byKey = new Dictionary<Vector2Int, Pin>();
            foreach (var m in report.messages)
            {
                if (m == null || m.severity < FLSeverity.Warning) continue;
                if (!PinPositionOf(seg, report, m, out var at)) continue;
                var key = new Vector2Int(Mathf.RoundToInt(at.x * 4f), Mathf.RoundToInt(at.y * 4f));   // same spot (0.25): one pin
                if (!byKey.TryGetValue(key, out var pin)) { pin = new Pin { pos = at, severity = m.severity }; byKey[key] = pin; _pins.Add(pin); }
                if (m.severity > pin.severity) pin.severity = m.severity;
                pin.messages.Add(m);
            }
            foreach (var pin in _pins) pin.messages.Sort((a, b) => b.severity.CompareTo(a.severity));
        }

        /// <summary>message.position, else the message's đầu ống, else the piece centre.</summary>
        static bool PinPositionOf(FLSegmentData seg, FLValidationReport report, FLValidationMessage m, out Vector3 at)
        {
            at = default;
            if (m.hasPosition) { at = Flat(m.position); return true; }
            if (string.IsNullOrEmpty(m.pieceUid)) return false;
            if (m.portIndex >= 0)
            {
                if (report.snapshot != null)
                {
                    var e = report.snapshot.ends.Find(x => x.pieceUid == m.pieceUid && x.portIndex == m.portIndex);
                    if (e != null) { at = Flat(e.position); return true; }
                }
                if (TryPort(m.pieceUid, m.portIndex, out var wp)) { at = Flat(wp.position); return true; }
            }
            var p = seg.Find(m.pieceUid);
            if (p == null) return false;
            at = Flat(RectOf(p).center);
            return true;
        }

        static Vector3 PinHead(Vector3 pos) => pos + Vector3.up * Px(pos) * 0.22f;

        static void DrawPins(SceneView sv, FLSegmentData seg, FLValidationReport report)
        {
            int id = sv ? sv.GetInstanceID() : 0;
            if (!_pinGui.TryGetValue(id, out var gui)) _pinGui[id] = gui = new List<Vector2>();
            gui.Clear();
            if (FLLevelEditSession.Interacting) return;   // positions are stale while dragging
            BuildPins(seg, report);
            for (int i = 0; i < _pins.Count; i++)
            {
                var pin = _pins[i];
                Vector3 head = PinHead(pin.pos);
                float s = Px(pin.pos) * 0.07f;
                bool err = pin.severity >= FLSeverity.Error;
                Color c = FLEditorColors.Severity(pin.severity);
                Handles.color = c;
                Handles.DrawLine(pin.pos, head, 2f);
                FLEditorColors.WorldDot(pin.pos, s * 0.25f, c);
                FLEditorColors.WorldDot(head, s * 1.25f, FLEditorColors.TagBack);
                if (err) FLEditorColors.WorldCross(head, s * 0.6f, c, 3f);
                else FLEditorColors.WorldTriangle(head, s * 0.75f, c);
                Mark(err ? FLGizmoItem.Error : FLGizmoItem.Warning);
                gui.Add(HandleUtility.WorldToGUIPoint(head));
            }
            if (_hoverPin >= 0 && _hoverPin < _pins.Count && _hoverPinView == id)
            {
                var pin = _pins[_hoverPin];
                var sb = new System.Text.StringBuilder();
                int n = Mathf.Min(3, pin.messages.Count);
                for (int k = 0; k < n; k++)
                {
                    var m = pin.messages[k];
                    if (k > 0) sb.Append('\n');
                    sb.Append(FLEditorColors.Glyph(m.severity)).Append(' ').Append(FLLevelEditorUtil.Quiet(() => FLMessageCatalog.Title(seg, m), m.text));
                }
                if (pin.messages.Count > n) sb.Append("\n+ ").Append(pin.messages.Count - n).Append(" việc khác");
                sb.Append("\nBấm: tới chỗ lỗi");
                Vector3 head = PinHead(pin.pos);
                FLEditorColors.WorldTag(head + Vector3.up * Px(head) * 0.1f, sb.ToString(), FLEditorColors.Severity(pin.severity));
            }
        }

        /// <summary>Pulsing pin of "Tới chỗ lỗi" (FLLevelEditorUtil.FrameMessage), 2 s, in the colour of the problem there.</summary>
        static void DrawPulsePin(SceneView sv, FLValidationReport report)
        {
            if (!FLLevelEditorUtil.PinActive) return;
            Vector3 at = Flat(FLLevelEditorUtil.PinPosition);
            FLSeverity sev = FLSeverity.Warning;
            float best = 0.3f;
            foreach (var pin in _pins)
            {
                float d = Vector2.Distance(pin.pos, at);
                if (d <= best) { best = d; sev = pin.severity; }
            }
            Color c = FLEditorColors.Severity(sev);
            double now = EditorApplication.timeSinceStartup;
            float t = (float)(now * 1.5 % 1.0);
            float size = Px(at);
            var ring = c; ring.a = 1f - t;
            FLEditorColors.WorldRing(at, size * (0.12f + 0.25f * t), ring, 3f);
            FLEditorColors.WorldRing(at, size * 0.1f, c, 3f);
            if (sev >= FLSeverity.Error) FLEditorColors.WorldCross(at, size * 0.05f, c, 3f);
            else FLEditorColors.WorldTriangle(at, size * 0.05f, c);
            Mark(sev >= FLSeverity.Error ? FLGizmoItem.Error : FLGizmoItem.Warning);
            if (sv) sv.Repaint();   // keep pulsing until PinUntil
        }

        // ------------------------------------------------------------------- pin input (hover title, click = Tới chỗ lỗi)

        [InitializeOnLoadMethod]
        static void HookInput()
        {
            SceneView.beforeSceneGui -= OnBeforeSceneGui;
            SceneView.beforeSceneGui += OnBeforeSceneGui;
        }

        static int HitPin(SceneView sv, Vector2 mouse)
        {
            if (!sv || !_pinGui.TryGetValue(sv.GetInstanceID(), out var gui)) return -1;
            int best = -1; float bestD = PinHitPx;
            for (int i = 0; i < gui.Count && i < _pins.Count; i++)
            {
                float d = Vector2.Distance(gui[i], mouse);
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        static void OnBeforeSceneGui(SceneView sv)
        {
            if (_pins.Count == 0 || !FLLevelEditSession.IsOpen) { if (_hoverPin >= 0) { _hoverPin = -1; } return; }
            var e = Event.current;
            if (e == null) return;
            switch (e.type)
            {
                case EventType.MouseMove:
                {
                    int h = HitPin(sv, e.mousePosition);
                    int id = sv.GetInstanceID();
                    if (h != _hoverPin || (h >= 0 && id != _hoverPinView)) { _hoverPin = h; _hoverPinView = id; sv.Repaint(); }
                    break;
                }
                case EventType.MouseDown:
                {
                    if (e.button != 0 || e.alt || FLLevelEditTool.Mode != FLEditMode.Select || FLLevelEditSession.Interacting) break;
                    int h = HitPin(sv, e.mousePosition);
                    if (h < 0) break;
                    var m = _pins[h].messages[0];
                    e.Use();
                    FLLevelEditorUtil.FrameMessage(m);
                    FLEditorHooks.ScrollChecklistTo(m);
                    break;
                }
            }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, v.y, 0f);
        static Vector3 Flat(Vector2 v) => new Vector3(v.x, v.y, 0f);
    }
}
