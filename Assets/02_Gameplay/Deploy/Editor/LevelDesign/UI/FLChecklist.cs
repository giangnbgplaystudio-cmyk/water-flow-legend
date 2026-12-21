using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>State of one "Việc cần làm" step (UX spec §4.9).</summary>
    public enum FLStepState { Done, Current, Todo }

    /// <summary>One setup step of the open tầng. <see cref="action"/> null = no button here (tầng not open, nothing to do).
    /// A second button (<see cref="button2Label"/>) is used by step 3 ("Tới chỗ lỗi" on E020) and step 6 ("Xem cách giải").</summary>
    public sealed class FLChecklistItem
    {
        public int number;
        public string title, hint, buttonLabel;
        public FLStepState state;
        public Action action;
        public string button2Label;
        public Action action2;
    }

    /// <summary>
    /// "Việc cần làm" logic (UX spec §4.9, §4.10): the 7 setup steps of a tầng and the one-line summary. The Scene error
    /// pins are FLLevelGizmos' (S5b, one implementation).
    /// Pure functions of the tầng data + the validation report (+ the "đã chơi thử" flag), so the window, the top bar and the
    /// Scene can show the same thing. Owner: S4. The panel that draws it is FLValidationPanel.
    /// Solution counts come ONLY from the backend (B12): FLLevelValidator.SolutionSummary / FLSolveResult.ShownSolutionCount /
    /// ShownSolutionsListed (= the minimal count, same number as I032): <see cref="SolveText"/>, <see cref="ShownSolutions"/>.
    /// </summary>
    public static class FLChecklist
    {
        public const int StepCount = 7;
        /// <summary>Steps 1-6 are the setup; 7 = Chơi thử.</summary>
        public const int SetupSteps = 6;

        // piece ids used by "Chỉ cho tôi" (palette flash + start placing)
        const string IdTank = "Tank_Water", IdPipe = "Pipe_1x2_00", IdHose = "CorrugatedHose_Small";

        // ------------------------------------------------------------------ steps

        public static List<FLChecklistItem> Evaluate(FLSegmentData seg, FLValidationReport report, bool tested)
        {
            var items = new List<FLChecklistItem>(StepCount);
            bool open = seg != null && FLLevelEditSession.IsOpen && FLLevelEditSession.Segment == seg;
            bool Has(string code) => report != null && report.messages.Exists(m => m.code == code);
            FLValidationMessage First(string code) => report?.messages.Find(m => m.code == code);

            bool hasSource = false, hasHose = false, hasShower = false;
            var rigid = new List<string>();
            if (seg != null)
                foreach (var p in seg.pieces)
                {
                    if (p == null || !p.piece) continue;
                    var c = p.piece.category;
                    if (c == FLPieceCategory.Source) hasSource = true;
                    else if (c == FLPieceCategory.Shower) hasShower = true;
                    if (p.piece.IsHose) hasHose = true;
                    else if (p.piece.HasPipe && c != FLPieceCategory.Source) rigid.Add(p.uid);
                }

            // 1 Có bồn nước
            bool s1 = hasSource && !Has("E010");
            items.Add(new FLChecklistItem
            {
                number = 1, title = "Có bồn nước",
                hint = "Bấm Chỉ cho tôi: Bồn nước sáng lên trong Bảng mảnh, rồi bấm vào Scene để đặt.",
                buttonLabel = "Chỉ cho tôi", action = open ? ShowMe(IdTank) : null,
            });

            // 2 Xếp ống cứng (at least one rigid pipe besides the tank, joined to something)
            bool s2 = false;
            if (seg != null && rigid.Count > 0)
            {
                var links = Links(seg);
                foreach (var l in links)
                    if (rigid.Contains(l.aUid) || rigid.Contains(l.bUid)) { s2 = true; break; }
            }
            items.Add(new FLChecklistItem
            {
                number = 2, title = "Xếp ống cứng từ bồn nước đi lên",
                hint = rigid.Count == 0
                    ? "Bấm \"Ống thẳng\" trong Bảng mảnh rồi bấm sát miệng bồn: ống tự bắt dính."
                    : "Các ống cứng chưa nối với nhau. Kéo một ống sát đầu ống khác tới khi thấy đường xanh \"sẽ nối\", rồi thả.",
                buttonLabel = "Chỉ cho tôi", action = open ? ShowMe(IdPipe) : null,
            });

            // 3 Ống mềm đã gắn
            var e020 = First("E020");
            bool s3 = hasHose && e020 == null;
            items.Add(new FLChecklistItem
            {
                number = 3, title = "Thêm ống mềm, gốc chạm một đầu ống",
                hint = e020 != null
                    ? "Có ống mềm chưa gắn vào ống nào: bấm Tới chỗ lỗi, rồi kéo nó tới đầu ống cứng tới khi thấy \"sẽ nối\"."
                    : "Bấm Chỉ cho tôi rồi đặt Ống mềm sát một đầu ống cứng tới khi thấy đường xanh \"sẽ nối\".",
                buttonLabel = "Chỉ cho tôi", action = open ? ShowMe(IdHose) : null,
                button2Label = e020 != null ? FLGlossary.GoToProblem : null,
                action2 = e020 != null && open ? (Action)(() => FLLevelEditorUtil.FrameMessage(e020)) : null,
            });

            // 4 Ống đích
            bool s4 = report != null ? !Has("E011") && !Has("E012") && seg != null && seg.finalConnectors.Count > 0
                                     : seg != null && seg.finalConnectors.Count > 0;
            items.Add(new FLChecklistItem
            {
                number = 4, title = "Chọn ống đích (ống đổ nước xuống vòi sen)",
                hint = Has("E012")
                    ? "Ống đích đang là ống mềm. Bấm Chọn ống đích rồi bấm vào ống cứng ở cuối đường nước."
                    : "Bấm Chọn ống đích rồi bấm vào ống cuối đường nước. Khi ống này đầy nước là thắng.",
                buttonLabel = FLFixActions.Label(FLFixActions.PickFinal),
                action = open ? Guard(FLLevelEditTool.BeginPickFinal) : null,
            });

            // 5 Vòi sen dưới đầu ra
            bool s5 = hasShower && s4 && report != null && !Has("I081");
            bool outlet = FLFixActions.FinalOutlet(seg, out string fu, out int fp);
            var lib = open ? FLLevelEditSession.Library : null;
            items.Add(new FLChecklistItem
            {
                number = 5, title = "Vòi sen nằm dưới đầu ra của ống đích",
                hint = !s4 ? "Chọn ống đích trước (bước 4), rồi bấm Đặt giúp: vòi sen tự dời tới dưới đầu ra."
                           : "Bấm Đặt giúp: vòi sen và phòng tắm tự dời tới dưới đầu ra của ống đích.",
                buttonLabel = "Đặt giúp",
                // same "Đặt giúp" as the checklist row of W080 / I081 (FLFixActions.PlaceShower -> FLLevelEdit.PlaceShowerAuto)
                action = open && outlet && lib ? FLFixActions.Create(FLFixActions.PlaceShower, seg,
                             new FLValidationMessage { code = "I081", pieceUid = fu, portIndex = fp }) : null,
            });

            // 6 Giải được
            var sv = report?.solve;
            bool s6 = sv != null && sv.solvable && !Has("E030") && !Has("E031");
            items.Add(new FLChecklistItem
            {
                number = 6, title = "Giải được (có ít nhất 1 cách nối)",
                hint = report == null ? FLGlossary.Checking
                    : Has("E031") ? "Tầng tự thắng ngay khi chưa nối ống mềm nào. Ngắt đường ống cứng giữa bồn nước và ống đích."
                    : s6 ? SolveText(sv)
                    : "Mỗi ống mềm cần với tới một đầu cắm xanh lá trên đường nước. Bấm Hiện vùng với tới để xem.",
                buttonLabel = FLFixActions.Label(FLFixActions.ShowReach),
                action = open ? (Action)(() => { FLLevelGizmos.ShowAllHoseReach = true; UnityEditor.SceneView.RepaintAll(); }) : null,
                button2Label = s6 ? FLFixActions.Label(FLFixActions.ShowSolution) : null,
                action2 = s6 && open ? (Action)(() => { FLLevelGizmos.ShowSolution = true; UnityEditor.SceneView.RepaintAll(); }) : null,
            });

            // 7 Chơi thử
            var level = FLLevelEditSession.Level;
            int segIndex = FLLevelEditSession.SegmentIndex;
            items.Add(new FLChecklistItem
            {
                number = 7, title = FLGlossary.ChoiThu,
                hint = "Bấm Chơi thử để chơi ngay tầng này. Thoát Play (Ctrl+P) để quay lại chỉnh sửa.",
                buttonLabel = FLGlossary.PlayThisTang,
                action = open && level ? (Action)(() => PlayThisTang(level, segIndex)) : null,
            });

            bool[] done = { s1, s2, s3, s4, s5, s6, tested };
            bool currentSet = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (done[i]) items[i].state = FLStepState.Done;
                else if (!currentSet) { items[i].state = FLStepState.Current; currentSet = true; }
                else items[i].state = FLStepState.Todo;
            }
            return items;
        }

        /// <summary>Number of done steps among the first <paramref name="upTo"/> (6 = setup).</summary>
        public static int DoneCount(List<FLChecklistItem> items, int upTo = SetupSteps)
        {
            int n = 0;
            for (int i = 0; i < items.Count && i < upTo; i++) if (items[i].state == FLStepState.Done) n++;
            return n;
        }

        /// <summary>"▶ CHƠI THỬ TẦNG NÀY": the runner's error dialog uses the catalog titles (B11).</summary>
        public static void PlayThisTang(FLLevelData level, int segIndex)
        {
            if (!level || segIndex < 0 || segIndex >= level.segments.Count) return;
            var seg = level.segments[segIndex];
            FLLevelTestRunner.StartTest(level, segIndex, true, m => FLMessageCatalog.Title(seg, m));
        }

        static Action Guard(Action a) => () => { if (!FLLevelEditSession.GuardLocked()) a(); };

        static Action ShowMe(string pieceId)
        {
            var lib = FLLevelEditSession.Library;
            var def = lib ? lib.Get(pieceId) : null;
            if (!def) return null;
            return Guard(() => { FLEditorHooks.FlashPaletteItem(pieceId); FLLevelEditTool.BeginPlacing(def); });
        }

        // PreviewLinks of the open tầng, cached per data version (Evaluate runs every repaint)
        static FLSegmentData _linksSeg;
        static int _linksVersion = -1;
        static List<FLPreviewLink> _links = new List<FLPreviewLink>();

        static List<FLPreviewLink> Links(FLSegmentData seg)
        {
            if (seg != _linksSeg || _linksVersion != FLLevelEditSession.Version)
            {
                _linksSeg = seg;
                _linksVersion = FLLevelEditSession.Version;
                _links = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.PreviewLinks(seg), new List<FLPreviewLink>()) ?? new List<FLPreviewLink>();
            }
            return _links;
        }

        // ------------------------------------------------------------------ summary (one wording, one solution count)

        /// <summary>"Giải được 1 cách · cần 3 ống mềm" / "Chưa có cách giải" / "" (not known): FLLevelValidator.SolutionSummary.</summary>
        public static string SolveText(FLSolveResult s) => FLLevelValidator.SolutionSummary(s);

        /// <summary>Label of solution <paramref name="index"/> (0-based) in the "Xem cách giải" list: "Cách 1 (3 ống mềm)".</summary>
        public static string SolutionLabel(FLSolveResult s, int index) =>
            s == null || index < 0 || index >= s.solutions.Count ? "" : $"Cách {index + 1} ({s.solutions[index].Count} ống mềm)";

        /// <summary>Solutions shown to the GD: the minimal ones only, so the list length equals the count of <see cref="SolveText"/>.</summary>
        public static int ShownSolutions(FLSolveResult s) => s != null ? s.ShownSolutionsListed : 0;

        /// <summary>Problems as the GD sees them (I032 is the summary, I091 only with "Hiện dữ liệu kỹ thuật").</summary>
        public static int CountRows(FLValidationReport r, FLSeverity s, bool technical = false)
        {
            if (r == null) return 0;
            int n = 0;
            foreach (var m in r.messages)
            {
                if (m.severity != s) continue;
                var e = FLMessageCatalog.Find(m.code, m.kind);
                if (e != null && (e.summaryOnly || e.technicalOnly && !technical)) continue;
                n++;
            }
            return n;
        }

        /// <summary>
        /// The one-line state of the tầng, used by the checklist header and available to the top bar / Scene status bar:
        ///   "✕ 2 phải sửa · ▲ 1 nên sửa · Chưa giải được", "✓ Không có gì phải sửa · Giải được 1 cách · cần 3 ống mềm",
        ///   "Đang kiểm tra..." (never "(cũ)": while a new check is pending the last result stays with "· Đang kiểm tra...").
        /// <paramref name="rich"/>: glyphs coloured with FLEditorColors (GUIStyle.richText).
        /// </summary>
        public static string Summary(FLValidationReport r, bool fresh, string status, bool rich = false)
        {
            string C(string glyph, Color c) => rich ? $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{glyph}</color>" : glyph;
            if (!string.IsNullOrEmpty(status)) return C(FLEditorColors.GlyphError, FLEditorColors.Error) + " Không kiểm tra được tầng này";
            if (r == null) return FLGlossary.Checking;
            int e = CountRows(r, FLSeverity.Error), w = CountRows(r, FLSeverity.Warning);
            var parts = new List<string>();
            if (e > 0) parts.Add(C(FLEditorColors.GlyphError, FLEditorColors.Error) + " " + e + " " + FLGlossary.PhaiSua.ToLowerInvariant());
            if (w > 0) parts.Add(C(FLEditorColors.GlyphWarn, FLEditorColors.Warning) + " " + w + " " + FLGlossary.NenSua.ToLowerInvariant());
            if (e == 0 && w == 0) parts.Add(C(FLEditorColors.GlyphOk, FLEditorColors.SegState(FLSegState.Ok)) + " Không có gì phải sửa");
            string solve = SolveText(r.solve);
            if (!string.IsNullOrEmpty(solve)) parts.Add(solve);
            if (!fresh) parts.Add(FLGlossary.Checking);
            return string.Join(" · ", parts);
        }

        /// <summary>Summary of the open tầng (session state).</summary>
        public static string CurrentSummary(bool rich = false)
        {
            if (!FLLevelEditSession.IsOpen) return "Chưa mở tầng nào";
            return Summary(FLLevelEditSession.LastReport, FLLevelEditSession.ReportFresh, FLLevelEditSession.ValidationStatus, rich);
        }
    }
}
