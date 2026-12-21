using System;
using UnityEditor;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Level Editor window for game designers: level / segment lists (left), tabs Palette / Segment settings /
    /// Piece properties / Validation (right), toolbar with Save, Validate, Test 3D / 2D and lane 1 tools.
    /// </summary>
    public class FLLevelEditorWindow : EditorWindow
    {
        const string PrefLeftWidth = "FL_LE_LeftWidth", PrefOnlySegment = "FL_LE_TestOnlySegment";
        const string MenuGenerate = "FlowLegend/Level Editor/1. Generate Piece Library";
        const string MenuImport = "FlowLegend/Level Editor/2. Import Original Segments (P_1..P_3)";
        const string MenuVerify = "FlowLegend/Level Editor/3. Verify Original Imports";
        const string MenuBuild3D = "FlowLegend/Level Editor/Build Selected Level Scene 3D";
        const string MenuBuild2D = "FlowLegend/Level Editor/Build Selected Level Scene 2D";
        const string GuidePath = "Docs/LevelEditor_HuongDan.md";

        static readonly string[] TabNames = { "Bảng mảnh", "Thiết lập đoạn", "Thuộc tính mảnh", "Kiểm tra" };
        public const int TabPalette = 0, TabSettings = 1, TabPiece = 2, TabValidation = 3;

        [SerializeField] FLLevelData _level;
        [SerializeField] int _segIndex;
        [SerializeField] int _tab;

        FLLevelListPanel _listPanel;
        FLPalettePanel _palette;
        FLSegmentSettingsPanel _settings;
        FLPieceInspectorPanel _inspector;
        FLValidationPanel _validation;
        bool _resizing;

        public FLLevelData CurrentLevel => _level;
        public int CurrentSegmentIndex => _segIndex;
        public int Tab { get => _tab; set { _tab = value; Repaint(); } }
        float LeftWidth { get => EditorPrefs.GetFloat(PrefLeftWidth, 270f); set => EditorPrefs.SetFloat(PrefLeftWidth, value); }
        public static bool TestOnlySegment { get => EditorPrefs.GetBool(PrefOnlySegment, true); set => EditorPrefs.SetBool(PrefOnlySegment, value); }

        // =================================================================== open

        [MenuItem("FlowLegend/Level Editor/Open Level Editor %&l")]   // Ctrl+Alt+L
        public static FLLevelEditorWindow ShowWindow()
        {
            var w = GetWindow<FLLevelEditorWindow>();
            w.titleContent = new GUIContent("Level Editor", EditorGUIUtility.IconContent("d_Grid.Default").image);
            w.minSize = new Vector2(640, 420);
            w.Show();
            return w;
        }

        /// <summary>Opens the window on a level (and optionally its segment in the edit scene).</summary>
        public static void OpenLevel(FLLevelData level, int segIndex, bool openScene = true)
        {
            var w = ShowWindow();
            w._level = level;
            w._segIndex = level ? Mathf.Clamp(segIndex, 0, Mathf.Max(0, level.segments.Count - 1)) : 0;
            if (openScene && level && level.segments.Count > 0) FLLevelEditSession.Open(level, w._segIndex);
            w.Focus();
            w.Repaint();
        }

        void OnEnable()
        {
            _listPanel = new FLLevelListPanel();
            _palette = new FLPalettePanel();
            _settings = new FLSegmentSettingsPanel();
            _inspector = new FLPieceInspectorPanel();
            _validation = new FLValidationPanel();
            FLLevelEditSession.Changed += Repaint;
            FLLevelEditSession.SelectionChanged += OnSelectionChanged;
            FLLevelEditSession.ReportChanged += Repaint;
            FLLevelEditSession.SessionChanged += OnSessionChanged;
            Undo.undoRedoPerformed += Repaint;
            if (!_level && FLLevelEditSession.Level) { _level = FLLevelEditSession.Level; _segIndex = FLLevelEditSession.SegmentIndex; }
        }

        void OnDisable()
        {
            FLLevelEditSession.Changed -= Repaint;
            FLLevelEditSession.SelectionChanged -= OnSelectionChanged;
            FLLevelEditSession.ReportChanged -= Repaint;
            FLLevelEditSession.SessionChanged -= OnSessionChanged;
            Undo.undoRedoPerformed -= Repaint;
        }

        void OnSelectionChanged()
        {
            if (FLLevelEditSession.Selection.Count > 0 && _tab == TabSettings) _tab = TabPiece;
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

        // =================================================================== selection API (panels)

        public void SelectLevel(FLLevelData level)
        {
            if (_level == level) return;
            _level = level;
            _segIndex = 0;
            // the edit scene follows the window when it is already the active scene
            if (level && level.segments.Count > 0 && FLLevelEditSession.IsEditSceneActive) FLLevelEditSession.Open(level, 0);
            Repaint();
        }

        public void SelectSegment(int index, bool openInScene)
        {
            if (!_level) return;
            _segIndex = Mathf.Clamp(index, 0, Mathf.Max(0, _level.segments.Count - 1));
            if (openInScene && _level.segments.Count > 0) FLLevelEditSession.Open(_level, _segIndex);
            Repaint();
        }

        /// <summary>True when the open edit session shows this window's level + segment.</summary>
        public bool SessionMatches =>
            FLLevelEditSession.IsOpen && FLLevelEditSession.Level == _level && FLLevelEditSession.SegmentIndex == _segIndex;

        // =================================================================== GUI

        void OnGUI()
        {
            if (_level && _level.segments.Count > 0 && _segIndex >= _level.segments.Count) _segIndex = _level.segments.Count - 1;
            DrawToolbar();

            float top = EditorStyles.toolbar.fixedHeight + 2;
            float lw = Mathf.Clamp(LeftWidth, 200f, position.width - 320f);
            var left = new Rect(0, top, lw, position.height - top);
            var split = new Rect(lw, top, 5, position.height - top);
            var right = new Rect(lw + 5, top, position.width - lw - 5, position.height - top);

            GUILayout.BeginArea(left);
            _listPanel.OnGUI(this);
            GUILayout.EndArea();

            DrawSplitter(split);

            GUILayout.BeginArea(right);
            DrawTabs(right.width);
            GUILayout.EndArea();
        }

        void DrawSplitter(Rect r)
        {
            EditorGUI.DrawRect(new Rect(r.x + 2, r.y, 1, r.height), new Color(0, 0, 0, 0.35f));
            EditorGUIUtility.AddCursorRect(r, MouseCursor.ResizeHorizontal);
            var e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { _resizing = true; e.Use(); }
            if (_resizing && e.type == EventType.MouseDrag) { LeftWidth = Mathf.Clamp(e.mousePosition.x, 200f, position.width - 320f); Repaint(); e.Use(); }
            if (e.rawType == EventType.MouseUp) _resizing = false;
        }

        void DrawToolbar()
        {
            using (new GUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(!_level))
                {
                    if (GUILayout.Button(new GUIContent("Lưu", "Lưu level (asset)"), EditorStyles.toolbarButton, GUILayout.Width(40)))
                    {
                        AssetDatabase.SaveAssetIfDirty(_level);
                        var list = FLLevelEditorUtil.LoadList(false);
                        if (list) AssetDatabase.SaveAssetIfDirty(list);
                        ShowNotification(new GUIContent("Đã lưu"), 1.0);
                    }
                    using (new EditorGUI.DisabledScope(!SessionMatches))
                        if (GUILayout.Button(new GUIContent("Kiểm tra", "Kiểm tra đoạn đang mở (lỗi, tầm ống mềm, lời giải)"), EditorStyles.toolbarButton, GUILayout.Width(64)))
                        {
                            FLLevelEditSession.RunValidation();
                            _tab = TabValidation;
                        }
                }
                DrawStatusChip();
                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(!_level || _level.segments.Count == 0))
                {
                    TestOnlySegment = GUILayout.Toggle(TestOnlySegment, new GUIContent("Chỉ đoạn này", "Bật: chỉ test đoạn đang chọn. Tắt: test cả level."), EditorStyles.toolbarButton, GUILayout.Width(84));
                    if (GUILayout.Button(new GUIContent("Test 3D", "Dựng level vào scene test 3D rồi Play (nhanh)"), EditorStyles.toolbarButton, GUILayout.Width(58)))
                        FLLevelEditorUtil.Defer(() => FLLevelTestRunner.StartTest(_level, _segIndex, FLRenderMode.Mode3D, TestOnlySegment));
                    if (GUILayout.Button(new GUIContent("Test 2D", "Dựng level vào scene test 2D (bake sprite, chậm hơn) rồi Play"), EditorStyles.toolbarButton, GUILayout.Width(58)))
                        FLLevelEditorUtil.Defer(() => FLLevelTestRunner.StartTest(_level, _segIndex, FLRenderMode.Mode2D, TestOnlySegment));
                    if (GUILayout.Button(new GUIContent("Mở scene chỉnh sửa", "Mở LevelEditor.unity với đoạn đang chọn"), EditorStyles.toolbarButton, GUILayout.Width(120)))
                        FLLevelEditSession.Open(_level, _segIndex);
                }
                if (GUILayout.Button(new GUIContent("Công cụ", "Thư viện mảnh, import bản gốc, kiểm tra import, dựng scene"), EditorStyles.toolbarDropDown, GUILayout.Width(70)))
                    ToolsMenu().ShowAsContext();
            }
        }

        void DrawStatusChip()
        {
            string text; Color c;
            var r = FLLevelEditSession.LastReport;
            if (!SessionMatches) { text = "Chưa mở đoạn"; c = Color.gray; }
            else if (r == null) { text = FLLevelEditSession.ValidationStatus ?? "Chưa kiểm tra"; c = Color.gray; }
            else
            {
                int e = r.Count(FLSeverity.Error), w = r.Count(FLSeverity.Warning);
                if (e == 0 && w == 0 && r.solve != null && r.solve.solvable) { text = $"OK, giải được {r.solve.solutionCount} cách"; c = new Color(0.3f, 0.85f, 0.35f); }
                else if (e == 0 && w == 0) { text = "OK"; c = new Color(0.3f, 0.85f, 0.35f); }
                else { text = $"{e} lỗi, {w} cảnh báo"; c = e > 0 ? new Color(1f, 0.35f, 0.3f) : new Color(1f, 0.8f, 0.2f); }
                if (!FLLevelEditSession.ReportFresh) text += " (cũ)";
            }
            var style = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = c }, alignment = TextAnchor.MiddleLeft };
            if (GUILayout.Button(new GUIContent("● " + text, "Bấm để xem tab Kiểm tra"), style, GUILayout.MinWidth(120))) _tab = TabValidation;
        }

        GenericMenu ToolsMenu()
        {
            var m = new GenericMenu();
            m.AddItem(new GUIContent("1. Tạo / cập nhật thư viện mảnh"), false, () => RunMenu(MenuGenerate, true));
            m.AddItem(new GUIContent("2. Import 3 đoạn gốc (P_1..P_3)"), false, () => RunMenu(MenuImport, false));
            m.AddItem(new GUIContent("3. Kiểm tra import giống bản gốc"), false, () => RunMenu(MenuVerify, false));
            m.AddSeparator("");
            m.AddItem(new GUIContent("Kiểm tra cả level"), false, () => { _validation.ValidateWholeLevel(_level); _tab = TabValidation; });
            m.AddItem(new GUIContent("Dựng scene level (3D)"), false, () => { Selection.activeObject = _level; RunMenu(MenuBuild3D, false); });
            m.AddItem(new GUIContent("Dựng scene level (2D)"), false, () => { Selection.activeObject = _level; RunMenu(MenuBuild2D, false); });
            m.AddSeparator("");
            m.AddItem(new GUIContent("Chọn asset level trong Project"), false, () => { if (_level) { Selection.activeObject = _level; EditorGUIUtility.PingObject(_level); } });
            m.AddItem(new GUIContent("Hướng dẫn cho GD"), false, () =>
            {
                string full = System.IO.Path.GetFullPath(GuidePath);
                if (System.IO.File.Exists(full)) EditorUtility.OpenWithDefaultApp(full);
                else ShowNotification(new GUIContent("Chưa có " + GuidePath));
            });
            return m;
        }

        void RunMenu(string path, bool reloadLibrary)
        {
            FLLevelEditorUtil.Defer(() =>
            {
                if (!EditorApplication.ExecuteMenuItem(path)) ShowNotification(new GUIContent("Menu " + FLLevelEditorUtil.NotReady + ": " + path));
                if (reloadLibrary) { FLLevelEditSession.ReloadLibrary(); if (FLLevelEditSession.IsOpen) FLLevelEditSession.Resync(); }
                Repaint();
            });
        }

        void DrawTabs(float width)
        {
            var names = (string[])TabNames.Clone();
            int n = FLLevelEditSession.Selection.Count;
            if (n > 0) names[TabPiece] += $" ({n})";
            var r = FLLevelEditSession.LastReport;
            if (r != null && r.HasErrors) names[TabValidation] += $" ({r.Count(FLSeverity.Error)})";
            _tab = GUILayout.Toolbar(_tab, names, GUILayout.Height(24));
            GUILayout.Space(2);
            if (!_level)
            {
                EditorGUILayout.HelpBox("Chọn hoặc tạo một level ở cột trái.", MessageType.Info);
                return;
            }
            if (_tab != TabPalette && !SessionMatches)
            {
                EditorGUILayout.HelpBox("Đoạn đang chọn chưa mở trong scene chỉnh sửa.", MessageType.Info);
                if (_level.segments.Count > 0 && GUILayout.Button("Mở scene chỉnh sửa", GUILayout.Height(26))) FLLevelEditSession.Open(_level, _segIndex);
                if (_tab != TabValidation) return;
            }
            switch (_tab)
            {
                case TabPalette: _palette.OnGUI(this, width); break;
                case TabSettings: _settings.OnGUI(this); break;
                case TabPiece: _inspector.OnGUI(this); break;
                case TabValidation: _validation.OnGUI(this); break;
            }
        }

        void Update()
        {
            // keep the toolbar chip live while a debounced validation is pending
            if (FLLevelEditSession.Interacting) Repaint();
        }
    }
}
