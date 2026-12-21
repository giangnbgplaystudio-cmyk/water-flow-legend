using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Top bar of the Level Editor window (UX spec §4.4 / §4.5), 3 rows:
    ///   1. [◀] [ Level 3 · Hầm nước ▾ ] [▶]   [↶ Hoàn tác][↷]   ● Chưa lưu [Lưu Ctrl+S]   [? ▾]
    ///   2. Tầng: ( 1 ✓ ) ( 2 ▲ ) ( 3 ✕ ) [+ Tầng]                [ ▶ CHƠI THỬ TẦNG NÀY ][▾]
    ///   3. ĐANG SỬA: Level 3 · Tầng 2/3      Công cụ: Chọn & kéo      [Lưới 0.5] [Nền đang khoá]
    /// plus the "testing" bar shown during Chơi thử. Owner: S1.
    /// </summary>
    public class FLTopBar
    {
        public const float Row1 = 24f, Row2 = 36f, Row3 = 24f;
        public static float Height => Row1 + Row2 + Row3;

        const string MenuBuild = "FlowLegend/Level Editor/Build Selected Level Scene";
        const string MenuSelfTest = "FlowLegend/Level Editor/4. Validator Self-test (originals)";
        public const string GuidePath = "Docs/LevelEditor_HuongDan.md";

        double _pulseStart = -1;
        /// <summary>The CHƠI THỬ split button (window coordinates), for the onboarding card 1.</summary>
        public Rect PlayRect { get; private set; }

        // tầng chips: click / right-click / drag to reorder
        List<Rect> _chipRects = new List<Rect>();      // from the last Repaint (mouse events use these)
        List<Rect> _chipRectsNow = new List<Rect>();   // filled during the current Repaint
        Rect _compactChip;
        int _pendingRename = -1;
        FLLevelData _pendingRenameLevel;
        int _pressChip = -1, _dropAt = -1;
        static GUIStyle _caret;
        static GUIStyle CaretStyle => _caret ??= new GUIStyle(FLEditorColors.BigButton) { padding = new RectOffset(2, 2, 4, 4) };
        Vector2 _pressPos;
        bool _dragging;

        static GUIStyle _dirtyStyle, _savedStyle;
        static GUIStyle DirtyStyle => _dirtyStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleLeft, normal = { textColor = FLEditorColors.Dirty } };
        static GUIStyle SavedStyle => _savedStyle ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft };

        /// <summary>§4.10 step 4: after the tầng becomes solvable the Chơi thử button pulses once.</summary>
        public void Pulse() => _pulseStart = EditorApplication.timeSinceStartup;
        public bool Pulsing => _pulseStart > 0 && EditorApplication.timeSinceStartup - _pulseStart < 1.6;

        // =================================================================== main

        public void OnGUI(FLLevelEditorWindow w, Rect r)
        {
            var level = w.CurrentLevel;
            bool narrow = r.width < 560f;
            var r1 = new Rect(r.x, r.y, r.width, Row1);
            var r2 = new Rect(r.x, r.y + Row1, r.width, Row2);
            var r3 = new Rect(r.x, r.y + Row1 + Row2, r.width, Row3);

            GUILayout.BeginArea(r1, EditorStyles.toolbar);
            try { DrawRow1(w, level, narrow); }
            finally { GUILayout.EndArea(); }

            GUILayout.BeginArea(r2);
            try { DrawRow2(w, level, r2, narrow); }
            finally { GUILayout.EndArea(); }

            if (Event.current.type == EventType.Repaint) EditorStyles.helpBox.Draw(r3, false, false, false, false);
            GUILayout.BeginArea(new Rect(r3.x + 4, r3.y + 1, r3.width - 8, r3.height - 2));
            try { DrawStateLine(w, level, r3.width - 8); }
            finally { GUILayout.EndArea(); }
        }

        // =================================================================== row 1: level selector, undo, save, help

        void DrawRow1(FLLevelEditorWindow w, FLLevelData level, bool narrow)
        {
            using (new GUILayout.HorizontalScope())
            {
                var list = FLLevelEditorUtil.LoadList(false);
                int idx = list && level ? list.levels.IndexOf(level) : -1;
                using (new EditorGUI.DisabledScope(!list || idx <= 0))
                    if (GUILayout.Button(new GUIContent("◀", "Level trước"), EditorStyles.toolbarButton, GUILayout.Width(22))) w.SelectLevel(list.levels[idx - 1]);

                string label = level ? FLFriendlyNames.Level(level) + (FLLevelEditSession.IsTemplate(level) ? " " + FLEditorColors.GlyphLock : "") : "Chọn level";
                var lc = new GUIContent(label, "Chọn level để sửa, tạo level mới, quản lý level");
                var lr = GUILayoutUtility.GetRect(lc, EditorStyles.toolbarDropDown, GUILayout.MinWidth(70), GUILayout.ExpandWidth(true));
                if (GUI.Button(lr, lc, EditorStyles.toolbarDropDown)) LevelMenu(w).DropDown(lr);

                using (new EditorGUI.DisabledScope(!list || (idx >= 0 && idx >= list.levels.Count - 1) || (idx < 0 && (!list || list.levels.Count == 0))))
                    if (GUILayout.Button(new GUIContent("▶", "Level sau"), EditorStyles.toolbarButton, GUILayout.Width(22)))
                        w.SelectLevel(list.levels[Mathf.Clamp(idx + 1, 0, list.levels.Count - 1)]);

                GUILayout.Space(6);
                string undoName = Undo.GetCurrentGroupName();
                var undoTip = string.IsNullOrEmpty(undoName) ? "Hoàn tác (Ctrl+Z)" : "Hoàn tác: " + undoName + " (Ctrl+Z)";
                if (GUILayout.Button(new GUIContent(narrow ? FLEditorColors.GlyphUndo : FLEditorColors.GlyphUndo + " Hoàn tác", undoTip), EditorStyles.toolbarButton, GUILayout.Width(narrow ? 24 : 74)))
                    FLLevelEditorUtil.Defer(Undo.PerformUndo);
                if (GUILayout.Button(new GUIContent(FLEditorColors.GlyphRedo, "Làm lại (Ctrl+Y)"), EditorStyles.toolbarButton, GUILayout.Width(24)))
                    FLLevelEditorUtil.Defer(Undo.PerformRedo);

                GUILayout.Space(6);
                if (level)
                {
                    if (FLLevelEditSession.IsDirty)
                    {
                        GUILayout.Label(new GUIContent(FLEditorColors.GlyphDot + " " + FLGlossary.Unsaved, "Có thay đổi chưa lưu. Tự lưu khi đổi level, khi chơi thử và khi đóng cửa sổ."), DirtyStyle, GUILayout.Width(66));
                        if (GUILayout.Button(new GUIContent(narrow ? "Lưu" : "Lưu  Ctrl+S", "Lưu level"), EditorStyles.toolbarButton, GUILayout.Width(narrow ? 36 : 76))) Save();
                    }
                    else GUILayout.Label(new GUIContent(FLEditorColors.GlyphOk + " " + FLGlossary.Saved, "Mọi thay đổi đã được lưu"), SavedStyle, GUILayout.Width(62));
                }
                GUILayout.Space(4);
                var hc = new GUIContent("? ▾", "Hướng dẫn, chú thích màu, phím tắt, nâng cao");
                var hr = GUILayoutUtility.GetRect(hc, EditorStyles.toolbarDropDown, GUILayout.Width(36));
                if (GUI.Button(hr, hc, EditorStyles.toolbarDropDown)) HelpMenu(w).DropDown(hr);
            }
        }

        public static void Save()
        {
            FLLevelEditSession.Save();
            FLLevelEditorUtil.Toast(FLGlossary.Saved);
        }

        GenericMenu LevelMenu(FLLevelEditorWindow w)
        {
            var m = new GenericMenu();
            var list = FLLevelEditorUtil.LoadList(false);
            if (list)
                foreach (var l in list.levels)
                {
                    if (!l) continue;
                    var st = FLLevelStateCache.Of(l);
                    bool cur = l == w.CurrentLevel;
                    string text = $"{FLEditorColors.Glyph(st)} {FLFriendlyNames.LevelShort(l)}      {l.segments.Count} tầng{(cur ? "  (đang sửa)" : "")}";
                    var lv = l;
                    m.AddItem(new GUIContent(text.Replace('/', '-')), cur, () => w.SelectLevel(lv));
                }
            if (m.GetItemCount() > 0) m.AddSeparator("");
            m.AddItem(new GUIContent("+ Tạo level mới..."), false, () => w.OpenLevelManager(true));
            m.AddItem(new GUIContent("Quản lý level..."), false, () => w.OpenLevelManager(false));
            return m;
        }

        GenericMenu HelpMenu(FLLevelEditorWindow w)
        {
            var m = new GenericMenu();
            var level = w.CurrentLevel;
            m.AddItem(new GUIContent("Chú thích màu trong Scene"), false, FLLegendWindow.Open);
            m.AddItem(new GUIContent("Phím tắt"), false, FLEditorHooks.ShowShortcuts);
            m.AddItem(new GUIContent("Mở tài liệu hướng dẫn"), false, () =>
            {
                string full = System.IO.Path.GetFullPath(GuidePath);
                if (System.IO.File.Exists(full)) EditorUtility.OpenWithDefaultApp(full);
                else FLLevelEditorUtil.Toast("Chưa có tài liệu hướng dẫn (" + GuidePath + ").");
            });
            m.AddSeparator("");
            if (level)
            {
                m.AddItem(new GUIContent("Nâng cao/Dựng scene level (lập trình)"), false, () => BuildLevelScene(level));
                m.AddItem(new GUIContent("Nâng cao/Chọn file level trong Project"), false, () => { Selection.activeObject = level; EditorGUIUtility.PingObject(level); });
            }
            else
            {
                m.AddDisabledItem(new GUIContent("Nâng cao/Dựng scene level (lập trình)"));
                m.AddDisabledItem(new GUIContent("Nâng cao/Chọn file level trong Project"));
            }
            m.AddItem(new GUIContent("Nâng cao/Chạy kiểm tra validator với 3 tầng gốc (lập trình)"), false, () => RunMenu(MenuSelfTest));
            m.AddItem(new GUIContent("Nâng cao/" + FLGlossary.HienDuLieuKyThuat), FLEditorHooks.ShowTechnical,
                      () => FLEditorHooks.ShowTechnical = !FLEditorHooks.ShowTechnical);   // raises ShowTechnicalChanged: window + Scene repaint
            return m;
        }

        static void BuildLevelScene(FLLevelData level)
        {
            string path = FLLevelSceneBuilder.LevelScenePath(level);
            bool exists = System.IO.File.Exists(FLLevelSceneBuilder.Abs(path));
            string msg = "Dựng scene chơi của level này vào\n" + path + (exists ? "\n\nScene này đã có và sẽ bị ghi đè." : "");
            if (!EditorUtility.DisplayDialog("Dựng scene level (lập trình)", msg, exists ? "Ghi đè" : "Dựng", "Huỷ")) return;
            FLLevelEditSession.Save();
            Selection.activeObject = level;
            RunMenu(MenuBuild);
        }

        static void RunMenu(string path)
        {
            FLLevelEditorUtil.Defer(() =>
            {
                if (!EditorApplication.ExecuteMenuItem(path)) FLLevelEditorUtil.Toast("Chưa chạy được: " + path);
            });
        }

        // =================================================================== row 2: tầng chips, + Tầng, CHƠI THỬ

        void DrawRow2(FLLevelEditorWindow w, FLLevelData level, Rect area, bool narrow)
        {
            var e = Event.current;
            GUILayout.Space(4);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(4);
                bool canPlay = level && level.segments.Count > 0 && !EditorApplication.isPlayingOrWillChangePlaymode;
                bool only = FLLevelEditorWindow.TestOnlySegment;
                var playContent = new GUIContent(narrow ? "▶ " + FLGlossary.ChoiThu.ToUpper() : only ? FLGlossary.PlayThisTang : FLGlossary.PlayWholeLevel,
                                                 only ? "Chơi thử tầng đang sửa (tự lưu trước)" : "Chơi thử cả level từ tầng 1 (tự lưu trước)");
                float playW = Mathf.Min(FLEditorColors.BigButton.CalcSize(playContent).x, 230f);
                float rightW = playW + 26f + 8f;

                if (level)
                {
                    GUILayout.Label(FLGlossary.Tang + ":", GUILayout.Width(36), GUILayout.Height(26));
                    float avail = area.width - rightW - 36f - 70f - 16f;
                    DrawChips(w, level, avail, e);
                    using (new EditorGUI.DisabledScope(FLLevelEditSession.IsLockedLevel(level)))
                    {
                        var pc = new GUIContent("+ " + FLGlossary.Tang, "Thêm tầng mới vào cuối level");
                        var pr = GUILayoutUtility.GetRect(pc, FLEditorColors.Chip, GUILayout.Width(62));
                        pr.y += 3;
                        if (GUI.Button(pr, pc, FLEditorColors.Chip)) AddTangMenu(w, level).DropDown(pr);
                    }
                }
                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(!canPlay))
                {
                    var br = GUILayoutUtility.GetRect(playContent, FLEditorColors.BigButton, GUILayout.Width(playW));
                    var cr = GUILayoutUtility.GetRect(new GUIContent("▾"), FLEditorColors.BigButton, GUILayout.Width(24));
                    if (GUI.Button(br, playContent, FLEditorColors.BigButton)) Play(w);
                    if (GUI.Button(cr, new GUIContent("▾", "Chọn: chơi thử tầng này hoặc cả level"), CaretStyle)) PlayMenu(w).DropDown(cr);
                    var union = Rect.MinMaxRect(br.xMin, br.yMin, cr.xMax, cr.yMax);
                    if (e.type == EventType.Repaint)
                    {
                        PlayRect = new Rect(union.x + area.x, union.y + area.y, union.width, union.height);
                        if (Pulsing)
                        {
                            float t = (float)(EditorApplication.timeSinceStartup - _pulseStart);
                            if (Mathf.Repeat(t, 0.4f) < 0.25f) DrawBorder(union, FLEditorColors.Flash, 2f);
                        }
                    }
                }
                GUILayout.Space(4);
            }

            if (_pendingRename >= 0 && e.type == EventType.Repaint)
            {
                int k = _pendingRename;
                var lv = _pendingRenameLevel;
                _pendingRename = -1; _pendingRenameLevel = null;
                if (lv && k < lv.segments.Count)
                {
                    var at = k < _chipRects.Count ? _chipRects[k] : _compactChip;
                    PopupWindow.Show(at, new RenamePopup(lv, k));   // throws ExitGUIException (expected)
                }
            }
        }

        static void DrawBorder(Rect r, Color c, float t)
        {
            EditorGUI.DrawRect(new Rect(r.x - t, r.y - t, r.width + 2 * t, t), c);
            EditorGUI.DrawRect(new Rect(r.x - t, r.yMax, r.width + 2 * t, t), c);
            EditorGUI.DrawRect(new Rect(r.x - t, r.y, t, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax, r.y, t, r.height), c);
        }

        static string ChipText(int i, FLSegState st) =>
            $"{i + 1} <color=#{ColorUtility.ToHtmlStringRGB(FLEditorColors.SegState(st))}>{FLEditorColors.Glyph(st)}</color>";

        void DrawChips(FLLevelEditorWindow w, FLLevelData level, float avail, Event e)
        {
            int n = level.segments.Count;
            int cur = w.CurrentSegmentIndex;
            const float chipW = 40f;
            if (n == 0) { GUILayout.Label("(chưa có tầng)", FLEditorColors.Hint, GUILayout.Height(26)); return; }

            if (n * (chipW + 2f) > avail)
            {
                // compact: one dropdown chip "Tầng 2/5 ▲ ▾" (all tầng with state in the menu)
                var st = FLLevelEditSession.SegmentState(cur);
                var c = new GUIContent($"{cur + 1}/{n} <color=#{ColorUtility.ToHtmlStringRGB(FLEditorColors.SegState(st))}>{FLEditorColors.Glyph(st)}</color> ▾",
                                       "Chọn tầng. Chuột phải: đổi tên, nhân bản, chuyển, xoá");
                var r = GUILayoutUtility.GetRect(c, FLEditorColors.Chip, GUILayout.Width(74));
                r.y += 3;
                if (e.type == EventType.Repaint) { _compactChip = r; _chipRects.Clear(); }
                if (e.type == EventType.MouseDown && e.button == 1 && r.Contains(e.mousePosition)) { ChipMenu(w, level, cur).DropDown(r); e.Use(); }
                else if (GUI.Button(r, c, FLEditorColors.Chip))
                {
                    var m = new GenericMenu();
                    for (int i = 0; i < n; i++)
                    {
                        int k = i;
                        var s = FLLevelEditSession.SegmentState(i);
                        string nm = level.segments[i] != null ? level.segments[i].name : "";
                        m.AddItem(new GUIContent($"{FLEditorColors.Glyph(s)} {FLFriendlyNames.Tang(i)} · {nm}".Replace('/', '-')), i == cur, () => w.SelectSegment(k, true));
                    }
                    m.DropDown(r);
                }
                return;
            }

            if (e.type == EventType.Repaint) _chipRectsNow.Clear();
            for (int i = 0; i < n; i++)
            {
                var st = FLLevelEditSession.SegmentState(i);
                string nm = level.segments[i] != null ? level.segments[i].name : "";
                var c = new GUIContent(ChipText(i, st), $"{FLFriendlyNames.Tang(i, n)} · {nm}\n{FLGlossary.SegStateLabel(st)}\nBấm: mở · Chuột phải: đổi tên, nhân bản, chuyển, xoá · Kéo: đổi thứ tự");
                var r = GUILayoutUtility.GetRect(c, FLEditorColors.Chip, GUILayout.Width(chipW));
                r.y += 3;
                if (e.type == EventType.Repaint) _chipRectsNow.Add(r);
                int id = GUIUtility.GetControlID(FocusType.Passive, r);
                switch (e.GetTypeForControl(id))
                {
                    case EventType.MouseDown:
                        if (!r.Contains(e.mousePosition)) break;
                        if (e.button == 1) { ChipMenu(w, level, i).DropDown(r); e.Use(); break; }
                        if (e.button != 0) break;
                        GUIUtility.hotControl = id;
                        _pressChip = i; _pressPos = e.mousePosition; _dragging = false; _dropAt = -1;
                        e.Use();
                        break;
                    case EventType.MouseDrag:
                        if (GUIUtility.hotControl != id) break;
                        if (!_dragging && (e.mousePosition - _pressPos).sqrMagnitude > 36f) _dragging = true;
                        if (_dragging) _dropAt = DropIndex(e.mousePosition.x);
                        e.Use();
                        w.Repaint();
                        break;
                    case EventType.MouseUp:
                        if (GUIUtility.hotControl != id) break;
                        GUIUtility.hotControl = 0;
                        e.Use();
                        int from = _pressChip, to = _dropAt;
                        bool drag = _dragging;
                        _pressChip = -1; _dragging = false; _dropAt = -1;
                        if (drag) { if (to >= 0 && to != from && to != from + 1) MoveTang(w, level, from, to > from ? to - 1 : to); }
                        else if (from == i && i != cur) w.SelectSegment(i, true);
                        break;
                    case EventType.Repaint:
                        bool hover = r.Contains(e.mousePosition);
                        FLEditorColors.Chip.Draw(r, c, id, i == cur, hover);
                        GUI.Label(r, new GUIContent("", c.tooltip));
                        break;
                }
            }
            if (e.type == EventType.Repaint) { var t = _chipRects; _chipRects = _chipRectsNow; _chipRectsNow = t; }
            if (_dragging && _dropAt >= 0 && e.type == EventType.Repaint && _chipRects.Count > 0)
            {
                float x = _dropAt < _chipRects.Count ? _chipRects[_dropAt].xMin - 2 : _chipRects[_chipRects.Count - 1].xMax + 1;
                var r0 = _chipRects[0];
                EditorGUI.DrawRect(new Rect(x, r0.y - 2, 2, r0.height + 4), EditorStyles.label.normal.textColor);
            }
        }

        int DropIndex(float x)
        {
            for (int i = 0; i < _chipRects.Count; i++) if (x < _chipRects[i].center.x) return i;
            return _chipRects.Count;
        }

        // ------------------------------------------------------------------ tầng operations (all undoable, one MutateLevel each)

        /// <summary>One guard (one toast) before a tầng op: MutateLevel would block silently-after-toast too, but the op's own
        /// success toast must not follow it.</summary>
        static bool Locked(FLLevelData level) => FLLevelEditSession.GuardLocked(level, null);

        static string NewTangName(FLLevelData l) => FLLevelEditorUtil.UniqueSegmentName(l, FLGlossary.Tang + " " + (l.segments.Count + 1));

        GenericMenu AddTangMenu(FLLevelEditorWindow w, FLLevelData level)
        {
            var m = new GenericMenu();
            m.AddItem(new GUIContent("Tầng trống"), false, () => AddTang(w, level, false));
            m.AddItem(new GUIContent("Tầng có sẵn bồn, sàn, phòng tắm, nhân vật"), false, () => AddTang(w, level, true));
            var list = FLLevelEditorUtil.LoadList(false);
            int count = 0;
            if (list)
                foreach (var src in list.levels)
                {
                    if (!src) continue;
                    for (int i = 0; i < src.segments.Count; i++)
                    {
                        var s = src.segments[i];
                        if (s == null) continue;
                        string lab = $"Chép tầng từ level khác/{FLFriendlyNames.LevelShort(src).Replace('/', '-')}/{FLFriendlyNames.Tang(i)} · {s.name.Replace('/', '-')}";
                        var seg = s;
                        m.AddItem(new GUIContent(lab), false, () => CopyTang(w, level, seg));
                        count++;
                    }
                }
            if (count == 0) m.AddDisabledItem(new GUIContent("Chép tầng từ level khác/(chưa có tầng nào)"));
            return m;
        }

        static void AddTang(FLLevelEditorWindow w, FLLevelData level, bool starter)
        {
            if (Locked(level)) return;
            string name = NewTangName(level);
            FLLevelEditSession.MutateLevel(level, "Thêm tầng", l =>
            {
                var seg = FLLevelAssets.NewStarterSegment(l, starter);   // S6: starter pieces + default camera
                seg.name = name;                                          // GD-facing default name ("Tầng N")
                l.segments.Add(seg);
            });
            w.SelectSegment(level.segments.Count - 1, true);
            FLLevelEditorUtil.Toast($"Đã thêm {FLFriendlyNames.Tang(level.segments.Count - 1)} · {FLGlossary.UndoHint}");
        }

        static void CopyTang(FLLevelEditorWindow w, FLLevelData level, FLSegmentData src)
        {
            if (Locked(level) || src == null) return;
            FLLevelEditSession.MutateLevel(level, "Chép tầng", l =>
            {
                var c = FLLevelEdit.CloneSegment(src);
                c.name = FLLevelEditorUtil.UniqueSegmentName(l, c.name);
                l.segments.Add(c);
            });
            w.SelectSegment(level.segments.Count - 1, true);
            FLLevelEditorUtil.Toast($"Đã chép thành {FLFriendlyNames.Tang(level.segments.Count - 1)} · {FLGlossary.UndoHint}");
        }

        GenericMenu ChipMenu(FLLevelEditorWindow w, FLLevelData level, int i)
        {
            var m = new GenericMenu();
            int n = level.segments.Count;
            bool locked = FLLevelEditSession.IsLockedLevel(level);
            void Item(string label, bool enabled, GenericMenu.MenuFunction f)
            {
                if (enabled && !locked) m.AddItem(new GUIContent(label), false, f);
                else m.AddDisabledItem(new GUIContent(label));
            }
            m.AddDisabledItem(new GUIContent(FLFriendlyNames.Tang(i, n) + " · " + (level.segments[i]?.name ?? "").Replace('/', '-')));
            m.AddSeparator("");
            // PopupWindow.Show needs a GUI context: opened on the next repaint of the top bar (DrawRow2)
            Item("Đổi tên...", true, () => { _pendingRename = i; _pendingRenameLevel = level; w.Repaint(); });
            Item("Nhân bản tầng", true, () => DuplicateTang(w, level, i));
            Item("Chuyển sang trái", i > 0, () => MoveTang(w, level, i, i - 1));
            Item("Chuyển sang phải", i < n - 1, () => MoveTang(w, level, i, i + 1));
            m.AddSeparator("");
            Item(n > 1 ? "Xoá tầng..." : "Xoá tầng... (level cần ít nhất 1 tầng)", n > 1, () => DeleteTang(w, level, i));
            if (locked) { m.AddSeparator(""); m.AddDisabledItem(new GUIContent(FLGlossary.LockedShort)); }
            return m;
        }

        static void DuplicateTang(FLLevelEditorWindow w, FLLevelData level, int i)
        {
            if (Locked(level) || i < 0 || i >= level.segments.Count) return;
            FLLevelEditSession.MutateLevel(level, "Nhân bản tầng", l =>
            {
                var c = FLLevelEdit.CloneSegment(l.segments[i]);
                c.name = FLLevelEditorUtil.UniqueSegmentName(l, l.segments[i].name + " (bản sao)");
                l.segments.Insert(i + 1, c);
            });
            w.SelectSegment(i + 1, true);
            FLLevelEditorUtil.Toast($"Đã nhân bản thành {FLFriendlyNames.Tang(i + 1)} · {FLGlossary.UndoHint}");
        }

        static void MoveTang(FLLevelEditorWindow w, FLLevelData level, int from, int to)
        {
            if (Locked(level) || from < 0 || from >= level.segments.Count) return;
            to = Mathf.Clamp(to, 0, level.segments.Count - 1);
            if (to == from) return;
            bool wasOpen = w.CurrentSegmentIndex == from;
            FLLevelEditSession.MutateLevel(level, "Đổi thứ tự tầng", l =>
            {
                var s = l.segments[from];
                l.segments.RemoveAt(from);
                l.segments.Insert(to, s);
            });
            // the open tầng keeps being open (MutateLevel follows it by identity); a moved chip becomes the open one
            w.SelectSegment(wasOpen ? to : FLLevelEditSession.Level == level ? FLLevelEditSession.SegmentIndex : to, true);
            FLLevelEditorUtil.Toast($"Đã chuyển thành {FLFriendlyNames.Tang(to)} · {FLGlossary.UndoHint}");
        }

        static void DeleteTang(FLLevelEditorWindow w, FLLevelData level, int i)
        {
            if (Locked(level) || i < 0 || i >= level.segments.Count || level.segments.Count <= 1) return;
            var s = level.segments[i];
            string msg = $"Xoá {FLFriendlyNames.Tang(i)} \"{s?.name}\" ({s?.pieces.Count ?? 0} mảnh)?\n\nLấy lại được bằng Ctrl+Z.";
            // ok (Enter) = Huỷ; only the explicit "Xoá tầng" button deletes
            if (EditorUtility.DisplayDialogComplex("Xoá tầng", msg, "Huỷ (mặc định)", "", "Xoá tầng") != 2) return;
            FLLevelEditSession.MutateLevel(level, "Xoá tầng", l => l.segments.RemoveAt(i));
            w.SelectSegment(Mathf.Min(i, level.segments.Count - 1), true);
            FLLevelEditorUtil.Toast($"Đã xoá {FLFriendlyNames.Tang(i)} · {FLGlossary.UndoHint}");
        }

        /// <summary>"Đổi tên..." on a tầng chip: one text field, Enter = OK, Esc = cancel.</summary>
        sealed class RenamePopup : PopupWindowContent
        {
            readonly FLLevelData _level;
            readonly int _index;
            string _name;
            bool _focused;

            public RenamePopup(FLLevelData level, int index)
            {
                _level = level; _index = index;
                _name = level && index >= 0 && index < level.segments.Count ? level.segments[index].name : "";
            }

            public override Vector2 GetWindowSize() => new Vector2(260, 74);

            public override void OnGUI(Rect rect)
            {
                if (!_level || _index < 0 || _index >= _level.segments.Count) { editorWindow.Close(); return; }
                GUILayout.Label("Tên " + FLFriendlyNames.Tang(_index).ToLower(), EditorStyles.boldLabel);
                var e = Event.current;
                bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { editorWindow.Close(); e.Use(); return; }
                GUI.SetNextControlName("FLTangName");
                _name = EditorGUILayout.TextField(_name);
                if (!_focused) { EditorGUI.FocusTextInControl("FLTangName"); _focused = true; }
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Huỷ", GUILayout.Width(60))) { editorWindow.Close(); return; }
                    if (GUILayout.Button("Đổi tên", GUILayout.Width(70)) || enter) Apply();
                }
            }

            void Apply()
            {
                string n = (_name ?? "").Trim();
                if (n.Length == 0) { editorWindow.Close(); return; }
                for (int i = 0; i < _level.segments.Count; i++)
                    if (i != _index && _level.segments[i] != null && _level.segments[i].name == n)
                    {
                        FLLevelEditorUtil.Toast("Tên này đã có ở " + FLFriendlyNames.Tang(i) + ". Chọn tên khác.");
                        return;
                    }
                if (!FLLevelEditSession.GuardLocked(_level, null))
                {
                    int k = _index;
                    FLLevelEditSession.MutateLevel(_level, "Đổi tên tầng", l => l.segments[k].name = n);
                    FLLevelEditorUtil.Toast($"Đã đổi tên {FLFriendlyNames.Tang(k)} · {FLGlossary.UndoHint}");
                }
                editorWindow.Close();
            }
        }

        // ------------------------------------------------------------------ CHƠI THỬ

        GenericMenu PlayMenu(FLLevelEditorWindow w)
        {
            var m = new GenericMenu();
            bool only = FLLevelEditorWindow.TestOnlySegment;
            m.AddItem(new GUIContent("Chơi thử tầng này (nhanh hơn)"), only, () => { FLLevelEditorWindow.TestOnlySegment = true; w.Repaint(); });
            m.AddItem(new GUIContent("Chơi thử cả level"), !only, () => { FLLevelEditorWindow.TestOnlySegment = false; w.Repaint(); });
            return m;
        }

        /// <summary>FLLevelTestRunner.StartTest with friendly error titles (B11). The runner saves (B8) and asks
        /// "Sửa lỗi đầu tiên" (default) / "Vẫn chơi thử" when the tầng has errors (§4.13): no second dialog here.</summary>
        public static void Play(FLLevelEditorWindow w)
        {
            var level = w.CurrentLevel;
            int seg = w.CurrentSegmentIndex;
            bool only = FLLevelEditorWindow.TestOnlySegment;
            if (!level || level.segments.Count == 0) return;
            FLLevelEditorUtil.Defer(() => FLLevelTestRunner.StartTest(level, seg, only, m =>
            {
                var s = m != null && m.segmentIndex >= 0 && m.segmentIndex < level.segments.Count ? level.segments[m.segmentIndex] : FLLevelEditSession.Segment;
                return FLMessageCatalog.Title(s, m);
            }));
        }

        // =================================================================== row 3: state line

        void DrawStateLine(FLLevelEditorWindow w, FLLevelData level, float width)
        {
            using (new GUILayout.HorizontalScope())
            {
                var stateText = new GUIContent(FLGlossary.EditingLine(level, w.CurrentSegmentIndex), level ? "Công cụ: " + ToolLabel() : null);
                float sw = FLEditorColors.StateLine.CalcSize(stateText).x;
                GUILayout.Label(stateText, FLEditorColors.StateLine, GUILayout.Height(20), GUILayout.MaxWidth(Mathf.Max(80, width - 150)));
                GUILayout.FlexibleSpace();
                if (!level) return;

                var gridC = new GUIContent(FLLevelEditTool.GridOn ? $"{FLGlossary.Luoi} {FLLevelEditTool.GridStepValue:0.##}" : FLGlossary.Luoi + ": tắt",
                                           "Bấm: bật / tắt lưới (phím G trong Scene; [ ] đổi bước 1 / 0.5 / 0.25)");
                var backC = new GUIContent(FLLevelEditTool.PickBackdrop ? "Nền: bấm chọn được" : "Nền đang khoá",
                                           FLLevelEditTool.PickBackdrop ? "Bấm để khoá lại nền, sàn, phòng tắm (không bấm chọn được trong Scene)"
                                                                        : "Tường nền, sàn, phòng tắm không bấm chọn được trong Scene. Bấm để mở khoá.");
                float chipsW = FLEditorColors.Chip.CalcSize(gridC).x + FLEditorColors.Chip.CalcSize(backC).x + 8;
                var toolC = new GUIContent("Công cụ: " + ToolLabel());
                float toolW = EditorStyles.miniLabel.CalcSize(toolC).x;
                if (sw + chipsW + toolW + 24 < width) GUILayout.Label(toolC, EditorStyles.miniLabel, GUILayout.Height(20));   // narrow: tool only in the tooltip
                GUILayout.Space(6);
                if (GUILayout.Button(gridC, FLEditorColors.Chip)) { FLLevelEditTool.ToggleGrid(); SceneView.RepaintAll(); }
                if (GUILayout.Button(backC, FLEditorColors.Chip)) { FLLevelEditTool.PickBackdrop = !FLLevelEditTool.PickBackdrop; SceneView.RepaintAll(); }
            }
        }

        static string ToolLabel()
        {
            switch (FLLevelEditTool.Mode)
            {
                case FLEditMode.Place: return "Đặt: " + FLGlossary.PieceName(FLLevelEditTool.Placing);
                case FLEditMode.PickFinal: return "Chọn ống đích";
                default: return "Chọn & kéo";
            }
        }

        // =================================================================== testing state (§4.5)

        public static float TestingHeight => 30f;

        public static void DrawTesting(Rect r, FLLevelData level, int segIndex)
        {
            GUILayout.BeginArea(r, EditorStyles.helpBox);
            try
            {
                using (new GUILayout.HorizontalScope())
                {
                    string what = level ? FLFriendlyNames.Level(level) + (FLLevelEditorWindow.TestOnlySegment ? " · " + FLFriendlyNames.Tang(segIndex) : " · cả level") : "level";
                    GUILayout.Label(new GUIContent("ĐANG CHƠI THỬ: " + what + "   — thoát Play (Ctrl+P) để quay lại chỉnh sửa"), FLEditorColors.StateLine, GUILayout.Height(22));
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(new GUIContent("■ Dừng", "Thoát Play, quay lại chỉnh sửa"), GUILayout.Width(70), GUILayout.Height(22)))
                        EditorApplication.isPlaying = false;
                }
            }
            finally { GUILayout.EndArea(); }
        }
    }
}
