using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// "Việc cần làm" panel (UX spec §4.9), the bottom panel of the Level Editor window. Always shows:
    ///   - a header with the tầng and the one-line summary (FLChecklist.Summary: one solution count everywhere, no "(cũ)"),
    ///   - the 7 setup steps (FLChecklist.Evaluate), each with its button; collapsed to one line when the tầng is set up,
    ///   - the problems in plain Vietnamese grouped Phải sửa / Nên sửa / Để biết (FLMessageCatalog.Describe), each with
    ///     "Cách sửa", "Tới chỗ lỗi", the auto-fix buttons, and the code only behind "▸ Chi tiết",
    ///   - the cách giải list ("Xem cách giải") when the tầng is solvable.
    /// Subscribes to FLEditorHooks.ChecklistScrollRequested (Scene error pin click): opens the group and scrolls to the row.
    /// Owner: S4.
    /// </summary>
    [InitializeOnLoad]
    public class FLValidationPanel
    {
        /// <summary>"Hiện dữ liệu kỹ thuật": I091 rows, the vùng với tới table and timings (programmers). The one shared
        /// setting <see cref="FLEditorHooks.ShowTechnical"/> (toggled by "? > Nâng cao").</summary>
        public static bool ShowTechnical { get => FLEditorHooks.ShowTechnical; set => FLEditorHooks.ShowTechnical = value; }

        Vector2 _scroll;
        List<FLValidationReport> _levelReports;
        FLLevelData _levelReportsFor;

        // steps fold: null = automatic (open while the tầng is being set up), reset when the tầng changes
        bool? _stepsOpen;
        FLSegmentData _stepsFor;

        readonly Dictionary<FLSeverity, bool> _groupOpen = new Dictionary<FLSeverity, bool>
        { { FLSeverity.Error, true }, { FLSeverity.Warning, true }, { FLSeverity.Info, false } };
        readonly HashSet<string> _detailsOpen = new HashSet<string>();
        bool _reachOpen;

        // Describe cache (Describe builds names and closures: not every repaint)
        FLValidationReport _cacheReport;
        int _cacheVersion = -1;
        bool _cacheOpen, _cacheLocked;
        readonly Dictionary<FLValidationMessage, FLFriendlyMessage> _described = new Dictionary<FLValidationMessage, FLFriendlyMessage>();

        // row rects of the last repaint (scroll content space): row highlight + scroll-to
        readonly Dictionary<FLValidationMessage, Rect> _rowRects = new Dictionary<FLValidationMessage, Rect>();
        readonly Dictionary<FLValidationMessage, Rect> _rowRectsNext = new Dictionary<FLValidationMessage, Rect>();

        // ---------------- static hooks (one subscription per domain)
        static FLValidationMessage _scrollTarget;
        static bool _scrollPending;
        static double _highlightUntil;
        static EditorWindow _host;

        static FLValidationPanel()
        {
            FLEditorHooks.ChecklistScrollRequested += OnScrollRequested;
            FLLevelEditSession.ReportChanged += OnReportChanged;
        }

        static void OnScrollRequested(FLValidationMessage m)
        {
            if (m == null) return;
            _scrollTarget = m;
            _scrollPending = true;
            _highlightUntil = EditorApplication.timeSinceStartup + 2.0;
            if (_host) _host.Repaint();
        }

        static void OnReportChanged()
        {
            // "Xem cách giải" turns off on the next edit (the arrows would point at an old layout)
            if (!FLLevelEditSession.ReportFresh && FLLevelGizmos.ShowSolution) { FLLevelGizmos.ShowSolution = false; SceneView.RepaintAll(); }
            if (_host) _host.Repaint();
        }

        // ---------------- styles (lazy, OnGUI only)
        static GUIStyle _row, _rowTitle, _groupFold, _details, _summary;
        static GUIStyle RowStyle => _row ??= new GUIStyle { padding = new RectOffset(4, 4, 3, 4), margin = new RectOffset(0, 0, 1, 1) };
        static GUIStyle RowTitle => _rowTitle ??= new GUIStyle(EditorStyles.wordWrappedLabel) { richText = true, fontStyle = FontStyle.Bold };
        static GUIStyle GroupFold => _groupFold ??= new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold, richText = true };
        static GUIStyle DetailsStyle => _details ??= new GUIStyle(EditorStyles.wordWrappedMiniLabel) { richText = false };
        static GUIStyle SummaryStyle => _summary ??= new GUIStyle(EditorStyles.label) { richText = true, wordWrap = true, alignment = TextAnchor.MiddleRight };

        static Color Alpha(Color c, float a) { c.a = a; return c; }

        // ================================================================== public API (window)

        /// <summary>"Kiểm tra cả level": every tầng, shown on top of the panel until hidden.</summary>
        public void ValidateWholeLevel(FLLevelData level)
        {
            if (!level) return;
            _levelReports = FLLevelEditorUtil.Try(() => FLLevelValidator.ValidateLevel(level), "Kiểm tra cả level", null);
            _levelReportsFor = level;
        }

        /// <summary>S0 frozen host contract (S1 window): the panel draws itself inside <paramref name="area"/> (window
        /// coordinates, its own BeginArea).</summary>
        public void OnGUI(FLLevelEditorWindow w, Rect area)
        {
            GUILayout.BeginArea(area);
            try { Draw(w, area.width); }
            finally { GUILayout.EndArea(); }
        }

        /// <summary>Old host (tab "Kiểm tra" of the current window), kept until S1 lands.</summary>
        public void OnGUI(FLLevelEditorWindow w) => Draw(w, EditorGUIUtility.currentViewWidth);

        // ================================================================== drawing

        void Draw(FLLevelEditorWindow w, float width)
        {
            _host = w;
            var e = Event.current;
            if (e.type == EventType.Repaint) _rowRectsNext.Clear();

            DrawHeader(width);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            try { DrawBody(w); }
            finally { EditorGUILayout.EndScrollView(); }

            if (e.type == EventType.Repaint)
            {
                _rowRects.Clear();
                foreach (var kv in _rowRectsNext) _rowRects[kv.Key] = kv.Value;
                if (_scrollPending && TryFindRow(_scrollTarget, out var r))
                {
                    _scrollPending = false;
                    _scroll.y = Mathf.Max(0f, r.y - 8f);
                    if (w) w.Repaint();
                }
                if (EditorApplication.timeSinceStartup < _highlightUntil && w) w.Repaint();   // fade-out of the highlight
            }
        }

        void DrawHeader(float width)
        {
            var seg = FLLevelEditSession.Segment;
            string title = FLGlossary.ViecCanLam.ToUpper(CultureInfo.InvariantCulture)
                           + (FLLevelEditSession.IsOpen ? " — " + FLFriendlyNames.Tang(FLLevelEditSession.SegmentIndex) : "");
            string summary = FLChecklist.CurrentSummary(true);
            bool wide = width >= 560f;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(title, FLEditorColors.Title, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                if (wide) GUILayout.Label(summary, SummaryStyle);
                using (new EditorGUI.DisabledScope(seg == null || !FLLevelEditSession.IsOpen))
                    if (GUILayout.Button(new GUIContent("↻", "Kiểm tra lại ngay"), EditorStyles.miniButton, GUILayout.Width(24)))
                        FLLevelEditSession.RunValidation();
            }
            if (!wide) GUILayout.Label(summary, new GUIStyle(SummaryStyle) { alignment = TextAnchor.MiddleLeft });
        }

        void DrawBody(FLLevelEditorWindow w)
        {
            DrawLevelSummary(w);

            var level = FLLevelEditSession.Level;
            if (!FLLevelEditSession.IsOpen || (w && w.CurrentLevel && !w.SessionMatches))
            {
                DrawNotOpen(w, level);
                return;
            }
            var seg = FLLevelEditSession.Segment;
            var report = FLLevelEditSession.LastReport;
            if (seg != _stepsFor) { _stepsFor = seg; _stepsOpen = null; _detailsOpen.Clear(); }

            if (FLLevelEditSession.IsLocked)
                GUILayout.Label(FLEditorColors.GlyphLock + " " + FLGlossary.LockedShort + ": các nút sửa chỉ chạy sau khi mở khoá hoặc tạo bản sao.", FLEditorColors.Hint);

            string status = FLLevelEditSession.ValidationStatus;
            if (!string.IsNullOrEmpty(status)) DrawCannotCheck(status);

            var items = FLChecklist.Evaluate(seg, report, FLLevelEditSession.TestedSinceChange);
            int done = FLChecklist.DoneCount(items);
            bool complete = done >= FLChecklist.SetupSteps;
            int errors = FLChecklist.CountRows(report, FLSeverity.Error);
            bool autoOpen = !complete && (errors == 0 || done <= 3);
            bool stepsOpen = _stepsOpen ?? autoOpen;

            if (!complete) DrawSteps(items, done, stepsOpen);
            DrawProblems(seg, report);
            if (report?.solve != null && report.solve.solvable) DrawSolutions(seg, report.solve, items);
            if (complete) DrawSteps(items, done, stepsOpen);
            if (ShowTechnical && report != null) DrawTechnical(seg, report);
        }

        // ---------------- states without a checklist

        void DrawNotOpen(FLLevelEditorWindow w, FLLevelData level)
        {
            using (new GUILayout.VerticalScope(FLEditorColors.Card))
            {
                if (w && w.CurrentLevel && FLLevelEditSession.IsOpen && !w.SessionMatches)
                {
                    GUILayout.Label("Tầng đang chọn chưa mở để sửa.", EditorStyles.wordWrappedLabel);
                    if (GUILayout.Button("Mở " + FLFriendlyNames.Tang(w.CurrentSegmentIndex) + " để sửa", GUILayout.ExpandWidth(false)))
                        w.SelectSegment(w.CurrentSegmentIndex, true);
                    return;
                }
                var lv = level ? level : w ? w.CurrentLevel : null;
                int si = level ? FLLevelEditSession.SegmentIndex : w ? w.CurrentSegmentIndex : 0;
                if (!lv) { GUILayout.Label("Chưa mở level nào. Chọn hoặc tạo một level để bắt đầu.", EditorStyles.wordWrappedLabel); return; }
                if (lv.segments.Count == 0) { GUILayout.Label("Level này chưa có tầng nào. Thêm một tầng để bắt đầu.", EditorStyles.wordWrappedLabel); return; }
                if (!FLLevelEditSession.IsEditSceneActive) GUILayout.Label(FLEditorColors.GlyphInfo + " " + FLGlossary.OtherSceneOpen, EditorStyles.wordWrappedLabel);
                si = Mathf.Clamp(si, 0, lv.segments.Count - 1);
                if (GUILayout.Button(FLGlossary.BackToEdit + " " + FLFriendlyNames.Level(lv) + " · " + FLFriendlyNames.Tang(si), GUILayout.ExpandWidth(false)))
                {
                    var l = lv; int i = si;
                    FLLevelEditorUtil.Defer(() => FLLevelEditSession.Open(l, i));
                }
            }
        }

        void DrawCannotCheck(string status)
        {
            using (new GUILayout.VerticalScope(FLEditorColors.Card))
            {
                using (new GUILayout.HorizontalScope())
                {
                    Glyph(FLEditorColors.GlyphError, FLEditorColors.Error);
                    GUILayout.Label("Không kiểm tra được tầng này. Báo lập trình (xem Console).", RowTitle);
                }
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(22);
                    if (GUILayout.Button(FLFixActions.Label(FLFixActions.OpenConsole), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        EditorApplication.ExecuteMenuItem("Window/General/Console");
                    GUILayout.FlexibleSpace();
                    DetailsToggle("status", out bool open);
                    if (!open) return;
                }
                EditorGUILayout.SelectableLabel(status, DetailsStyle, GUILayout.MinHeight(30));
            }
        }

        // ---------------- steps

        void DrawSteps(List<FLChecklistItem> items, int done, bool open)
        {
            bool complete = done >= FLChecklist.SetupSteps;
            var current = items.Find(i => i.state == FLStepState.Current);
            if (!open)
            {
                using (new GUILayout.HorizontalScope())
                {
                    Glyph(complete ? FLEditorColors.GlyphOk : FLEditorColors.GlyphCurrent, complete ? FLEditorColors.SegState(FLSegState.Ok) : FLEditorColors.Info);
                    string line = complete ? $"Tầng sẵn sàng ({done}/{FLChecklist.SetupSteps})" : $"Thiết lập {done}/{FLChecklist.SetupSteps}";
                    if (!complete && current != null) line += " · tiếp theo: " + current.number + ". " + current.title;
                    GUILayout.Label(line, FLEditorColors.StepRow);
                    GUILayout.FlexibleSpace();
                    if (current != null && current.action != null && (complete || current.number == FLChecklist.StepCount))
                        StepButton(current.buttonLabel, current.action, current.number == FLChecklist.StepCount);
                    if (GUILayout.Button("▸ xem các bước", EditorStyles.miniButton, GUILayout.ExpandWidth(false))) _stepsOpen = true;
                }
                return;
            }

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label($"Các bước ({done}/{FLChecklist.SetupSteps})", EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("▾ thu gọn", EditorStyles.miniButton, GUILayout.ExpandWidth(false))) _stepsOpen = false;
            }
            foreach (var it in items)
            {
                using (new GUILayout.HorizontalScope())
                {
                    switch (it.state)
                    {
                        case FLStepState.Done: Glyph(FLEditorColors.GlyphOk, FLEditorColors.SegState(FLSegState.Ok)); break;
                        case FLStepState.Current: Glyph(FLEditorColors.GlyphCurrent, FLEditorColors.Selected); break;
                        default: Glyph(FLEditorColors.GlyphTodo, FLEditorColors.Info); break;
                    }
                    GUILayout.Label(it.number + ". " + it.title, it.state == FLStepState.Current ? FLEditorColors.StepRowCurrent : FLEditorColors.StepRow);
                    GUILayout.FlexibleSpace();
                    if (it.state != FLStepState.Done)
                    {
                        if (it.action2 != null) StepButton(it.button2Label, it.action2, false);
                        if (it.action != null) StepButton(it.buttonLabel, it.action, it.number == FLChecklist.StepCount && it.state == FLStepState.Current);
                    }
                }
                if (it.state == FLStepState.Current && !string.IsNullOrEmpty(it.hint))
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Space(26);
                        GUILayout.Label(it.hint, FLEditorColors.Hint);
                    }
            }
            GUILayout.Space(4);
        }

        static void StepButton(string label, Action run, bool big)
        {
            if (string.IsNullOrEmpty(label) || run == null) return;
            bool click = big ? GUILayout.Button(label, FLEditorColors.BigButton, GUILayout.ExpandWidth(false))
                             : GUILayout.Button(label, EditorStyles.miniButton, GUILayout.ExpandWidth(false));
            if (click) FLLevelEditorUtil.Defer(run);
        }

        // ---------------- problems

        void RefreshCache(FLValidationReport report)
        {
            bool open = FLLevelEditSession.IsOpen, locked = FLLevelEditSession.IsLocked;
            if (report == _cacheReport && _cacheVersion == FLLevelEditSession.Version && _cacheOpen == open && _cacheLocked == locked) return;
            _cacheReport = report; _cacheVersion = FLLevelEditSession.Version; _cacheOpen = open; _cacheLocked = locked;
            _described.Clear();
        }

        FLFriendlyMessage DescribeCached(FLSegmentData seg, FLValidationMessage m)
        {
            if (!_described.TryGetValue(m, out var f))
            {
                f = FLLevelEditorUtil.Quiet(() => FLMessageCatalog.Describe(seg, m), null)
                    ?? new FLFriendlyMessage { raw = m, severity = m.severity, title = m.text, fix = FLGlossary.ReportToProgrammer, details = m.code + " " + m.text };
                _described[m] = f;
            }
            return f;
        }

        void DrawProblems(FLSegmentData seg, FLValidationReport report)
        {
            if (report == null) return;
            RefreshCache(report);
            bool tech = ShowTechnical;
            if (_scrollPending && _scrollTarget != null) _groupOpen[_scrollTarget.severity] = true;

            foreach (var sev in new[] { FLSeverity.Error, FLSeverity.Warning, FLSeverity.Info })
            {
                var rows = new List<FLFriendlyMessage>();
                foreach (var m in report.messages)
                {
                    if (m.severity != sev) continue;
                    var f = DescribeCached(seg, m);
                    if (f.summaryOnly || f.technicalOnly && !tech) continue;
                    rows.Add(f);
                }
                if (rows.Count == 0) continue;

                using (new GUILayout.HorizontalScope())
                {
                    Glyph(FLEditorColors.Glyph(sev), FLEditorColors.Severity(sev));
                    _groupOpen[sev] = EditorGUILayout.Foldout(_groupOpen[sev], FLGlossary.Bucket(sev).ToUpper(CultureInfo.InvariantCulture) + " (" + rows.Count + ")", true, GroupFold);
                }
                if (!_groupOpen[sev]) continue;
                foreach (var f in rows) DrawRow(seg, f);
                GUILayout.Space(4);
            }
        }

        void DrawRow(FLSegmentData seg, FLFriendlyMessage f)
        {
            var m = f.raw;
            var e = Event.current;
            if (e.type == EventType.Repaint && _rowRects.TryGetValue(m, out var prev))
            {
                bool target = EditorApplication.timeSinceStartup < _highlightUntil && Same(_scrollTarget, m);
                bool sel = !string.IsNullOrEmpty(m.pieceUid) && FLLevelEditSession.IsSelected(m.pieceUid);
                if (target) EditorGUI.DrawRect(prev, Alpha(FLEditorColors.Flash, 0.25f));
                else if (sel) EditorGUI.DrawRect(prev, Alpha(FLEditorColors.Selected, 0.15f));
            }

            string dkey = f.key + "|" + m.pieceUid + "|" + m.portIndex + "|" + m.otherPieceUid;
            using (new GUILayout.VerticalScope(RowStyle))
            {
                using (new GUILayout.HorizontalScope())
                {
                    Glyph(FLEditorColors.Glyph(f.severity), FLEditorColors.Severity(f.severity));
                    GUILayout.Label(f.title, RowTitle);
                }
                if (!string.IsNullOrEmpty(f.fix))
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Space(22);
                        GUILayout.Label(FLGlossary.HowToFix + ": " + f.fix, FLEditorColors.Hint);
                    }
                bool open;
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(22);
                    foreach (var (label, run) in f.actions)
                        if (GUILayout.Button(label, EditorStyles.miniButton, GUILayout.ExpandWidth(false))) FLLevelEditorUtil.Defer(run);
                    GUILayout.FlexibleSpace();
                    DetailsToggle(dkey, out open);
                }
                if (open)
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Space(22);
                        EditorGUILayout.SelectableLabel(f.details ?? "", DetailsStyle, GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 2f));
                    }
            }
            var rect = GUILayoutUtility.GetLastRect();
            if (e.type == EventType.Repaint) _rowRectsNext[m] = rect;

            // row body (not a button): select the pieces; double-click = Tới chỗ lỗi
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition) && FLLevelEditSession.IsOpen && FLLevelEditSession.Segment == seg)
            {
                if (e.clickCount >= 2) FLLevelEditorUtil.FrameMessage(m);
                else
                {
                    var uids = new List<string>();
                    if (!string.IsNullOrEmpty(m.pieceUid)) uids.Add(m.pieceUid);
                    if (!string.IsNullOrEmpty(m.otherPieceUid) && !uids.Contains(m.otherPieceUid)) uids.Add(m.otherPieceUid);
                    if (uids.Count > 0) FLLevelEditSession.SetSelection(uids);
                }
                e.Use();
            }
        }

        void DetailsToggle(string key, out bool open)
        {
            open = _detailsOpen.Contains(key);
            if (GUILayout.Button((open ? "▾ " : "▸ ") + FLGlossary.ChiTiet, EditorStyles.miniLabel, GUILayout.ExpandWidth(false)))
            {
                if (open) _detailsOpen.Remove(key); else _detailsOpen.Add(key);
                open = !open;
            }
        }

        static bool Same(FLValidationMessage a, FLValidationMessage b)
        {
            if (a == null || b == null) return false;
            if (ReferenceEquals(a, b)) return true;
            return a.code == b.code && a.kind == b.kind && a.pieceUid == b.pieceUid && a.portIndex == b.portIndex
                   && a.otherPieceUid == b.otherPieceUid && a.otherPortIndex == b.otherPortIndex;
        }

        bool TryFindRow(FLValidationMessage m, out Rect r)
        {
            r = default;
            if (m == null) return false;
            if (_rowRects.TryGetValue(m, out r)) return true;
            foreach (var kv in _rowRects) if (Same(kv.Key, m)) { r = kv.Value; return true; }
            return false;
        }

        // ---------------- cách giải

        void DrawSolutions(FLSegmentData seg, FLSolveResult s, List<FLChecklistItem> items)
        {
            int shown = FLChecklist.ShownSolutions(s);
            if (shown == 0) return;
            GUILayout.Space(2);
            using (new GUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                FLLevelGizmos.ShowSolution = GUILayout.Toggle(FLLevelGizmos.ShowSolution, FLFixActions.Label(FLFixActions.ShowSolution), EditorStyles.miniButton, GUILayout.ExpandWidth(false));
                if (shown > 1)
                {
                    var names = new string[shown];
                    for (int i = 0; i < shown; i++) names[i] = FLChecklist.SolutionLabel(s, i);
                    FLLevelGizmos.SolutionIndex = EditorGUILayout.Popup(Mathf.Clamp(FLLevelGizmos.SolutionIndex, 0, shown - 1), names, GUILayout.MaxWidth(180));
                }
                else
                {
                    FLLevelGizmos.SolutionIndex = 0;
                    GUILayout.Label(FLChecklist.SolutionLabel(s, 0), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                }
                FLLevelGizmos.ShowAllHoseReach = GUILayout.Toggle(FLLevelGizmos.ShowAllHoseReach, FLFixActions.Label(FLFixActions.ShowReach), EditorStyles.miniButton, GUILayout.ExpandWidth(false));
                if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
                GUILayout.FlexibleSpace();
                var play = items.Count >= FLChecklist.StepCount ? items[FLChecklist.StepCount - 1] : null;
                if (play?.action != null && FLChecklist.CountRows(FLLevelEditSession.LastReport, FLSeverity.Error) == 0)
                    StepButton(FLEditorColors.GlyphCurrent + " " + FLGlossary.ChoiThu, play.action, false);
            }
            if (!FLLevelGizmos.ShowSolution) return;
            var sol = s.solutions[Mathf.Clamp(FLLevelGizmos.SolutionIndex, 0, shown - 1)];
            for (int i = 0; i < sol.Count; i++)
            {
                var a = sol[i];
                GUILayout.Label($"   {i + 1}. {FLFriendlyNames.Piece(seg, a.hoseUid)}  →  {FLFriendlyNames.PieceEnd(seg, a.targetPieceUid, a.targetPortIndex)}", EditorStyles.miniLabel);
            }
        }

        // ---------------- technical (programmers, "Hiện dữ liệu kỹ thuật")

        void DrawTechnical(FLSegmentData seg, FLValidationReport report)
        {
            GUILayout.Space(4);
            _reachOpen = EditorGUILayout.Foldout(_reachOpen, FLGlossary.ChiTiet + ": vùng với tới, số tổ hợp (lập trình)", true);
            if (!_reachOpen) return;
            var s = report.solve;
            EditorGUILayout.LabelField($"Thời gian kiểm tra: {report.millis:0} ms", EditorStyles.miniLabel);
            if (s == null) { EditorGUILayout.LabelField("Không có kết quả giải (dựng thử thất bại).", EditorStyles.miniLabel); return; }
            EditorGUILayout.LabelField($"Tổ hợp đã thử {s.combinationsTried}{(s.truncated ? " (bị cắt)" : "")} · tổ hợp thắng {s.solutionCount} · cách giải tối thiểu {s.minimalSolutionCount}", EditorStyles.miniLabel);
            foreach (var h in s.reach)
            {
                EditorGUILayout.LabelField($"{FLFriendlyNames.Piece(seg, h.hoseUid)}   (tầm {h.minOffset:0.##}–{h.maxDrag:0.##}, góc +{h.boundAngle:0})", EditorStyles.miniBoldLabel);
                var targets = new List<FLReachTarget>(h.targets);
                targets.Sort((a, b) => a.miss.CompareTo(b.miss));
                foreach (var t in targets)
                {
                    string state = t.reachable ? (t.marginal ? "sát giới hạn" : "với tới") : "không tới";
                    if (GUILayout.Button($"    → {FLFriendlyNames.PieceEnd(seg, t.pieceUid, t.portIndex)}:  cách {t.distance:0.00}, lệch {t.miss:0.00}  ({state})", t.reachable ? EditorStyles.miniLabel : FLEditorColors.Hint))
                        FLLevelEditSession.SetSelection(new[] { h.hoseUid, t.pieceUid });
                }
            }
        }

        // ---------------- whole level

        void DrawLevelSummary(FLLevelEditorWindow w)
        {
            var level = _levelReportsFor;
            if (_levelReports == null || !level || (w && w.CurrentLevel && w.CurrentLevel != level)) return;
            using (new GUILayout.VerticalScope(FLEditorColors.Card))
            {
                GUILayout.Label("KIỂM TRA CẢ LEVEL: " + FLFriendlyNames.Level(level), FLEditorColors.Title);
                foreach (var r in _levelReports)
                {
                    if (r == null) continue;
                    int i = r.segmentIndex;
                    var seg = i >= 0 && i < level.segments.Count ? level.segments[i] : null;
                    var st = FLLevelEditSession.StateOf(r);
                    using (new GUILayout.HorizontalScope())
                    {
                        Glyph(FLEditorColors.Glyph(st), FLEditorColors.SegState(st));
                        GUILayout.Label(FLFriendlyNames.Tang(i, level.segments.Count) + ": " + FLChecklist.Summary(r, true, null, true), new GUIStyle(EditorStyles.label) { richText = true, wordWrap = true });
                        GUILayout.FlexibleSpace();
                        if (i >= 0 && seg != null && GUILayout.Button("Mở", EditorStyles.miniButton, GUILayout.Width(40)))
                        {
                            int idx = i;
                            if (w && w.CurrentLevel == level) w.SelectSegment(idx, true);
                            else FLLevelEditorUtil.Defer(() => FLLevelEditSession.Open(level, idx));
                        }
                    }
                    int shown = 0;
                    foreach (var m in r.messages)
                    {
                        if (m.severity == FLSeverity.Info || shown >= 3) continue;
                        shown++;
                        using (new GUILayout.HorizontalScope())
                        {
                            GUILayout.Space(26);
                            GUILayout.Label(FLEditorColors.Glyph(m.severity) + " " + FLMessageCatalog.Title(seg, m), FLEditorColors.Hint);
                        }
                    }
                }
                if (GUILayout.Button("Ẩn kết quả cả level", EditorStyles.miniButton, GUILayout.ExpandWidth(false))) _levelReports = null;
            }
            GUILayout.Space(4);
        }

        // ---------------- helpers

        static void Glyph(string glyph, Color c)
        {
            var r = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f), GUILayout.Height(18f));
            FLEditorColors.DrawGlyph(r, glyph, c);
        }
    }
}
