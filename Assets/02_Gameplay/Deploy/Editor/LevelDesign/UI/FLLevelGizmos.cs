using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Scene view drawing of the Level Editor (Repaint only): piece outlines (selection / final / source / messages),
    /// ports and links (validator snapshot when fresh, FLLevelGeometry.PreviewLinks otherwise), hose tube + reach
    /// half-annulus + reachable targets, solution arrows, camera frames (9:16, 9:19.5), markers and the drag snap line.
    /// Nothing here decides gameplay: links / reach come from the validator (runtime) or are labelled as a preview.
    /// </summary>
    public static class FLLevelGizmos
    {
        public static bool ShowSolution;
        public static int SolutionIndex;
        public static bool ShowAllHoseReach;
        public static bool ShowPorts = true;

        static readonly Color Selected = new Color(0.2f, 0.9f, 1f, 1f);
        static readonly Color Final = new Color(1f, 0.78f, 0.1f, 1f);
        static readonly Color Source = new Color(0.25f, 0.5f, 1f, 1f);
        static readonly Color OpenCoupler = new Color(0.2f, 0.95f, 0.3f, 0.95f);
        static readonly Color LinkGrey = new Color(0.75f, 0.75f, 0.75f, 0.9f);
        static readonly Color Ambiguous = new Color(1f, 0.55f, 0.05f, 1f);
        static readonly Color Reach = new Color(0.2f, 0.85f, 1f, 1f);
        static readonly Color HoseTube = new Color(0.1f, 0.65f, 0.15f, 0.9f);

        // ---------------- caches (invalidated by FLLevelEditSession.Version)
        static int _cacheVersion = -1;
        static readonly Dictionary<string, List<FLWorldPort>> _ports = new Dictionary<string, List<FLWorldPort>>();
        static List<FLPreviewLink> _links;
        static Rect _view916, _view9195;
        static bool _viewValid;

        public static Vector2 HoseRoot(FLPlacedPiece p)
        {
            var def = p.piece;
            if (!def || !def.IsHose || def.hose.node == 0) return p.position;
            return FLLevelEditorUtil.Quiet(() => (Vector2)FLLevelGeometry.NodeMatrix(p, def.hose.node).MultiplyPoint3x4(Vector3.zero),
                                           (Vector2)p.position);
        }

        static void Refresh(FLSegmentData seg)
        {
            if (_cacheVersion == FLLevelEditSession.Version) return;
            _cacheVersion = FLLevelEditSession.Version;
            _ports.Clear();
            foreach (var p in seg.pieces)
            {
                if (p == null || !p.piece) continue;
                var list = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
                if (list != null) _ports[p.uid] = list;
            }
            _links = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.PreviewLinks(seg), null);
            string key = ViewKey(seg);
            if (key != _viewKey) { _viewKey = key; _viewValid = ComputeViews(seg, out _view916, out _view9195); }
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

        // =================================================================== entry

        public static void Draw(SceneView sv)
        {
            var seg = FLLevelEditSession.Segment;
            if (seg == null) return;
            Refresh(seg);
            var report = FLLevelEditSession.LastReport;
            bool fresh = FLLevelEditSession.ReportFresh && report != null && report.snapshot != null && !FLLevelEditSession.Interacting;

            var oldZ = Handles.zTest;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            try
            {
                DrawCameraFrames(fresh ? report.snapshot : null);
                DrawOutlines(seg, report);
                DrawHoses(seg, report, fresh);
                if (ShowPorts) { if (fresh) DrawSnapshotPorts(report); else DrawPreviewPorts(seg); }
                if (fresh && ShowSolution) DrawSolution(seg, report);
                DrawMarkers(seg);
                DrawSnapLine(seg);
                DrawGhost();
                DrawLegend(sv, fresh);
            }
            finally { Handles.zTest = oldZ; }
        }

        // =================================================================== outlines

        static void DrawOutlines(FLSegmentData seg, FLValidationReport report)
        {
            var finals = new HashSet<string>();
            foreach (var f in seg.finalConnectors) if (f != null) finals.Add(f.pieceUid);
            foreach (var p in seg.pieces)
            {
                if (p == null || !p.piece) continue;
                var cat = p.piece.category;
                bool sel = FLLevelEditSession.IsSelected(p.uid);
                int sev = FLLevelEditSession.SeverityOf(p.uid);
                bool flow = p.piece.HasPipe || cat == FLPieceCategory.Shower;
                if (!sel && sev < (int)FLSeverity.Warning && !finals.Contains(p.uid) && cat != FLPieceCategory.Source) continue;
                Rect r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(p), Rect.zero);
                if (r.width <= 0 && r.height <= 0) r = new Rect((Vector2)p.position - Vector2.one * 0.5f, Vector2.one);
                if (!sel && !flow && sev < (int)FLSeverity.Warning) continue;
                float inset = 0f;
                if (sev >= (int)FLSeverity.Warning) { RectOutline(r, FLLevelEditorUtil.SeverityColor((FLSeverity)sev), 3f, inset); inset += 0.12f; }
                if (finals.Contains(p.uid)) { RectOutline(r, Final, 3f, inset); inset += 0.12f; }
                if (cat == FLPieceCategory.Source) { RectOutline(r, Source, 3f, inset); inset += 0.12f; }
                if (sel) RectOutline(r, Selected, 2f, -0.12f);
            }
        }

        static void RectOutline(Rect r, Color c, float thick, float inset)
        {
            r = new Rect(r.x + inset, r.y + inset, Mathf.Max(0.01f, r.width - 2 * inset), Mathf.Max(0.01f, r.height - 2 * inset));
            Handles.color = c;
            var a = new Vector3(r.xMin, r.yMin); var b = new Vector3(r.xMax, r.yMin);
            var cc = new Vector3(r.xMax, r.yMax); var d = new Vector3(r.xMin, r.yMax);
            Handles.DrawLine(a, b, thick); Handles.DrawLine(b, cc, thick); Handles.DrawLine(cc, d, thick); Handles.DrawLine(d, a, thick);
        }

        // =================================================================== ports

        static void DrawSnapshotPorts(FLValidationReport report)
        {
            var snap = report.snapshot;
            var openWarn = new HashSet<(string, int)>();
            var ambiguous = new HashSet<(string, int)>();
            foreach (var m in report.messages)
            {
                if (m.code == "W050") openWarn.Add((m.pieceUid, m.portIndex));
                if (m.code == "W053") ambiguous.Add((m.pieceUid, m.portIndex));
            }
            for (int i = 0; i < snap.ends.Count; i++)
            {
                var e = snap.ends[i];
                Vector3 pos = Flat(e.position);
                float size = 0.18f;
                if (e.linkedEnd > i)
                {
                    var o = snap.ends[e.linkedEnd];
                    bool hoseLink = e.isHose || o.isHose;
                    float gap = Vector2.Distance(e.position, o.position);
                    bool warn = !hoseLink && (gap > FLLevelGeometry.GapWarnMax || gap < FLLevelGeometry.GapWarnMin);
                    Handles.color = hoseLink ? new Color(0.3f, 0.9f, 0.9f, 0.8f) : warn ? new Color(1f, 0.85f, 0.1f) : LinkGrey;
                    Handles.DrawLine(pos, Flat(o.position), warn ? 3f : 2f);
                    if (!hoseLink) Label((pos + Flat(o.position)) * 0.5f, gap.ToString("0.00"), warn);
                }
                if (e.openCoupler)
                {
                    Handles.color = OpenCoupler;
                    Handles.DrawSolidDisc(pos, Vector3.forward, size);
                }
                else if (e.linkedEnd < 0 && !e.isHose)
                {
                    Handles.color = new Color(0.6f, 0.6f, 0.6f, 0.7f);
                    Handles.DrawWireDisc(pos, Vector3.forward, size * 0.7f);
                }
                if (openWarn.Contains((e.pieceUid, e.portIndex))) Cross(pos, 0.3f, new Color(1f, 0.2f, 0.2f));
                if (ambiguous.Contains((e.pieceUid, e.portIndex)))
                {
                    Handles.color = Ambiguous;
                    Handles.DrawWireDisc(pos, Vector3.forward, 0.35f, 2f);
                }
            }
        }

        static void DrawPreviewPorts(FLSegmentData seg)
        {
            var linked = new HashSet<(string, int)>();
            if (_links != null)
                foreach (var l in _links)
                {
                    linked.Add((l.aUid, l.aPort)); linked.Add((l.bUid, l.bPort));
                    if (!TryPort(l.aUid, l.aPort, out var a) || !TryPort(l.bUid, l.bPort, out var b)) continue;
                    bool warn = l.gap > FLLevelGeometry.GapWarnMax || l.gap < FLLevelGeometry.GapWarnMin;
                    Handles.color = warn ? new Color(1f, 0.85f, 0.1f) : LinkGrey;
                    Vector3 pa = new Vector3(a.position.x, a.position.y), pb = new Vector3(b.position.x, b.position.y);
                    Handles.DrawLine(pa, pb, 2f);
                    Label((pa + pb) * 0.5f, l.gap.ToString("0.00"), warn);
                    if (l.ambiguous) { Handles.color = Ambiguous; Handles.DrawWireDisc(pa, Vector3.forward, 0.35f, 2f); }
                }
            foreach (var kv in _ports)
            {
                var p = seg.Find(kv.Key);
                bool hose = p != null && p.piece && p.piece.IsHose;
                foreach (var wp in kv.Value)
                {
                    if (linked.Contains((kv.Key, wp.index)) || hose) continue;
                    var pos = new Vector3(wp.position.x, wp.position.y);
                    Handles.color = wp.hasCoupler ? OpenCoupler : new Color(0.6f, 0.6f, 0.6f, 0.7f);
                    Handles.DrawWireDisc(pos, Vector3.forward, 0.18f, 2f);   // hollow = preview
                }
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
                Handles.color = HoseTube;
                Handles.DrawAAPolyLine(8f, new Vector3(root.x, root.y), new Vector3(rr.x, rr.y), new Vector3(finish.x, finish.y));
                Handles.color = Color.white;
                Handles.DrawSolidDisc(new Vector3(finish.x, finish.y), Vector3.forward, 0.12f);

                bool sel = FLLevelEditSession.IsSelected(p.uid);
                if (!sel && !ShowAllHoseReach) continue;
                FLHoseReach reach = null;
                if (fresh && report.solve != null) reach = report.solve.reach.Find(h => h.hoseUid == p.uid);
                Vector2 wallOut; float min, max, bound; Vector2 center;
                if (reach != null) { center = reach.root; wallOut = reach.wallOut; min = reach.minOffset; max = reach.maxDrag; bound = reach.boundAngle; }
                else
                {
                    center = root;
                    wallOut = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseWallOut(p), Vector2.right);
                    min = p.hose.minOffsetFromStart; max = Mathf.Max(min, p.hose.maxDragDistance); bound = p.hose.boundAngle;
                }
                DrawReachArea(center, wallOut, min, max, bound, sel ? 1f : 0.5f);
                if (reach != null) DrawReachTargets(report, reach);
            }
        }

        static void DrawReachArea(Vector2 c, Vector2 wallOut, float min, float max, float bound, float alpha)
        {
            if (wallOut.sqrMagnitude < 1e-6f) return;
            wallOut.Normalize();
            Vector3 center = new Vector3(c.x, c.y);
            Vector3 from = Quaternion.Euler(0, 0, -(90f + bound)) * (Vector3)wallOut;
            float sweep = 180f + 2f * bound;
            Handles.color = new Color(Reach.r, Reach.g, Reach.b, 0.07f * alpha);
            Handles.DrawSolidArc(center, Vector3.forward, from, sweep, max);
            Handles.color = new Color(Reach.r, Reach.g, Reach.b, 0.8f * alpha);
            Handles.DrawWireArc(center, Vector3.forward, from, sweep, max, 2f);
            Handles.DrawWireArc(center, Vector3.forward, from, sweep, min, 1.5f);
            Vector3 to = Quaternion.Euler(0, 0, sweep) * from;
            Handles.DrawLine(center + from * min, center + from * max, 1.5f);
            Handles.DrawLine(center + to * min, center + to * max, 1.5f);
        }

        static void DrawReachTargets(FLValidationReport report, FLHoseReach reach)
        {
            var snap = report.snapshot;
            foreach (var t in reach.targets)
            {
                if (!t.reachable) continue;
                var e = snap.ends.Find(x => x.pieceUid == t.pieceUid && x.portIndex == t.portIndex);
                if (e == null) continue;
                Vector3 sp = Flat(e.snapPoint);
                Handles.color = t.marginal ? new Color(1f, 0.85f, 0.2f, 0.9f) : new Color(0.3f, 1f, 0.4f, 0.9f);
                if (t.marginal) DottedCircle(sp, FLConstants.HoseSnapDistance);
                else Handles.DrawWireDisc(sp, Vector3.forward, FLConstants.HoseSnapDistance, 1.5f);
                Label(sp, $"{t.distance:0.00} (lệch {t.miss:0.00})", t.marginal);
            }
        }

        static void DrawSolution(FLSegmentData seg, FLValidationReport report)
        {
            var solve = report.solve;
            if (solve == null || solve.solutions.Count == 0) return;
            int k = Mathf.Clamp(SolutionIndex, 0, solve.solutions.Count - 1);
            foreach (var a in solve.solutions[k])
            {
                var hose = seg.Find(a.hoseUid);
                var e = report.snapshot.ends.Find(x => x.pieceUid == a.targetPieceUid && x.portIndex == a.targetPortIndex);
                if (hose == null || e == null) continue;
                Vector2 from = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseRestFinish(hose), HoseRoot(hose));
                Arrow(new Vector3(from.x, from.y), Flat(e.snapPoint), new Color(1f, 0.4f, 1f, 1f));
            }
        }

        // =================================================================== camera

        static void DrawCameraFrames(FLSegmentSnapshot snap)
        {
            Rect a, b;
            if (snap != null && snap.view916.width > 0) { a = snap.view916; b = snap.view9195; }
            else if (_viewValid) { a = _view916; b = _view9195; }
            else return;
            RectOutline(a, new Color(1f, 1f, 1f, 0.9f), 2f, 0f);
            Handles.color = new Color(1f, 1f, 1f, 0.6f);
            var c = new[] { new Vector3(b.xMin, b.yMin), new Vector3(b.xMax, b.yMin), new Vector3(b.xMax, b.yMax), new Vector3(b.xMin, b.yMax) };
            for (int i = 0; i < 4; i++) Handles.DrawDottedLine(c[i], c[(i + 1) % 4], 4f);
            Label(new Vector3(a.xMin, a.yMax), " 9:16", false);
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

        // =================================================================== misc

        static void DrawMarkers(FLSegmentData seg)
        {
            foreach (var p in seg.pieces)
            {
                if (p == null || p.piece && p.piece.IsHose || FLLevelEditorUtil.HasVisual(p.piece)) continue;
                Vector3 pos = Flat(p.position);
                bool sel = FLLevelEditSession.IsSelected(p.uid);
                Handles.color = sel ? Selected : new Color(1f, 0.5f, 0.9f, 0.9f);
                Handles.DrawWireDisc(pos, Vector3.forward, 0.4f, 2f);
                Handles.DrawLine(pos + Vector3.left * 0.5f, pos + Vector3.right * 0.5f);
                Handles.DrawLine(pos + Vector3.down * 0.5f, pos + Vector3.up * 0.5f);
                Label(pos + new Vector3(0.45f, 0.45f), p.piece && !string.IsNullOrEmpty(p.piece.displayName) ? p.piece.displayName : FLLevelEditorUtil.PieceLabel(p), sel);
            }
        }

        static void DrawSnapLine(FLSegmentData seg)
        {
            var info = FLLevelEditTool.LastSnap;
            string mu = FLLevelEditTool.LastSnapMovingUid;
            if (!info.snapped || mu == null) return;
            var moving = FLLevelEditTool.GhostPiece != null && mu == FLLevelEditTool.GhostPiece.uid ? FLLevelEditTool.GhostPiece : seg.Find(mu);
            var target = seg.Find(info.targetUid);
            if (moving == null || target == null) return;
            var mp = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(moving), null);
            var tp = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(target), null);
            if (mp == null || tp == null) return;
            var a = mp.Find(x => x.index == info.movingPort); var b = tp.Find(x => x.index == info.targetPort);
            Vector3 pa = new Vector3(a.position.x, a.position.y), pb = new Vector3(b.position.x, b.position.y);
            Handles.color = new Color(1f, 0.95f, 0.2f, 1f);
            Handles.DrawLine(pa, pb, 3f);
            Handles.DrawWireDisc(pb, Vector3.forward, 0.25f, 2f);
            Label((pa + pb) * 0.5f, $"khe {info.gap:0.00}", false);
        }

        static void DrawGhost()
        {
            var g = FLLevelEditTool.GhostPiece;
            if (g == null) return;
            Rect r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(g), new Rect((Vector2)g.position - Vector2.one * 0.5f, Vector2.one));
            RectOutline(r, new Color(0.4f, 1f, 0.6f, 0.9f), 2f, 0f);
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(g), null);
            if (ports == null) return;
            foreach (var wp in ports)
            {
                Handles.color = wp.hasCoupler ? OpenCoupler : LinkGrey;
                var pos = new Vector3(wp.position.x, wp.position.y);
                Handles.DrawWireDisc(pos, Vector3.forward, 0.18f, 2f);
                Handles.DrawLine(pos, pos + (Vector3)(wp.outward * 0.5f), 2f);
            }
        }

        static GUIStyle _legend;
        static void DrawLegend(SceneView sv, bool fresh)
        {
            _legend ??= new GUIStyle(EditorStyles.helpBox) { fontSize = 10, richText = true };
            string status = fresh ? "Cổng / nối: theo lần kiểm tra mới nhất"
                : FLLevelEditSession.ValidationStatus ?? "Cổng / nối: <i>xem trước</i> (chưa kiểm tra lại)";
            string text = $"{status}\n<color=#33F24D>●</color> đầu nối ống mềm còn trống   <color=#FFC71A>■</color> ống đích   <color=#4080FF>■</color> bồn nguồn   <color=#FF3333>✕</color> đầu ống hở";
            Handles.BeginGUI();
            var size = _legend.CalcSize(new GUIContent(text));
            GUI.Label(new Rect(8, sv.position.height - size.y - 36, size.x + 8, size.y + 2), text, _legend);
            Handles.EndGUI();
        }

        static GUIStyle _label, _labelWarn;
        static void Label(Vector3 pos, string text, bool warn)
        {
            _label ??= new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.white } };
            _labelWarn ??= new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = new Color(1f, 0.85f, 0.1f) } };
            Handles.Label(pos, text, warn ? _labelWarn : _label);
        }

        static void Cross(Vector3 p, float s, Color c)
        {
            Handles.color = c;
            Handles.DrawLine(p + new Vector3(-s, -s), p + new Vector3(s, s), 3f);
            Handles.DrawLine(p + new Vector3(-s, s), p + new Vector3(s, -s), 3f);
        }

        static void DottedCircle(Vector3 c, float r)
        {
            const int n = 32;
            for (int i = 0; i < n; i += 2)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Handles.DrawLine(c + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * r, c + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * r, 1.5f);
            }
        }

        static void Arrow(Vector3 a, Vector3 b, Color c)
        {
            Handles.color = c;
            Handles.DrawLine(a, b, 3f);
            Vector3 d = (b - a); if (d.sqrMagnitude < 1e-6f) return;
            d.Normalize();
            Vector3 n = new Vector3(-d.y, d.x);
            Handles.DrawLine(b, b - d * 0.6f + n * 0.3f, 3f);
            Handles.DrawLine(b, b - d * 0.6f - n * 0.3f, 3f);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, v.y, 0f);
    }
}
