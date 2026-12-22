using System;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Level Editor window for game designers (UX spec §4.4). One window:
    ///   top bar (FLTopBar: level selector, tầng chips, Undo/Redo, Chưa lưu, CHƠI THỬ, state line),
    ///   banners (template lock, another scene open),
    ///   middle: Bảng mảnh (S2) | Thuộc tính (S3) in two columns from 560 px, else one column with a 2-button switch,
    ///           or "Quản lý level" / "Tạo level mới" (FLLevelManagerPanel), or the welcome card (FLOnboarding),
    ///   bottom: Việc cần làm (S4), resizable, collapsible to one summary row,
    ///   overlays: toasts (FLLevelEditorUtil.Toast host), shortcut sheet, coach marks.
    /// Picking a level or a tầng always opens it in the edit scene (no "open scene" step).
    /// </summary>
    public class FLLevelEditorWindow : EditorWindow
    {
        const string PrefOnlySegment = "FL_LE_TestOnlySegment", PrefPaletteFrac = "FL_LE_PaletteFrac", PrefBottomFrac = "FL_LE_BottomFrac",
                     PrefBottomCollapsed = "FL_LE_BottomCollapsed";
        static Color Divider => FLEditorColors.Divider;   // neutral splitter line, no meaning
        const float MinW = 420f, MinH = 480f, TwoColumnWidth = 560f, BottomMin = 90f, SplitH = 10f, SummaryRow = 22f;

        // kept for panels written against the old tabbed window (CONTRACT §2: add, not remove, during the parallel phase)
        public const int TabPalette = 0, TabSettings = 1, TabPiece = 2, TabValidation = 3;

        [SerializeField] FLLevelData _level;
        [SerializeField] int _segIndex;
        [SerializeField] int _narrowTab;   // one-column mode: 0 = Bảng mảnh, 1 = Thuộc tính

        FLTopBar _top;
        FLLevelManagerPanel _manager;
        FLOnboarding _onboarding;
        FLPalettePanel _palette;
        FLPieceInspectorPanel _inspector;
        FLValidationPanel _validation;
        bool _resizeCols, _resizeBottom, _showShortcuts;
        Rect _shortcutRect;
        double _nextToastRepaint;
        string _solvableKey; bool _solvable;

        public FLLevelData CurrentLevel => _level;
        public int CurrentSegmentIndex => _segIndex;
        public static bool TestOnlySegment { get => EditorPrefs.GetBool(PrefOnlySegment, true); set => EditorPrefs.SetBool(PrefOnlySegment, value); }

        /// <summary>"? > Nâng cao > Hiện dữ liệu kỹ thuật": panels show uid, node names, ports with coordinates. The one shared
        /// setting (<see cref="FLEditorHooks.ShowTechnical"/>), also read by the inspector and the checklist.</summary>
        public static bool ShowTechnical { get => FLEditorHooks.ShowTechnical; set => FLEditorHooks.ShowTechnical = value; }

        /// <summary>Spec name of FLEditorHooks.FlashPaletteItem ("Chỉ cho tôi"): scrolls + flashes the palette cell.</summary>
        public static bool FlashPaletteItem(string pieceId) => FLEditorHooks.FlashPaletteItem(pieceId);

        /// <summary>Old tab API, mapped onto the new layout: Palette / Piece / Settings switch the one-column view, Validation
        /// expands the checklist.</summary>
        public int Tab
        {
            get => _narrowTab == 0 ? TabPalette : FLLevelEditSession.Selection.Count > 0 ? TabPiece : TabSettings;
            set
            {
                if (value == TabValidation) BottomCollapsed = false;
                else _narrowTab = value == TabPalette ? 0 : 1;
                Repaint();
            }
        }

        float PaletteFrac { get => EditorPrefs.GetFloat(PrefPaletteFrac, 0.45f); set => EditorPrefs.SetFloat(PrefPaletteFrac, value); }
        float BottomFrac { get => EditorPrefs.GetFloat(PrefBottomFrac, 0.3f); set => EditorPrefs.SetFloat(PrefBottomFrac, value); }
        static bool BottomCollapsed { get => EditorPrefs.GetBool(PrefBottomCollapsed, false); set => EditorPrefs.SetBool(PrefBottomCollapsed, value); }

        // =================================================================== open

        [MenuItem("FlowLegend/Level Editor/Nâng cao/Editor Flow Legend (bản cũ)", false, 320)]   // Ctrl+Alt+L mở PRLevelEditorWindow
        public static FLLevelEditorWindow ShowWindow()
        {
            var w = GetWindow<FLLevelEditorWindow>();
            w.titleContent = new GUIContent("Flow Legend (cũ)", EditorGUIUtility.IconContent("d_Grid.Default").image);
            w.minSize = new Vector2(MinW, MinH);
            w.Show();
            return w;
        }

        /// <summary>Opens the window on a level (and its tầng in the edit scene unless <paramref name="openScene"/> is false).</summary>
        public static void OpenLevel(FLLevelData level, int segIndex, bool openScene = true)
        {
            var w = ShowWindow();
            w._level = level;
            w._segIndex = level ? Mathf.Clamp(segIndex, 0, Mathf.Max(0, level.segments.Count - 1)) : 0;
            if (openScene && level && level.segments.Count > 0) w.OpenInScene();
            w.Focus();
            w.Repaint();
        }

        void OnEnable()
        {
            minSize = new Vector2(MinW, MinH);
            _top = new FLTopBar();
            _manager = new FLLevelManagerPanel();
            _onboarding = new FLOnboarding();
            _palette = new FLPalettePanel();
            _inspector = new FLPieceInspectorPanel();
            _validation = new FLValidationPanel();
            _palette.OnEnable(this);   // "Chỉ cho tôi" flash works before the palette is first drawn
            FLLevelEditSession.Changed += OnDataChanged;
            FLLevelEditSession.SelectionChanged += OnSelectionChanged;
            FLLevelEditSession.ReportChanged += OnReportChanged;
            FLLevelEditSession.SessionChanged += OnSessionChanged;
            FLLevelEditSession.SegmentStatesChanged += Repaint;
            FLLevelStateCache.Changed += Repaint;
            FLLevelEditorUtil.ToastsChanged += Repaint;
            FLLevelEditorUtil.ToastHosted = true;
            FLLevelEditTool.HintChanged += Repaint;
            FLEditorHooks.ShortcutsRequested += OnShortcuts;
            FLEditorHooks.InspectorRequested += OnInspectorRequested;
            FLEditorHooks.LegendRequested += FLLegendWindow.Open;   // tour removed; legend = utility window
            FLEditorHooks.PaletteFlashRequested += OnPaletteFlash;
            FLLevelTestRunner.Restored += OnRestored;
            FLEditorHooks.ShowTechnicalChanged += Repaint;
            Undo.undoRedoPerformed += Repaint;
            EditorApplication.playModeStateChanged += OnPlayMode;
            if (!_level && FLLevelEditSession.Level) { _level = FLLevelEditSession.Level; _segIndex = Mathf.Max(0, FLLevelEditSession.SegmentIndex); }
        }

        void OnDisable()
        {
            FLLevelEditSession.Changed -= OnDataChanged;
            FLLevelEditSession.SelectionChanged -= OnSelectionChanged;
            FLLevelEditSession.ReportChanged -= OnReportChanged;
            FLLevelEditSession.SessionChanged -= OnSessionChanged;
            FLLevelEditSession.SegmentStatesChanged -= Repaint;
            FLLevelStateCache.Changed -= Repaint;
            FLLevelEditorUtil.ToastsChanged -= Repaint;
            FLLevelEditorUtil.ToastHosted = false;
            FLLevelEditTool.HintChanged -= Repaint;
            FLEditorHooks.ShortcutsRequested -= OnShortcuts;
            FLEditorHooks.InspectorRequested -= OnInspectorRequested;
            FLEditorHooks.LegendRequested -= FLLegendWindow.Open;
            FLEditorHooks.PaletteFlashRequested -= OnPaletteFlash;
            FLLevelTestRunner.Restored -= OnRestored;
            FLEditorHooks.ShowTechnicalChanged -= Repaint;
            Undo.undoRedoPerformed -= Repaint;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            _palette?.OnDisable();
            // B8: closing the window (or a domain reload) saves the open level; never while playing (the Chơi thử copy)
            if (!EditorApplication.isPlaying) FLLevelEditSession.SaveIfDirty();
        }

        // =================================================================== events

        void OnDataChanged()
        {
            if (FLLevelEditSession.Level) FLLevelStateCache.Invalidate(FLLevelEditSession.Level);
            Repaint();
        }

        void OnSelectionChanged()
        {
            if (FLLevelEditSession.Selection.Count > 0) _narrowTab = 1;   // one-column mode: show Thuộc tính
            Repaint();
        }

        void OnSessionChanged()
        {
            if (FLLevelEditSession.Level)
            {
                _level = FLLevelEditSession.Level;
                _segIndex = Mathf.Max(0, FLLevelEditSession.SegmentIndex);
            }
            Repaint();
        }

        /// <summary>§4.10 step 4: the CHƠI THỬ button pulses once when the open tầng becomes solvable with no error.</summary>
        void OnReportChanged()
        {
            var r = FLLevelEditSession.LastReport;
            if (r != null && FLLevelEditSession.ReportFresh && FLLevelEditSession.Level)
            {
                string key = FLLevelAssets.LevelGuid(FLLevelEditSession.Level) + "|" + FLLevelEditSession.SegmentIndex;
                bool ok = !r.HasErrors && r.solve != null && r.solve.solvable;
                if (key != _solvableKey) { _solvableKey = key; _solvable = ok; }
                else
                {
                    if (ok && !_solvable) _top?.Pulse();
                    _solvable = ok;
                }
            }
            Repaint();
        }

        void OnShortcuts() { _showShortcuts = true; Focus(); Repaint(); }
        void OnInspectorRequested() { _narrowTab = 1; Repaint(); }
        void OnPaletteFlash(string id) { _narrowTab = 0; Repaint(); }

        void OnRestored(FLLevelData level, int seg)
        {
            _level = level; _segIndex = seg;
            FLLevelEditorUtil.Toast("Đã quay lại " + FLFriendlyNames.Level(level) + " · " + FLFriendlyNames.Tang(seg));
            Repaint();
        }

        void OnPlayMode(PlayModeStateChange s) => Repaint();

        /// <summary>Called by the manager after "Tạo level": expand the checklist and, for a starter level, the "Bắt đầu" card.</summary>
        public void OnLevelCreated(FLLevelData level, bool starter)
        {
            BottomCollapsed = false;
            _narrowTab = 0;
            if (starter && !_onboarding.Active) _onboarding.BeginStartCard(level);
            Repaint();
        }

        public void OpenLevelManager(bool create)
        {
            _manager.Open(create);
            Repaint();
        }

        // =================================================================== selection API (panels)

        /// <summary>Picks a level: it opens right away on tầng 1 in the edit scene (§4.1 principle 2).</summary>
        public void SelectLevel(FLLevelData level)
        {
            if (_level == level && (level == null || SessionMatches)) return;
            _level = level;
            _segIndex = 0;
            if (level && level.segments.Count > 0) OpenInScene();
            Repaint();
        }

        public void SelectSegment(int index, bool openInScene)
        {
            if (!_level) return;
            _segIndex = Mathf.Clamp(index, 0, Mathf.Max(0, _level.segments.Count - 1));
            if (openInScene && _level.segments.Count > 0) OpenInScene();
            Repaint();
        }

        /// <summary>Opens the window's level + tầng in the edit scene. When another scene is active the open (and Unity's save
        /// prompt) runs on the next editor tick, outside OnGUI.</summary>
        void OpenInScene()
        {
            var level = _level; int seg = _segIndex;
            if (!level) return;
            if (FLLevelEditSession.IsEditSceneActive) FLLevelEditSession.Open(level, seg);
            else FLLevelEditorUtil.Defer(() => FLLevelEditSession.Open(level, seg));
        }

        /// <summary>True when the open edit session shows this window's level + tầng.</summary>
        public bool SessionMatches =>
            FLLevelEditSession.IsOpen && FLLevelEditSession.Level == _level && FLLevelEditSession.SegmentIndex == _segIndex;

        // =================================================================== GUI

        void OnGUI()
        {
            if (_level && _level.segments.Count > 0 && _segIndex >= _level.segments.Count) _segIndex = _level.segments.Count - 1;
            var e = Event.current;
            var full = new Rect(0, 0, position.width, position.height);
            HandleKeys(e);

            // overlays are drawn last but must win the mouse: hide a press over them (or anywhere while a modal overlay is up)
            // from everything drawn before them, then give it back to the overlays
            EventType saved = e.type;
            bool modal = _onboarding.Active || _showShortcuts;
            bool block = BlockedByOverlay(e, modal);
            if (block) e.type = EventType.Ignore;

            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                DrawPlaying(full);
                if (block) e.type = saved;
                DrawToasts(full);
                return;
            }

            float y = 0f;
            var topRect = new Rect(0, y, full.width, FLTopBar.Height);
            Guard(() => _top.OnGUI(this, topRect));
            _onboarding.SetTarget(FLOnboarding.Target.TopBar, topRect);
            y += FLTopBar.Height;

            y = DrawBanners(full, y);

            var list = FLLevelEditorUtil.LoadList(false);
            bool noLevels = !list || list.levels.Count == 0;
            var rest = new Rect(0, y, full.width, Mathf.Max(0, full.height - y));

            if (_manager.IsOpen && (_level || _manager.Creating || !noLevels))
            {
                if (_level && !_manager.Creating) DrawWithBottom(rest, mid => _manager.OnGUI(this, Inset(mid)), false);
                else _manager.OnGUI(this, Inset(rest));
            }
            else if (noLevels || !_level)
            {
                if (_manager.IsOpen) _manager.OnGUI(this, Inset(rest));
                else if (noLevels)
                    FLOnboarding.DrawWelcome(Inset(rest), () => OpenLevelManager(true), OpenTemplate,
                                             FLLevelAssets.TemplateLevel() || FLLevelTextMigration.HasLegacyLevels, FLLevelEditSession.Library);
                else DrawPickLevel(Inset(rest), list);
            }
            else
            {
                _onboarding.MaybeBeginFirstRun(true);
                DrawWithBottom(rest, DrawMiddle, true);
            }

            if (block) e.type = saved;
            if (_startCardDue) { _startCardDue = false; _onboarding.DrawStartCard(_startPal, _startBeside, _startWide); }
            DrawShortcuts(full);
            _onboarding.DrawOverlay(this, full);
            DrawToasts(full);
            if (block && modal && e.type == saved) e.Use();   // a press outside the card does nothing
        }

        static Rect Inset(Rect r) => new Rect(r.x + 6, r.y + 4, Mathf.Max(0, r.width - 12), Mathf.Max(0, r.height - 8));

        /// <summary>Runs one panel's OnGUI; an exception of one slice does not take the whole window down.</summary>
        static void Guard(Action a)
        {
            try { a(); }
            catch (ExitGUIException) { throw; }
            catch (Exception ex) { FLLevelEditorUtil.LogOnce(ex); }
        }

        /// <summary>Only presses are hidden (MouseDown, wheel, context click, drag-and-drop): MouseDrag / MouseUp of a control that
        /// already owns the mouse (splitters, palette drags) must keep flowing.</summary>
        bool BlockedByOverlay(Event e, bool modal)
        {
            bool press = e.type == EventType.MouseDown || e.type == EventType.ScrollWheel || e.type == EventType.ContextClick ||
                         e.type == EventType.DragUpdated || e.type == EventType.DragPerform;
            if (!press) return false;
            if (modal) return true;
            var p = e.mousePosition;
            if (_onboarding.StartCardVisible && _onboarding.StartCardRect.Contains(p)) return true;
            foreach (var r in _toastRects) if (r.Contains(p)) return true;
            return false;
        }

        void HandleKeys(Event e)
        {
            if (e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.S && (e.control || e.command) && _level)
            {
                FLTopBar.Save();
                e.Use();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                if (_onboarding.Active) _onboarding.End(true);
                else if (_showShortcuts) _showShortcuts = false;
                else if (_manager.IsOpen) _manager.Close();
                else if (_narrowTab == 1 && position.width < TwoColumnWidth) _narrowTab = 0;
                else return;
                e.Use();
                Repaint();
            }
        }

        // ------------------------------------------------------------------ banners (§4.5)

        float DrawBanners(Rect full, float y)
        {
            if (!_level) return y;
            bool other = !SessionMatches;
            bool locked = FLLevelEditSession.Level == _level && FLLevelEditSession.IsLockedLevel(_level);
            if (locked)
            {
                var r = new Rect(4, y + 3, full.width - 8, 56);
                GUILayout.BeginArea(r, FLEditorColors.Card);
                try
                {
                    GUILayout.Label(FLEditorColors.GlyphLock + " " + FLGlossary.TemplateBanner, FLEditorColors.StepRowCurrent);
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Space(18);
                        if (GUILayout.Button(FLGlossary.MakeCopy, GUILayout.Height(20)))
                        {
                            var src = _level;
                            // S6 backend: saves, copies (not a template), opens the copy at the same tầng, toasts
                            FLLevelEditorUtil.Defer(() => FLLevelEditSession.MakeEditableCopy(src));
                        }
                        if (GUILayout.Button(FLGlossary.UnlockAnyway, GUILayout.Height(20)))
                        {
                            FLLevelEditSession.Unlock();
                            FLLevelEditorUtil.Toast("Đã mở khoá level mẫu đến khi đóng Unity. Cẩn thận: sửa ở đây là sửa bản gốc.");
                        }
                        GUILayout.FlexibleSpace();
                    }
                }
                finally { GUILayout.EndArea(); }
                y += 62;
            }
            if (other && _level.segments.Count > 0)
            {
                var r = new Rect(4, y + 3, full.width - 8, 28);
                GUILayout.BeginArea(r, EditorStyles.helpBox);
                try
                {
                    using (new GUILayout.HorizontalScope())
                    {
                        string why = FLLevelEditSession.IsEditSceneActive ? "Level này chưa mở trong Scene." : FLGlossary.OtherSceneOpen;
                        GUILayout.Label(FLEditorColors.GlyphInfo + " " + why, GUILayout.Height(20));
                        var label = FLGlossary.BackToEdit + " " + FLFriendlyNames.Level(_level) + " · " + FLFriendlyNames.Tang(_segIndex);
                        if (GUILayout.Button(new GUIContent(label, "Mở lại scene chỉnh sửa với level và tầng này"), GUILayout.Height(20), GUILayout.ExpandWidth(true)))
                        {
                            var l = _level; int s = _segIndex;
                            FLLevelEditorUtil.Defer(() => FLLevelEditSession.Open(l, s));
                        }
                    }
                }
                finally { GUILayout.EndArea(); }
                y += 34;
            }
            return y;
        }

        void DrawPlaying(Rect full)
        {
            bool testing = FLLevelTestRunner.IsTesting;
            if (testing) FLTopBar.DrawTesting(new Rect(0, 0, full.width, FLTopBar.TestingHeight), _level, _segIndex);
            var r = Inset(new Rect(0, testing ? FLTopBar.TestingHeight : 0, full.width, full.height - (testing ? FLTopBar.TestingHeight : 0)));
            GUILayout.BeginArea(r);
            try
            {
                GUILayout.Space(10);
                GUILayout.Label(testing ? "Đang chơi thử. Thoát Play (Ctrl+P) để quay lại đúng level, tầng và chỗ đang xem."
                                        : "Unity đang Play. Thoát Play (Ctrl+P) để chỉnh level.", FLEditorColors.Card);
            }
            finally { GUILayout.EndArea(); }
        }

        void DrawPickLevel(Rect area, FLLevelList list)
        {
            GUILayout.BeginArea(area);
            try
            {
                using (new GUILayout.VerticalScope(FLEditorColors.Card))
                {
                    GUILayout.Label("Chọn một level ở ô ▾ phía trên, hoặc tạo level mới.", FLEditorColors.StepRow);
                    using (new GUILayout.HorizontalScope())
                    {
                        FLLevelData first = null;
                        foreach (var l in list.levels) if (l) { first = l; break; }
                        using (new EditorGUI.DisabledScope(!first))
                            if (GUILayout.Button(first ? "Mở " + FLFriendlyNames.Level(first) : "Mở level", GUILayout.Height(24))) SelectLevel(first);
                        if (GUILayout.Button("+ Tạo level mới...", GUILayout.Height(24))) OpenLevelManager(true);
                        GUILayout.FlexibleSpace();
                    }
                }
            }
            finally { GUILayout.EndArea(); }
        }

        /// <summary>The text Level mẫu; before the one-time migration (no Level_n.txt yet) it offers to convert the old
        /// .asset levels first.</summary>
        void OpenTemplate()
        {
            var l = FLLevelAssets.TemplateLevel();
            if (!l && FLLevelTextMigration.HasLegacyLevels && FLLevelTextMigration.Migrate(true) > 0) l = FLLevelAssets.TemplateLevel();
            if (l) SelectLevel(l);
        }

        // ------------------------------------------------------------------ middle + bottom (§4.4 layout rules)

        void DrawWithBottom(Rect rest, Action<Rect> drawMiddle, bool needsSession)
        {
            bool collapsed = BottomCollapsed && !(_onboarding.Active && _onboarding.Step == FLOnboarding.Target.Checklist);
            float bottomH;
            if (collapsed) bottomH = SummaryRow;
            else
            {
                float maxB = Mathf.Max(BottomMin, rest.height - 150f);
                bottomH = Mathf.Clamp(rest.height * BottomFrac, BottomMin, maxB);
            }
            var middle = new Rect(rest.x, rest.y, rest.width, Mathf.Max(0, rest.height - bottomH - SplitH));
            var split = new Rect(rest.x, middle.yMax, rest.width, SplitH);
            var bottom = new Rect(rest.x, split.yMax, rest.width, Mathf.Max(0, rest.yMax - split.yMax));

            // another scene open: panels greyed (the banner above has the single "Quay lại chỉnh sửa" button)
            using (new EditorGUI.DisabledScope(needsSession && !SessionMatches))
                drawMiddle(middle);

            if (collapsed)
            {
                var row = new Rect(rest.x, middle.yMax, rest.width, SplitH + bottomH);
                DrawCollapsedChecklist(row);
                _onboarding.SetTarget(FLOnboarding.Target.Checklist, row);
                return;
            }
            DrawBottomSplitter(split, rest);
            using (new EditorGUI.DisabledScope(!SessionMatches))
                Guard(() => _validation.OnGUI(this, bottom));
            _onboarding.SetTarget(FLOnboarding.Target.Checklist, bottom);
        }

        void DrawMiddle(Rect mid)
        {
            bool wide = mid.width >= TwoColumnWidth;
            Rect pal, insp;
            if (wide)
            {
                float lw = Mathf.Clamp(mid.width * PaletteFrac, 180f, mid.width - 220f);
                pal = new Rect(mid.x, mid.y, lw, mid.height);
                var split = new Rect(mid.x + lw, mid.y, 5, mid.height);
                insp = new Rect(split.xMax, mid.y, mid.xMax - split.xMax, mid.height);
                DrawColumnSplitter(split, mid);
                Guard(() => _palette.OnGUI(this, pal));
                Guard(() => _inspector.OnGUI(this, Inset(insp)));
                _onboarding.SetTarget(FLOnboarding.Target.Palette, pal);
                _onboarding.SetTarget(FLOnboarding.Target.Inspector, insp);
            }
            else
            {
                if (_onboarding.Active)
                {
                    if (_onboarding.Step == FLOnboarding.Target.Palette) _narrowTab = 0;
                    else if (_onboarding.Step == FLOnboarding.Target.Inspector) _narrowTab = 1;
                }
                var sw = new Rect(mid.x + 6, mid.y + 4, mid.width - 12, 22);
                int n = FLLevelEditSession.Selection.Count;
                var labels = new[] { new GUIContent(FLGlossary.BangManh), new GUIContent(n > 0 ? $"{FLGlossary.ThuocTinh} ({n})" : FLGlossary.ThuocTinh) };
                _narrowTab = GUI.Toolbar(sw, _narrowTab, labels);
                var body = new Rect(mid.x, sw.yMax + 4, mid.width, Mathf.Max(0, mid.yMax - sw.yMax - 4));
                pal = insp = body;
                if (_narrowTab == 0) Guard(() => _palette.OnGUI(this, body));
                else Guard(() => _inspector.OnGUI(this, Inset(body)));
                _onboarding.SetTarget(FLOnboarding.Target.Palette, body);
                _onboarding.SetTarget(FLOnboarding.Target.Inspector, body);
            }
            _onboarding.TickStartCard();
            if (_narrowTab != 0 && !wide && _onboarding.StartCardVisible) _narrowTab = 0;
            _startPal = pal; _startBeside = insp; _startWide = wide; _startCardDue = true;   // drawn with the overlays
        }

        Rect _startPal, _startBeside;
        bool _startWide, _startCardDue;

        void DrawColumnSplitter(Rect r, Rect mid)
        {
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(r.x + 2, r.y, 1, r.height), Divider);   // neutral divider
            EditorGUIUtility.AddCursorRect(r, MouseCursor.ResizeHorizontal);
            var e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { _resizeCols = true; e.Use(); }
            if (_resizeCols && e.type == EventType.MouseDrag)
            {
                PaletteFrac = Mathf.Clamp((e.mousePosition.x - mid.x) / Mathf.Max(1f, mid.width), 0.25f, 0.7f);
                Repaint(); e.Use();
            }
            if (e.rawType == EventType.MouseUp) _resizeCols = false;
        }

        void DrawBottomSplitter(Rect r, Rect rest)
        {
            var e = Event.current;
            var handle = new Rect(r.x, r.y, r.width - 90, r.height);
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(r.x, r.y + r.height * 0.5f, r.width, 1), Divider);   // neutral divider
                GUI.Label(new Rect(r.center.x - 10, r.y - 3, 20, r.height), "≡", EditorStyles.centeredGreyMiniLabel);
            }
            EditorGUIUtility.AddCursorRect(handle, MouseCursor.ResizeVertical);
            if (GUI.Button(new Rect(r.xMax - 88, r.y, 84, r.height), new GUIContent("▾ Thu gọn", "Thu " + FLGlossary.ViecCanLam.ToLower() + " thành một dòng"), EditorStyles.miniLabel))
            {
                BottomCollapsed = true; Repaint(); return;
            }
            if (e.type == EventType.MouseDown && handle.Contains(e.mousePosition)) { _resizeBottom = true; e.Use(); }
            if (_resizeBottom && e.type == EventType.MouseDrag)
            {
                float h = rest.yMax - e.mousePosition.y;
                BottomFrac = Mathf.Clamp(h / Mathf.Max(1f, rest.height), 0.15f, 0.8f);
                Repaint(); e.Use();
            }
            if (e.rawType == EventType.MouseUp) _resizeBottom = false;
        }

        static GUIStyle _summaryRow;
        static GUIStyle SummaryRowStyle => _summaryRow ??= new GUIStyle(EditorStyles.label) { richText = true, clipping = TextClipping.Clip };

        /// <summary>One summary row: "▸ VIỆC CẦN LÀM — Tầng 2 · ✕ 2 phải sửa · ▲ 1 nên sửa · Giải được 1 cách · cần 3 ống mềm".
        /// Same text as the checklist header (FLChecklist.CurrentSummary: one wording, one solution count). Click = expand.</summary>
        void DrawCollapsedChecklist(Rect row)
        {
            string sum = SessionMatches ? FLChecklist.CurrentSummary(true) : "";
            var box = new Rect(row.x + 4, row.y + 3, row.width - 8, row.height - 4);
            string head = "▸ " + FLGlossary.ViecCanLam.ToUpper() + " — " + FLFriendlyNames.Tang(_segIndex);
            if (GUI.Button(box, GUIContent.none, EditorStyles.helpBox)) { BottomCollapsed = false; Repaint(); }
            var headStyle = EditorStyles.boldLabel;
            float hw = headStyle.CalcSize(new GUIContent(head)).x;
            GUI.Label(new Rect(box.x + 6, box.y, hw + 4, box.height), new GUIContent(head, "Bấm để mở rộng"), headStyle);
            GUI.Label(new Rect(box.x + hw + 16, box.y, box.width - hw - 24, box.height), sum, SummaryRowStyle);
        }

        // ------------------------------------------------------------------ shortcut sheet (FLEditorHooks.ShowShortcuts)

        static readonly string[,] Shortcuts =
        {
            { "Bấm mảnh", "chọn (Shift: thêm · Ctrl: bật/tắt)" },
            { "Kéo chỗ trống", "chọn nhiều mảnh" },
            { "Kéo mảnh", "di chuyển, tự bắt dính" },
            { "Alt (sau khi đã kéo)", "thả không bắt dính" },
            { "R / Shift+R", "xoay ↶ 90° / ↷ 90°" },
            { "Ctrl+D", "nhân bản" },
            { "Del", "xoá mảnh" },
            { "Mũi tên", "dịch mảnh (Shift: ×5)" },
            { "G", "bật / tắt lưới" },
            { "[  ]", "đổi bước lưới 1 / 0.5 / 0.25" },
            { "F", "tới mảnh đang chọn" },
            { "Esc / chuột phải", "thôi đặt mảnh, thôi chọn ống đích" },
            { "Chuột phải vào mảnh", "menu việc làm được" },
            { "Ctrl+Z / Ctrl+Y", "hoàn tác / làm lại" },
            { "Ctrl+S", "lưu" },
            { "Ctrl+P", "thoát Play sau khi chơi thử" },
        };

        void DrawShortcuts(Rect full)
        {
            if (!_showShortcuts) return;
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(full, FLEditorColors.Dim);
            int n = Shortcuts.GetLength(0);
            float w = Mathf.Min(420f, full.width - 20f), h = 30f + n * 18f + 44f;
            var r = new Rect((full.width - w) * 0.5f, Mathf.Max(6f, (full.height - h) * 0.5f), w, Mathf.Min(h, full.height - 12f));
            _shortcutRect = r;
            FLEditorColors.OverlayBox(r, FLEditorColors.Card);
            GUI.Label(new Rect(r.x + 10, r.y + 6, w - 20, 20), "PHÍM TẮT (trong Scene, khi công cụ Level Editor đang bật)", FLEditorColors.Title);
            float kw = Mathf.Min(150f, w * 0.4f);
            for (int i = 0; i < n; i++)
            {
                float y = r.y + 30 + i * 18;
                if (y + 18 > r.yMax - 30) break;
                GUI.Label(new Rect(r.x + 12, y, kw, 18), Shortcuts[i, 0], EditorStyles.boldLabel);
                GUI.Label(new Rect(r.x + 12 + kw, y, w - kw - 24, 18), Shortcuts[i, 1]);
            }
            if (GUI.Button(new Rect(r.xMax - 80, r.yMax - 28, 70, 20), "Đóng")) { _showShortcuts = false; Repaint(); }
        }

        // ------------------------------------------------------------------ toasts (FLLevelEditorUtil.Toast host)

        readonly System.Collections.Generic.List<Rect> _toastRects = new System.Collections.Generic.List<Rect>();

        void DrawToasts(Rect full)
        {
            var toasts = FLLevelEditorUtil.Toasts;
            if (Event.current.type == EventType.Repaint) _toastRects.Clear();
            if (toasts.Count == 0) return;
            float w = Mathf.Min(360f, full.width - 16f);
            float y = full.yMax - 8f;
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                var t = toasts[i];
                bool hasAction = !string.IsNullOrEmpty(t.actionLabel) && t.action != null;
                float textW = w - 30f - (hasAction ? 90f : 0f);
                float h = Mathf.Max(28f, FLEditorColors.Toast.CalcHeight(new GUIContent(t.text), textW));
                var r = new Rect(full.xMax - w - 8f, y - h, w, h);
                y -= h + 4f;
                if (Event.current.type == EventType.Repaint) _toastRects.Add(r);
                FLEditorColors.OverlayBox(r, FLEditorColors.Toast);
                GUI.Label(new Rect(r.x, r.y, textW, h), t.text, FLEditorColors.Toast);
                if (hasAction && GUI.Button(new Rect(r.xMax - 118f, r.y + (h - 20f) * 0.5f, 86f, 20f), t.actionLabel))
                {
                    var a = t.action;
                    FLLevelEditorUtil.DismissToast(t);
                    FLLevelEditorUtil.Defer(a);
                }
                if (GUI.Button(new Rect(r.xMax - 26f, r.y + (h - 20f) * 0.5f, 20f, 20f), new GUIContent(FLEditorColors.GlyphError, "Ẩn"), EditorStyles.miniLabel))
                    FLLevelEditorUtil.DismissToast(t);
                if (y < full.y + 40f) break;
            }
        }

        void Update()
        {
            // keep the top bar / summary live while a debounced validation is pending, and expire toasts
            if (FLLevelEditSession.Interacting) Repaint();
            double now = EditorApplication.timeSinceStartup;
            if (now >= _nextToastRepaint && (FLLevelEditorUtil.Toasts.Count > 0 || (_top != null && _top.Pulsing)))
            {
                _nextToastRepaint = now + (_top != null && _top.Pulsing ? 0.05 : 0.25);
                Repaint();
            }
            FLLevelStateCache.Tick();
        }
    }
}
