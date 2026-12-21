using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FlowLegend.LevelDesign.EditorTools
{
    public enum FLSeverity { Info = 0, Warning = 1, Error = 2 }

    [Serializable]
    public sealed class FLValidationMessage
    {
        public FLSeverity severity;
        public string code;
        /// <summary>Variant of a shared code ("" = the code alone). Additive (B2): codes and texts are unchanged.
        /// Values: FLLevelValidator.Kind* constants. Catalog key = code or "code:kind" (FLMessageCatalog.Key).</summary>
        public string kind = "";
        public string text;                 // Vietnamese, ready to show
        public int segmentIndex;
        public string pieceUid = "";        // "" = segment-level
        public int portIndex = -1;
        public string otherPieceUid = "";   // e.g. target / overlapping piece
        public int otherPortIndex = -1;
        public bool hasPosition;
        public Vector3 position;            // segment-local world position for framing
    }

    public sealed class FLHoseAssignment { public string hoseUid, targetPieceUid; public int targetPortIndex; }
    public sealed class FLReachTarget { public string pieceUid; public int portIndex; public float distance, miss; public bool reachable, marginal; }
    public sealed class FLHoseReach { public string hoseUid; public Vector3 root; public Vector2 wallOut; public float minOffset, maxDrag, boundAngle; public List<FLReachTarget> targets = new List<FLReachTarget>(); }

    public sealed class FLSolveResult
    {
        public bool solvable, winsWithoutHoses, truncated;
        public int solutionCount, combinationsTried, minHosesNeeded = -1;
        public int minimalSolutionCount;    // lane-1 addition: solutions with no winning proper subset
        public List<List<FLHoseAssignment>> solutions = new List<List<FLHoseAssignment>>();   // minimal first, max 20
        public List<string> hosesUnusedInAllSolutions = new List<string>();
        public List<FLHoseReach> reach = new List<FLHoseReach>();

        // ---- B12: the ONE solution count every UI shows ("Giải được n cách", I032, checklist, top bar, Xem cách giải).
        // solutionCount counts every winning hose combination (supersets of a minimal one included) and is NOT shown.

        /// <summary>Number of cách giải shown to the GD: minimal solutions (no winning proper subset); 0 when not solvable.</summary>
        public int ShownSolutionCount => solvable ? minimalSolutionCount : 0;
        /// <summary>How many of the shown cách giải are listed in <see cref="solutions"/> (minimal first, list max 20):
        /// the "Xem cách giải" picker cycles 0 .. ShownSolutionsListed - 1.</summary>
        public int ShownSolutionsListed => Math.Min(ShownSolutionCount, solutions.Count);
        /// <summary>True when the count may be too low (W034: the solver stopped early).</summary>
        public bool CountMayBeLow => truncated;
    }

    public sealed class FLValidationReport
    {
        public int segmentIndex;
        public List<FLValidationMessage> messages = new List<FLValidationMessage>();
        public FLSolveResult solve;                 // null if the build failed
        public FLSegmentSnapshot snapshot;          // null if the build failed
        public double millis;
        public bool HasErrors => messages.Exists(m => m.severity == FLSeverity.Error);
        public int Count(FLSeverity s) => messages.FindAll(m => m.severity == s).Count;
    }

    public sealed class FLValidationOptions { public bool solve = true; public int maxStates = 200000; }

    /// <summary>
    /// Validation of a level segment: data checks on the asset, then a logic-only build (runtime FLLevelSegment.Start:
    /// BuildEnds, SetupHose, LinkStaticEnds, RefreshConnectorVisuals), a snapshot, the solver and the rules (codes in design §6.4).
    /// </summary>
    public static class FLLevelValidator
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string N2(float f) => f.ToString("0.00", Inv);

        public static FLValidationReport ValidateSegment(FLLevelData level, int segmentIndex, FLValidationOptions options = null)
        {
            options ??= new FLValidationOptions();
            var sw = Stopwatch.StartNew();
            var rep = new FLValidationReport { segmentIndex = segmentIndex };
            if (!level || segmentIndex < 0 || segmentIndex >= level.segments.Count)
            {
                Msg(rep, FLSeverity.Error, "E003", "Tham chiếu đoạn bị hỏng.", kind: KindRefSegment);
                return rep;
            }
            var seg = level.segments[segmentIndex];
            bool fatal = DataChecks(seg, rep);
            if (!fatal)
            {
                var log = new List<string>();
                FLBuiltSegment b = null;
                try
                {
                    b = FLLevelSceneBuilder.BuildLogicPreview(seg, log);
                    if (b == null) Msg(rep, FLSeverity.Error, "E003", "Không dựng được đoạn: " + string.Join("; ", log.Where(l => l.StartsWith("ERROR")).Take(3)), kind: KindBuildFailed);
                    else rep.snapshot = FLSegmentSnapshot.Capture(b);
                }
                catch (Exception e) { Msg(rep, FLSeverity.Error, "E003", "Lỗi khi dựng đoạn: " + e.Message, kind: KindBuildFailed); Debug.LogException(e); }
                finally { b?.Dispose(); }
                if (rep.snapshot != null) SnapshotRules(seg, rep, options);
            }
            rep.millis = sw.Elapsed.TotalMilliseconds;
            return rep;
        }

        /// <summary>+ level rules (W070).</summary>
        public static List<FLValidationReport> ValidateLevel(FLLevelData level, FLValidationOptions options = null)
        {
            var l = new List<FLValidationReport>();
            if (!level) return l;
            for (int i = 0; i < level.segments.Count; i++) l.Add(ValidateSegment(level, i, options));
            var dup = level.segments.GroupBy(s => s?.name ?? "").Where(g => g.Count() > 1).Select(g => g.Key);
            foreach (var name in dup)
                for (int i = 0; i < level.segments.Count; i++)
                    if ((level.segments[i]?.name ?? "") == name) Msg(l[i], FLSeverity.Warning, "W070", $"Tên đoạn trùng: {name}.");
            return l;
        }

        /// <summary>B12: shown solution count of a report (FLSolveResult.ShownSolutionCount); -1 = not known (no report, build
        /// failed or solver off).</summary>
        public static int SolutionCount(FLValidationReport r) => r?.solve != null ? r.solve.ShownSolutionCount : -1;

        /// <summary>B12: GD summary line of the solver, same count everywhere: "Giải được 2 cách · cần 1 ống mềm",
        /// "Giải được ít nhất 20 cách · ..." (truncated), "Chưa có cách giải", "" when not known.</summary>
        public static string SolutionSummary(FLValidationReport r) => SolutionSummary(r?.solve);

        /// <summary>Same line for a solver result alone (integration: the checklist formats FLSolveResult).</summary>
        public static string SolutionSummary(FLSolveResult s)
        {
            if (s == null) return "";
            if (!s.solvable) return s.truncated ? "Chưa tìm thấy cách giải (máy chưa thử hết)" : "Chưa có cách giải";
            string n = (s.truncated ? "ít nhất " : "") + s.ShownSolutionCount.ToString(Inv);
            return $"Giải được {n} cách · cần {Math.Max(0, s.minHosesNeeded).ToString(Inv)} ống mềm";
        }

        // ------------------------------------------------------------------ helpers

        // B2 variant keys of shared codes (FLValidationMessage.kind)
        public const string KindRefSegment = "ref_segment", KindBuildFailed = "build_failed", KindDupUid = "dup_uid", KindOrderMismatch = "order_mismatch",
                            KindRefFinal = "ref_final", KindRefCamera = "ref_camera", KindRefTutorial = "ref_tutorial", KindRefOverride = "ref_override",
                            KindDataOther = "data_other", KindMissingShower = "missing_shower", KindMissingRoom = "missing_room",
                            KindMissingFloor = "missing_floor", KindMissingPlumber = "missing_plumber", KindMissingGirl = "missing_girl";

        static FLValidationMessage Msg(FLValidationReport r, FLSeverity s, string code, string text, string uid = "", int port = -1, Vector3? pos = null,
                                       string other = "", int otherPort = -1, string kind = "")
        {
            var m = new FLValidationMessage
            {
                severity = s, code = code, kind = kind ?? "", text = text, segmentIndex = r.segmentIndex, pieceUid = uid ?? "", portIndex = port,
                otherPieceUid = other ?? "", otherPortIndex = otherPort, hasPosition = pos.HasValue, position = pos ?? Vector3.zero
            };
            r.messages.Add(m);
            return m;
        }

        static string NameOf(FLSegmentData seg, string uid) => seg.Find(uid)?.nodeName ?? uid;

        static Vector3 PosOf(FLSegmentData seg, string uid)
        {
            var p = seg.Find(uid);
            return p != null ? (Vector3)FLLevelGeometry.PieceMatrix(p).GetColumn(3) : Vector3.zero;
        }

        // ------------------------------------------------------------------ data checks (E001-E003, E090, W080, W082, I091)

        static bool DataChecks(FLSegmentData seg, FLValidationReport r)
        {
            bool fatal = false;
            var uids = new HashSet<string>();
            foreach (var p in seg.pieces)
            {
                if (p == null) continue;
                if (!p.piece) { Msg(r, FLSeverity.Error, "E001", $"Mảnh {p.nodeName} mất định nghĩa (piece library).", p.uid, -1, p.position); fatal = true; }
                if (string.IsNullOrEmpty(p.uid) || !uids.Add(p.uid)) { Msg(r, FLSeverity.Error, "E002", $"Mã mảnh trùng / rỗng: {p.nodeName}.", p.uid, kind: KindDupUid); fatal = true; }
            }
            if (!fatal)
            {
                var errs = FLLevelExpander.Check(seg);
                if (errs.Any(e => e.StartsWith("pipeOrder") || e.StartsWith("hoseOrder")))
                {
                    Msg(r, FLSeverity.Error, "E002", "Thứ tự ống không khớp danh sách mảnh.", kind: KindOrderMismatch);
                    fatal = true;
                }
                foreach (var e in errs.Where(e => e.StartsWith("final") || e.StartsWith("camera bounds") || e.StartsWith("tutorial") || e.Contains("override")))
                {
                    string what = e.StartsWith("final") ? "ống đích" : e.StartsWith("camera") ? "biên camera" : e.StartsWith("tutorial") ? "chữ hướng dẫn" : "override";
                    string kind = e.StartsWith("final") ? KindRefFinal : e.StartsWith("camera") ? KindRefCamera : e.StartsWith("tutorial") ? KindRefTutorial : KindRefOverride;
                    Msg(r, FLSeverity.Error, "E003", $"Tham chiếu {what} bị hỏng.", kind: kind);
                    fatal = true;
                }
                if (!fatal && errs.Count > 0) { foreach (var e in errs) Msg(r, FLSeverity.Error, "E003", e, kind: KindDataOther); fatal = true; }
            }
            if (seg.orthoSizeMode == FLLevelSegment.OrthoSizeMode.Bounds && seg.cameraBounds.Count(u => seg.Find(u) != null) < 2)
            { Msg(r, FLSeverity.Error, "E090", "Chế độ camera Bounds cần 2 điểm CameraBounds."); fatal = true; }

            bool Has(Func<FLPlacedPiece, bool> f) => seg.pieces.Any(p => p?.piece && f(p));
            if (!Has(p => p.piece.category == FLPieceCategory.Shower)) Msg(r, FLSeverity.Warning, "W080", "Thiếu vòi sen.", kind: KindMissingShower);
            if (!Has(p => p.piece.category == FLPieceCategory.Room)) Msg(r, FLSeverity.Warning, "W080", "Thiếu phòng tắm.", kind: KindMissingRoom);
            if (!Has(p => p.piece.category == FLPieceCategory.Floor)) Msg(r, FLSeverity.Warning, "W080", "Thiếu sàn.", kind: KindMissingFloor);
            if (!Has(p => p.piece.id == "PlumberSpawnPoint")) Msg(r, FLSeverity.Warning, "W082", "Thiếu nhân vật thợ.", kind: KindMissingPlumber);
            if (!Has(p => p.piece.id == "GirlTransform"))
            {
                // P2 / P3 of the original game carry the older GirlSpawnPoint marker instead (kept 1:1 by the import)
                var legacy = seg.pieces.FirstOrDefault(p => p?.piece && p.piece.id == "GirlSpawnPoint");
                if (legacy != null)
                    Msg(r, FLSeverity.Info, "I083", "Cô gái dùng điểm cũ GirlSpawnPoint (như bản gốc): bản dựng hiện chỉ sinh nhân vật ở GirlTransform. Level mới hãy dùng mảnh \"Cô gái\".", legacy.uid);
                else Msg(r, FLSeverity.Warning, "W082", "Thiếu nhân vật cô gái.", kind: KindMissingGirl);
            }
            foreach (var p in seg.pieces)
                if (p?.overrides != null && p.overrides.Count > 0)
                    Msg(r, FLSeverity.Info, "I091", $"{p.nodeName} có {p.overrides.Count} override từ bản gốc.", p.uid);
            return fatal;
        }

        // ------------------------------------------------------------------ snapshot rules

        static bool OnScreen(Rect view, Vector2 p) => view.width > 0f && view.Contains(p);

        static void SnapshotRules(FLSegmentData seg, FLValidationReport r, FLValidationOptions options)
        {
            var s = r.snapshot;
            var view = s.view916;
            // sources / finals
            if (!s.pipes.Any(p => p.isSource)) Msg(r, FLSeverity.Error, "E010", "Chưa có bồn nước (nguồn).");
            bool anyFinal = s.pipes.Any(p => p.isFinal);
            if (seg.finalConnectors.Count == 0 || !anyFinal) Msg(r, FLSeverity.Error, "E011", "Chưa chọn ống đích (ống đổ ra vòi sen).");
            foreach (var p in s.pipes.Where(p => p.isFinal && p.isHose)) Msg(r, FLSeverity.Error, "E012", "Ống đích không được là ống mềm.", p.uid);

            // hoses
            foreach (var h in s.hoses)
            {
                var pos = h.root;
                if (h.fixedLinkedEnd < 0) { Msg(r, FLSeverity.Error, "E020", $"Ống mềm {NameOf(seg, h.uid)} chưa gắn vào đầu ống nào.", h.uid, -1, pos); continue; }
                var le = s.ends[h.fixedLinkedEnd];
                float ang = Vector2.Angle(h.wallOut, le.outward);
                if (ang > 10f) Msg(r, FLSeverity.Warning, "W021", $"Ống mềm {NameOf(seg, h.uid)} không thẳng hướng với đầu ống.", h.uid, -1, pos, le.pieceUid, le.portIndex);
            }

            // solver
            if (options.solve)
            {
                r.solve = FLLevelSolver.Solve(s, options.maxStates);
                var sv = r.solve;
                bool canWin = s.pipes.Any(p => p.isSource) && anyFinal;
                if (canWin && !sv.solvable) Msg(r, FLSeverity.Error, "E030", "Không có cách nối nào đưa nước tới đích.");
                if (sv.winsWithoutHoses) Msg(r, FLSeverity.Error, "E031", "Level tự thắng khi chưa nối ống mềm nào.");
                if (sv.solvable) Msg(r, FLSeverity.Info, "I032", $"Giải được: {sv.minimalSolutionCount} cách, cần tối thiểu {sv.minHosesNeeded} ống mềm.");
                if (sv.solvable) foreach (var u in sv.hosesUnusedInAllSolutions) Msg(r, FLSeverity.Info, "I033", $"Ống mềm {NameOf(seg, u)} không dùng trong lời giải nào.", u);
                if (sv.truncated) Msg(r, FLSeverity.Warning, "W034", "Quá nhiều tổ hợp, kết quả chưa đầy đủ.");
                for (int hi = 0; hi < s.hoses.Count; hi++)
                {
                    var h = s.hoses[hi];
                    if (h.fixedLinkedEnd >= 0 && !sv.reach[hi].targets.Any(t => t.reachable))
                        Msg(r, FLSeverity.Warning, "W040", $"Ống mềm {NameOf(seg, h.uid)} không với tới đầu nối nào.", h.uid, -1, h.root);
                }
                // per-assignment checks on the minimal solutions
                int minimal = Math.Min(sv.minimalSolutionCount, sv.solutions.Count);
                var seen = new HashSet<string>();
                for (int k = 0; k < minimal; k++)
                    foreach (var a in sv.solutions[k])
                    {
                        int hi = s.hoses.FindIndex(x => x.uid == a.hoseUid);
                        int ei = s.ends.FindIndex(x => x.pieceUid == a.targetPieceUid && x.portIndex == a.targetPortIndex);
                        if (hi < 0 || ei < 0 || !seen.Add(a.hoseUid + ">" + ei)) continue;
                        var h = s.hoses[hi];
                        var t = FLLevelSolver.Reach(s, h, ei, out var off);
                        if (t.marginal)
                            Msg(r, FLSeverity.Info, "I041", $"{NameOf(seg, a.hoseUid)} → {NameOf(seg, a.targetPieceUid)} sát giới hạn (lệch {N2(t.miss)}/{N2(FLConstants.HoseSnapDistance)}).",
                                a.hoseUid, -1, s.ends[ei].snapPoint, a.targetPieceUid, a.targetPortIndex);
                        var finger = FLLevelSolver.FingerFor(h, off);
                        if (view.width > 0f && !view.Contains(finger))
                            Msg(r, FLSeverity.Warning, "W042", $"Phải kéo ngón tay ra ngoài màn hình để nối {NameOf(seg, a.hoseUid)}.", a.hoseUid, -1, finger, a.targetPieceUid, a.targetPortIndex);
                    }
            }

            // open ends (W050 / I051)
            var usedEnds = new HashSet<int>();
            if (r.solve != null)
                foreach (var sol in r.solve.solutions)
                    foreach (var a in sol)
                    {
                        int ei = s.ends.FindIndex(x => x.pieceUid == a.targetPieceUid && x.portIndex == a.targetPortIndex);
                        if (ei >= 0) usedEnds.Add(ei);
                    }
            var reachable = new HashSet<(string, int)>();
            if (r.solve != null) foreach (var hr in r.solve.reach) foreach (var t in hr.targets) if (t.reachable) reachable.Add((t.pieceUid, t.portIndex));
            for (int i = 0; i < s.ends.Count; i++)
            {
                var e = s.ends[i];
                // only shown couplers spray (FLLevelSegment.UpdateFlowFx); coupler-less quirk ends (KeyPipe pair) never do
                // the final pipe's free end is the outlet that pours into the shower: open by design
                bool finalPipe = e.pipeIndex >= 0 && e.pipeIndex < s.pipes.Count && s.pipes[e.pipeIndex].isFinal;
                if (e.isHose || !e.openCoupler || e.isFinal || finalPipe || usedEnds.Contains(i) || reachable.Contains((e.pieceUid, e.portIndex))) continue;
                if (OnScreen(view, e.position))
                    Msg(r, FLSeverity.Warning, "W050", $"Đầu ống hở tại {NameOf(seg, e.pieceUid)} cổng {e.portIndex}.", e.pieceUid, e.portIndex, e.position);
                else
                    Msg(r, FLSeverity.Info, "I051", $"Đầu ống hở ngoài màn hình (trang trí): {NameOf(seg, e.pieceUid)} cổng {e.portIndex}.", e.pieceUid, e.portIndex, e.position);
            }

            // joints (W052 / W053 / W054)
            var nearMissPairs = new HashSet<(string, string)>();   // reported by W054: W060 would repeat the same problem
            for (int i = 0; i < s.ends.Count; i++)
            {
                var a = s.ends[i];
                if (a.isHose) continue;
                if (a.linkedEnd > i && !s.ends[a.linkedEnd].isHose)
                {
                    float gap = Vector2.Distance(a.position, s.ends[a.linkedEnd].position);
                    if (gap > FLLevelGeometry.GapWarnMax || gap < FLLevelGeometry.GapWarnMin)
                        Msg(r, FLSeverity.Warning, "W052", $"Khe nối {N2(gap)} sát giới hạn {N2(FLConstants.PipeLinkDistance)}.", a.pieceUid, a.portIndex, a.position, s.ends[a.linkedEnd].pieceUid, s.ends[a.linkedEnd].portIndex);
                }
                int cands = 0;
                for (int j = 0; j < s.ends.Count; j++)
                {
                    var b = s.ends[j];
                    if (j == i || b.isHose || b.pipeIndex == a.pipeIndex) continue;
                    float d = Vector2.Distance(a.position, b.position);
                    if (d < FLConstants.PipeLinkDistance) cands++;
                    else if (j > i && a.linkedEnd < 0 && b.linkedEnd < 0 && d < 0.8f && Vector2.Dot(a.outward, b.outward) < -0.7f)
                    {
                        nearMissPairs.Add((a.pieceUid ?? "", b.pieceUid ?? "")); nearMissPairs.Add((b.pieceUid ?? "", a.pieceUid ?? ""));
                        Msg(r, FLSeverity.Warning, "W054", $"Hai đầu ống gần nhau nhưng KHÔNG nối (khe {N2(d)}).", a.pieceUid, a.portIndex, a.position, b.pieceUid, b.portIndex);
                    }
                }
                if (cands >= 2) Msg(r, FLSeverity.Warning, "W053", "Đầu ống có 2 đầu khác trong tầm nối: kết quả phụ thuộc thứ tự.", a.pieceUid, a.portIndex, a.position);
            }

            // footprints (W060 / W061)
            // Hoses are flexible and sit on the pipe end they start from: no footprint check. Pieces joined end-to-end
            // overlap by their couplers (AABBs of bends / T pieces even more), so linked pairs are not reported either.
            var flow = seg.pieces.Where(p => p?.piece && p.piece.HasPipe && !p.piece.IsHose).ToList();
            var linkedPairs = new HashSet<(string, string)>();
            foreach (var e in s.ends)
                if (e.linkedEnd >= 0 && !string.IsNullOrEmpty(e.pieceUid))
                {
                    string o = s.ends[e.linkedEnd].pieceUid ?? "";
                    linkedPairs.Add((e.pieceUid, o)); linkedPairs.Add((o, e.pieceUid));
                }
            var rects = flow.Select(p => Inset(FLLevelGeometry.WorldFootprint(p), 0.5f)).ToList();
            for (int i = 0; i < flow.Count; i++)
            {
                var full = FLLevelGeometry.WorldFootprint(flow[i]);
                // off-screen pieces cannot affect play (the originals continue pipes past the screen edge as decor)
                if (view.width > 0f && !view.Overlaps(full))
                    Msg(r, FLSeverity.Info, "W061", $"{flow[i].nodeName} nằm ngoài màn hình.", flow[i].uid, -1, full.center);
                for (int j = i + 1; j < flow.Count; j++)
                {
                    if (linkedPairs.Contains((flow[i].uid, flow[j].uid)) || nearMissPairs.Contains((flow[i].uid, flow[j].uid))) continue;
                    float area = OverlapArea(rects[i], rects[j]);
                    if (area > 0.25f)
                        Msg(r, FLSeverity.Warning, "W060", $"{flow[i].nodeName} chồng lên {flow[j].nodeName}.", flow[i].uid, -1, rects[i].center, flow[j].uid);
                }
            }

            // shower under the final outlet (I081)
            var shower = seg.pieces.FirstOrDefault(p => p?.piece && p.piece.category == FLPieceCategory.Shower);
            if (shower != null && anyFinal)
            {
                Vector2 sp = PosOf(seg, shower.uid);
                bool near = false;
                for (int i = 0; i < s.ends.Count && !near; i++)
                {
                    var e = s.ends[i];
                    if (e.pipeIndex < 0 || !s.pipes[e.pipeIndex].isFinal || e.linkedEnd >= 0) continue;
                    near = Vector2.Distance((Vector2)e.position + FLLevelGeometry.ShowerFromOutlet, sp) <= 1.0f;
                }
                if (!near) Msg(r, FLSeverity.Info, "I081", "Vòi sen chưa đặt dưới đầu ra của ống đích.", shower.uid, -1, sp);
            }
        }

        static Rect Inset(Rect r, float d)
        {
            var x = Rect.MinMaxRect(r.xMin + d, r.yMin + d, r.xMax - d, r.yMax - d);
            if (x.width < 0f) x.width = 0f;
            if (x.height < 0f) x.height = 0f;
            return x;
        }

        static float OverlapArea(Rect a, Rect b)
        {
            float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w > 0f && h > 0f ? w * h : 0f;
        }

        // ------------------------------------------------------------------ self-test (originals)

        static readonly string[][] ExpectedP = {
            new[] { "p1_76>p1_315", "p1_553>p1_501", "p1_628>p1_99" },
            new[] { "p2_101>p2_124", "p2_312>p2_191", "p2_335>p2_358", "p2_386>p2_358" },
            new[] { "p3_378>p3_285", "p3_429>p3_563", "p3_452>p3_285", "p3_501>p3_630" },
        };
        static readonly int[] ExpectedCombos = { 8, 24, 40 };

        [MenuItem("FlowLegend/Level Editor/4. Validator Self-test (originals)", false, 104)]
        public static void SelfTestMenu() => SelfTest(out _);

        /// <summary>Acceptance V1 + solver regression on Level_001_Original: no Errors, 1 minimal solution, 8 / 24 / 40 combinations,
        /// assignments as in the analysis (§2.6). Writes Docs/LevelEditor/validator_selftest.md.</summary>
        public static bool SelfTest(out string report)
        {
            var level = AssetDatabase.LoadAssetAtPath<FLLevelData>(FL2DLevelBuilder.Level1Path);
            var sb = new StringBuilder("# Validator self-test (Level_001_Original)\n\n");
            if (!level) { report = "Level_001_Original.asset missing"; Debug.LogError("[FLLevelValidator] " + report); return false; }
            bool ok = true;
            var reps = ValidateLevel(level);
            for (int i = 0; i < reps.Count; i++)
            {
                var r = reps[i];
                var sv = r.solve;
                var body = new StringBuilder();
                bool segOk = !r.HasErrors && sv != null && sv.minimalSolutionCount == 1;
                if (i < ExpectedCombos.Length && sv != null) segOk &= sv.combinationsTried == ExpectedCombos[i];
                if (i < ExpectedP.Length && sv != null && sv.solutions.Count > 0)
                {
                    var got = sv.solutions[0].Select(a => a.hoseUid + ">" + a.targetPieceUid).OrderBy(x => x).ToArray();
                    var want = ExpectedP[i].OrderBy(x => x).ToArray();
                    bool same = got.SequenceEqual(want);
                    segOk &= same;
                    body.AppendLine($"- solution: {string.Join(", ", got)}{(same ? "" : $"  (expected {string.Join(", ", want)})")}");
                }
                ok &= segOk;
                sb.AppendLine($"## {level.segments[i].name}: **{(segOk ? "PASS" : "FAIL")}** ({r.millis:0} ms)");
                sb.Append(body);
                if (sv != null) sb.AppendLine($"- combinations {sv.combinationsTried}, winning {sv.solutionCount}, minimal {sv.minimalSolutionCount}, min hoses {sv.minHosesNeeded}");
                foreach (var m in r.messages) sb.AppendLine($"- {m.severity} {m.code}: {m.text}");
                if (sv != null)
                    foreach (var h in sv.reach)
                        sb.AppendLine($"- reach {h.hoseUid}: " + string.Join("; ", h.targets.Where(t => t.miss < 3f).Select(t => $"{t.pieceUid}[{t.portIndex}] d {N2(t.distance)} miss {N2(t.miss)}{(t.reachable ? (t.marginal ? " MARGINAL" : " OK") : "")}")));
                sb.AppendLine();
            }
            sb.AppendLine($"**Overall: {(ok ? "PASS" : "FAIL")}**");
            report = sb.ToString();
            var doc = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Docs/LevelEditor/validator_selftest.md");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(doc));
            System.IO.File.WriteAllText(doc, report);
            if (ok) Debug.Log("[FLLevelValidator] self-test PASS"); else Debug.LogError("[FLLevelValidator] self-test FAIL\n" + report);
            return ok;
        }
    }
}
