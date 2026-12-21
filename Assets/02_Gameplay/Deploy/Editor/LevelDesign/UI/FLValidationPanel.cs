using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Validation tab: messages (filter, click = select, double-click = frame), solver summary, solutions, hose reach table.</summary>
    public class FLValidationPanel
    {
        const string PrefErr = "FL_LE_FilterErr", PrefWarn = "FL_LE_FilterWarn", PrefInfo = "FL_LE_FilterInfo";
        Vector2 _scroll;
        bool _reachFold = true;
        List<FLValidationReport> _levelReports;
        FLLevelData _levelReportsFor;
        double _lastClick; FLValidationMessage _lastClicked;

        static bool ShowErr { get => EditorPrefs.GetBool(PrefErr, true); set => EditorPrefs.SetBool(PrefErr, value); }
        static bool ShowWarn { get => EditorPrefs.GetBool(PrefWarn, true); set => EditorPrefs.SetBool(PrefWarn, value); }
        static bool ShowInfo { get => EditorPrefs.GetBool(PrefInfo, true); set => EditorPrefs.SetBool(PrefInfo, value); }

        public void ValidateWholeLevel(FLLevelData level)
        {
            if (!level) return;
            _levelReports = FLLevelEditorUtil.Try(() => FLLevelValidator.ValidateLevel(level), "Kiểm tra cả level", null);
            _levelReportsFor = level;
        }

        public void OnGUI(FLLevelEditorWindow w)
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawLevelSummary(w);
            if (!w.SessionMatches) { EditorGUILayout.EndScrollView(); return; }

            using (new GUILayout.HorizontalScope())
            {
                FLLevelEditSession.AutoValidate = GUILayout.Toggle(FLLevelEditSession.AutoValidate, new GUIContent("Tự kiểm tra", "Kiểm tra lại 0.3 s sau mỗi thay đổi"), EditorStyles.miniButtonLeft, GUILayout.Width(90));
                if (GUILayout.Button("Kiểm tra ngay", EditorStyles.miniButtonRight, GUILayout.Width(100))) FLLevelEditSession.RunValidation();
                GUILayout.FlexibleSpace();
                var r0 = FLLevelEditSession.LastReport;
                ShowErr = GUILayout.Toggle(ShowErr, new GUIContent($" {(r0 != null ? r0.Count(FLSeverity.Error) : 0)}", FLLevelEditorUtil.SeverityIcon(FLSeverity.Error).image, "Lỗi"), EditorStyles.miniButtonLeft);
                ShowWarn = GUILayout.Toggle(ShowWarn, new GUIContent($" {(r0 != null ? r0.Count(FLSeverity.Warning) : 0)}", FLLevelEditorUtil.SeverityIcon(FLSeverity.Warning).image, "Cảnh báo"), EditorStyles.miniButtonMid);
                ShowInfo = GUILayout.Toggle(ShowInfo, new GUIContent($" {(r0 != null ? r0.Count(FLSeverity.Info) : 0)}", FLLevelEditorUtil.SeverityIcon(FLSeverity.Info).image, "Thông tin"), EditorStyles.miniButtonRight);
            }

            var report = FLLevelEditSession.LastReport;
            if (report == null)
            {
                EditorGUILayout.HelpBox(FLLevelEditSession.ValidationStatus ?? "Chưa kiểm tra. Bấm \"Kiểm tra ngay\".", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }
            if (!FLLevelEditSession.ReportFresh) EditorGUILayout.HelpBox("Kết quả cũ: đoạn đã thay đổi sau lần kiểm tra này.", MessageType.None);

            // ---------------- messages
            var seg = FLLevelEditSession.Segment;
            int shown = 0;
            var sorted = new List<FLValidationMessage>(report.messages);
            sorted.Sort((a, b) => b.severity.CompareTo(a.severity));
            foreach (var m in sorted)
            {
                if (m.severity == FLSeverity.Error && !ShowErr || m.severity == FLSeverity.Warning && !ShowWarn || m.severity == FLSeverity.Info && !ShowInfo) continue;
                shown++;
                DrawMessage(seg, m);
            }
            if (report.messages.Count == 0) EditorGUILayout.HelpBox("Không có lỗi hay cảnh báo.", MessageType.Info);
            else if (shown == 0) EditorGUILayout.LabelField("(đã lọc hết)", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.LabelField($"Thời gian kiểm tra: {report.millis:0} ms", EditorStyles.miniLabel);

            // ---------------- solver
            GUILayout.Space(6);
            DrawSolve(seg, report);
            EditorGUILayout.EndScrollView();
        }

        void DrawMessage(FLSegmentData seg, FLValidationMessage m)
        {
            var rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight * 1.4f);
            var e = Event.current;
            bool sel = !string.IsNullOrEmpty(m.pieceUid) && FLLevelEditSession.IsSelected(m.pieceUid);
            if (e.type == EventType.Repaint && sel) EditorGUI.DrawRect(rect, new Color(0.25f, 0.5f, 0.9f, 0.25f));
            var icon = FLLevelEditorUtil.SeverityIcon(m.severity);
            GUI.Label(new Rect(rect.x, rect.y, 20, rect.height), icon);
            string where = string.IsNullOrEmpty(m.pieceUid) ? "" : "  [" + FLLevelEditorUtil.PieceLabel(seg, m.pieceUid) + (m.portIndex >= 0 ? " cổng " + m.portIndex : "") + "]";
            GUI.Label(new Rect(rect.x + 22, rect.y, rect.width - 22, rect.height), new GUIContent($"{m.code}  {m.text}{where}", m.text), EditorStyles.wordWrappedLabel);
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                bool dbl = _lastClicked == m && EditorApplication.timeSinceStartup - _lastClick < 0.35;
                _lastClicked = m; _lastClick = EditorApplication.timeSinceStartup;
                var uids = new List<string>();
                if (!string.IsNullOrEmpty(m.pieceUid)) uids.Add(m.pieceUid);
                if (!string.IsNullOrEmpty(m.otherPieceUid)) uids.Add(m.otherPieceUid);
                if (uids.Count > 0)
                {
                    FLLevelEditSession.SetSelection(uids);
                    var v = FLLevelEditSession.ViewOf(m.pieceUid);
                    if (v) EditorGUIUtility.PingObject(v);
                }
                if (dbl) Frame(m);
                e.Use();
            }
        }

        static void Frame(FLValidationMessage m)
        {
            var sv = SceneView.lastActiveSceneView;
            if (!sv) return;
            if (m.hasPosition) sv.Frame(new Bounds(new Vector3(m.position.x, m.position.y, 0f), new Vector3(6f, 6f, 1f)), false);
            else if (!string.IsNullOrEmpty(m.pieceUid))
            {
                var p = FLLevelEditSession.PieceOf(m.pieceUid);
                if (p == null) return;
                var r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(p), new Rect((Vector2)p.position - Vector2.one * 2f, Vector2.one * 4f));
                sv.Frame(new Bounds(r.center, new Vector3(Mathf.Max(4f, r.width * 1.5f), Mathf.Max(4f, r.height * 1.5f), 1f)), false);
            }
        }

        void DrawSolve(FLSegmentData seg, FLValidationReport report)
        {
            EditorGUILayout.LabelField("Lời giải", EditorStyles.boldLabel);
            var s = report.solve;
            if (s == null) { EditorGUILayout.LabelField("  (không có: dựng đoạn thất bại hoặc chưa giải)"); return; }
            EditorGUILayout.LabelField("Giải được", s.solvable ? $"có, {s.solutionCount} cách" : "KHÔNG");
            EditorGUILayout.LabelField("Ống mềm tối thiểu", s.minHosesNeeded >= 0 ? s.minHosesNeeded.ToString() : "-");
            EditorGUILayout.LabelField("Số tổ hợp đã thử", s.combinationsTried + (s.truncated ? " (bị cắt, chưa đủ)" : ""));
            if (s.winsWithoutHoses) EditorGUILayout.HelpBox("Level tự thắng khi chưa nối ống mềm nào.", MessageType.Error);
            if (s.hosesUnusedInAllSolutions.Count > 0)
                EditorGUILayout.LabelField("Ống mềm không dùng", string.Join(", ", s.hosesUnusedInAllSolutions.ConvertAll(u => FLLevelEditorUtil.PieceLabel(seg, u))));

            if (s.solutions.Count > 0)
            {
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    FLLevelGizmos.ShowSolution = GUILayout.Toggle(FLLevelGizmos.ShowSolution, "Hiện lời giải", EditorStyles.miniButton, GUILayout.Width(100));
                    var names = new string[s.solutions.Count];
                    for (int i = 0; i < names.Length; i++) names[i] = $"Lời giải {i + 1} ({s.solutions[i].Count} ống mềm)";
                    FLLevelGizmos.SolutionIndex = EditorGUILayout.Popup(Mathf.Clamp(FLLevelGizmos.SolutionIndex, 0, names.Length - 1), names);
                    if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
                }
                var sol = s.solutions[Mathf.Clamp(FLLevelGizmos.SolutionIndex, 0, s.solutions.Count - 1)];
                foreach (var a in sol)
                    EditorGUILayout.LabelField($"  {FLLevelEditorUtil.PieceLabel(seg, a.hoseUid)}  →  {FLLevelEditorUtil.PieceLabel(seg, a.targetPieceUid)} cổng {a.targetPortIndex}");
            }

            GUILayout.Space(4);
            using (new GUILayout.HorizontalScope())
            {
                _reachFold = EditorGUILayout.Foldout(_reachFold, "Tầm với của ống mềm", true);
                EditorGUI.BeginChangeCheck();
                FLLevelGizmos.ShowAllHoseReach = GUILayout.Toggle(FLLevelGizmos.ShowAllHoseReach, "Hiện tất cả", EditorStyles.miniButton, GUILayout.Width(80));
                if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            }
            if (!_reachFold) return;
            foreach (var h in s.reach)
            {
                EditorGUILayout.LabelField($"{FLLevelEditorUtil.PieceLabel(seg, h.hoseUid)}   (tầm {h.minOffset:0.##}–{h.maxDrag:0.##}, góc +{h.boundAngle:0})", EditorStyles.miniBoldLabel);
                var targets = new List<FLReachTarget>(h.targets);
                targets.Sort((a, b) => a.miss.CompareTo(b.miss));
                foreach (var t in targets)
                {
                    string state = t.reachable ? (t.marginal ? "sát giới hạn" : "với tới") : "không tới";
                    var style = t.reachable ? EditorStyles.miniLabel : new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.gray } };
                    if (GUILayout.Button($"    → {FLLevelEditorUtil.PieceLabel(seg, t.pieceUid)} cổng {t.portIndex}:  cách {t.distance:0.00}, lệch {t.miss:0.00}  ({state})", style))
                        FLLevelEditSession.SetSelection(new[] { h.hoseUid, t.pieceUid });
                }
            }
        }

        void DrawLevelSummary(FLLevelEditorWindow w)
        {
            if (_levelReports == null || _levelReportsFor != w.CurrentLevel) return;
            EditorGUILayout.LabelField("Kiểm tra cả level", EditorStyles.boldLabel);
            foreach (var r in _levelReports)
            {
                if (r == null) continue;
                string name = r.segmentIndex >= 0 && r.segmentIndex < w.CurrentLevel.segments.Count ? w.CurrentLevel.segments[r.segmentIndex].name : "(level)";
                string solve = r.solve != null ? (r.solve.solvable ? $", giải được {r.solve.solutionCount} cách" : ", KHÔNG giải được") : "";
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{r.segmentIndex + 1}. {name}: {r.Count(FLSeverity.Error)} lỗi, {r.Count(FLSeverity.Warning)} cảnh báo{solve}");
                    if (r.segmentIndex >= 0 && GUILayout.Button("Mở", GUILayout.Width(40))) w.SelectSegment(r.segmentIndex, true);
                }
                foreach (var m in r.messages)
                    if (m.segmentIndex < 0 || r.segmentIndex < 0)
                        EditorGUILayout.LabelField($"   {m.code} {m.text}", EditorStyles.miniLabel);
            }
            if (GUILayout.Button("Ẩn kết quả cả level", EditorStyles.miniButton)) _levelReports = null;
            GUILayout.Space(6);
        }
    }
}
