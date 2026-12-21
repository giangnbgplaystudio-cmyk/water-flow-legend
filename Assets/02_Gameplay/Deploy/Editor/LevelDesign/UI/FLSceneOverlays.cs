using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace FlowLegend.LevelDesign.EditorTools
{
    // =====================================================================================================================
    // Scene view overlays of the Level Editor (UX spec §4.12), owner S5a:
    //   (a) FLStatusBarOverlay   bottom toolbar: "Level 3 · Tầng 2/3 │ CHỌN & KÉO │ <what a click does> │ Lưới [G] │ Nền [mở] │ ?"
    //   (b) FLModeToolbarOverlay top-left: [↖ Chọn & kéo] [＋ Đặt mảnh ▾] [🎯 Chọn ống đích] [⧉ Chú thích]  ▶ Chơi thử
    //   (c) FLLegendOverlay      floating "CHÚ THÍCH", collapsed by default, lists only what is drawn
    //                            (FLLevelGizmos.VisibleLegendRows / DrawnChanged: the gizmo pass reports what it drew)
    // 2026-12-21: the [Overlay] attributes were removed at the user's request, so none of these is shown in the Scene view
    // any more (the classes stay because other code reads FLStatusBarOverlay.ModeLabel / FLLegendOverlay.AnyOpen).
    // Their functions live in the Level Editor window (top bar: Chơi thử, lưới, công cụ; "? > Chú thích màu" -> FLLegendWindow).
    // Hover outline + name tag and the error pins are drawn by FLLevelGizmos (S5b) only (integration: one implementation).
    // All overlays are shown only while a tầng is open. Colours only from FLEditorColors.
    // =====================================================================================================================

    // =====================================================================================================================
    // shared base: IMGUI content that works docked in a toolbar (horizontal) and as a panel (floating / column)
    // =====================================================================================================================

    public abstract class FLImguiBarOverlay : Overlay, ICreateHorizontalToolbar
    {
        IMGUIContainer _panel, _bar;
        bool? _lastOpen;

        protected abstract void DrawContent();
        /// <summary>Preferred width in pixels (the container is resized to it; capped to the Scene view).</summary>
        protected abstract float PreferredWidth();
        protected virtual float BarHeight => 22f;

        public override VisualElement CreatePanelContent() => _panel = MakeContainer();

        public OverlayToolbar CreateHorizontalToolbarContent()
        {
            var t = new OverlayToolbar();
            _bar = MakeContainer();
            t.Add(_bar);
            return t;
        }

        IMGUIContainer MakeContainer()
        {
            var c = new IMGUIContainer(OnContainerGUI);
            c.style.height = BarHeight;
            c.style.minWidth = 120;
            return c;
        }

        void OnContainerGUI()
        {
            float max = containerWindow ? containerWindow.position.width - 40f : 1600f;
            float w = Mathf.Clamp(PreferredWidth(), 120f, Mathf.Max(120f, max));
            foreach (var c in new[] { _panel, _bar })
                if (c != null && Mathf.Abs(c.resolvedStyle.width - w) > 1f) c.style.width = w;
            try
            {
                GUILayout.BeginHorizontal(GUILayout.Height(BarHeight - 2f));
                DrawContent();
                GUILayout.EndHorizontal();
            }
            catch (ExitGUIException) { throw; }
            catch (Exception e) { FLLevelEditorUtil.LogOnce(e); }
        }

        public override void OnCreated()
        {
            FLLevelEditTool.HintChanged += Repaint;
            FLLevelEditSession.ReportChanged += Repaint;
            FLLevelEditSession.SessionChanged += Repaint;
            FLLevelEditSession.SelectionChanged += Repaint;
            EditorApplication.update += Tick;
        }

        public override void OnWillBeDestroyed()
        {
            FLLevelEditTool.HintChanged -= Repaint;
            FLLevelEditSession.ReportChanged -= Repaint;
            FLLevelEditSession.SessionChanged -= Repaint;
            FLLevelEditSession.SelectionChanged -= Repaint;
            EditorApplication.update -= Tick;
        }

        /// <summary>Shown only while a tầng is open (changes "displayed" only on open / close, so a GD can still hide it).</summary>
        void Tick()
        {
            bool open = FLLevelEditSession.IsOpen;
            if (_lastOpen == open) return;
            _lastOpen = open;
            displayed = open && ShowWhenOpen();
            Repaint();
        }

        protected virtual bool ShowWhenOpen() => true;

        protected void Repaint()
        {
            _panel?.MarkDirtyRepaint();
            _bar?.MarkDirtyRepaint();
        }

        protected static float Width(string text, GUIStyle style) => style.CalcSize(new GUIContent(text)).x;

        protected static void Separator()
        {
            GUILayout.Label("│", EditorStyles.miniLabel, GUILayout.Width(8));
        }
    }

    // =====================================================================================================================
    // (a) status bar
    // =====================================================================================================================

    public sealed class FLStatusBarOverlay : FLImguiBarOverlay
    {
        public const string Id = "flowlegend-le-status";

        const string KeysTip = "Phím tắt (khi công cụ Level Editor đang bật): R / Shift+R xoay · G lưới · [ ] đổi bước lưới · " +
                               "mũi tên dịch (Shift ×5) · Ctrl+D nhân bản · Del xoá · F hoặc bấm đúp: tới mảnh · giữ Alt khi kéo: không bắt dính · " +
                               "Esc: thôi · chuột phải: menu";

        static GUIStyle _hint, _mode, _right;
        static GUIStyle HintStyle => _hint ??= new GUIStyle(EditorStyles.label) { fontSize = 11, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
        static GUIStyle ModeStyle => _mode ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 11, alignment = TextAnchor.MiddleLeft };
        static GUIStyle RightStyle => _right ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };

        static string Place()
        {
            var l = FLLevelEditSession.Level;
            if (!l) return "";
            return FLGlossary.Level + " " + l.levelNumber + " · " + FLFriendlyNames.Tang(FLLevelEditSession.SegmentIndex, l.segments.Count);
        }

        public static string ModeLabel()
        {
            if (FLLevelEditSession.IsLocked) return FLEditorColors.GlyphLock + " " + FLGlossary.LockedShort.ToUpperInvariant();
            switch (FLLevelEditTool.Mode)
            {
                case FLEditMode.Place: return "ĐẶT MẢNH";
                case FLEditMode.PickFinal: return "CHỌN ỐNG ĐÍCH";
                default: return FLLevelEditTool.IsActiveTool ? "CHỌN & KÉO" : "CÔNG CỤ ĐANG TẮT";
            }
        }

        static string GridLabel() => FLLevelEditTool.GridOn ? $"Lưới {FLLevelEditTool.GridStepValue:0.##} [G]" : "Lưới tắt [G]";
        static string BackdropLabel() => FLLevelEditTool.PickBackdrop ? "Nền: mở [khoá]" : "Nền: khoá [mở]";
        static bool Checking => FLLevelEditSession.IsOpen && !FLLevelEditSession.ReportFresh && FLLevelEditSession.AutoValidate;

        protected override float PreferredWidth()
        {
            float w = 40f;
            w += Width(Place(), EditorStyles.label) + Width(ModeLabel(), ModeStyle) + Width(FLLevelEditTool.CurrentHint, HintStyle);
            w += Width(GridLabel(), FLEditorColors.Chip) + Width(BackdropLabel(), FLEditorColors.Chip) + 28f + 5 * 10f;
            if (!FLLevelEditTool.IsActiveTool) w += 50f;
            if (Checking) w += Width(FLGlossary.Checking, RightStyle) + 8f;
            return w;
        }

        protected override void DrawContent()
        {
            if (!FLLevelEditSession.IsOpen)
            {
                GUILayout.Label(FLLevelEditTool.CurrentHint, HintStyle);
                return;
            }
            GUILayout.Label(new GUIContent(Place(), FLGlossary.EditingLine(FLLevelEditSession.Level, FLLevelEditSession.SegmentIndex)),
                            EditorStyles.label, GUILayout.ExpandWidth(false));
            Separator();
            GUILayout.Label(ModeLabel(), ModeStyle, GUILayout.ExpandWidth(false));
            Separator();
            GUILayout.Label(new GUIContent(FLLevelEditTool.CurrentHint, KeysTip), HintStyle, GUILayout.ExpandWidth(true), GUILayout.MinWidth(60));
            if (!FLLevelEditTool.IsActiveTool && !FLLevelEditSession.IsLocked)
                if (GUILayout.Button(new GUIContent("Bật", "Bật lại công cụ Level Editor (chọn & kéo, R, G, mũi tên)"), FLEditorColors.Chip, GUILayout.ExpandWidth(false)))
                    FLLevelEditTool.SetSelectMode();
            if (Checking) GUILayout.Label(FLGlossary.Checking, RightStyle, GUILayout.ExpandWidth(false));
            Separator();
            if (GUILayout.Button(new GUIContent(GridLabel(), "Bấm hoặc phím G: bật/tắt lưới · phím [ ]: đổi bước lưới (1 / 0.5 / 0.25)"),
                                 FLEditorColors.Chip, GUILayout.ExpandWidth(false)))
                FLLevelEditTool.ToggleGrid();
            Separator();
            if (GUILayout.Button(new GUIContent(BackdropLabel(), "Tường nền, sàn, phòng tắm: bấm chọn / kéo được hay không"),
                                 FLEditorColors.Chip, GUILayout.ExpandWidth(false)))
                FLLevelEditTool.TogglePickBackdrop();
            Separator();
            if (GUILayout.Button(new GUIContent("?", KeysTip), FLEditorColors.Chip, GUILayout.Width(24)))
                FLEditorHooks.ShowShortcuts();
        }
    }

    // =====================================================================================================================
    // (b) mode toolbar
    // =====================================================================================================================

    public sealed class FLModeToolbarOverlay : FLImguiBarOverlay
    {
        public const string Id = "flowlegend-le-modes";

        const string LSelect = "↖ Chọn & kéo", LPlace = "＋ Đặt mảnh ▾", LFinal = FLEditorColors.GlyphTarget + " Chọn ống đích",
                     LLegend = "⧉ Chú thích", LPlay = "▶ Chơi thử";

        static GUIStyle _btn;
        static GUIStyle Btn => _btn ??= new GUIStyle(EditorStyles.miniButton) { fontSize = 11, fixedHeight = 20, padding = new RectOffset(8, 8, 2, 2) };

        protected override float PreferredWidth() =>
            Width(LSelect, Btn) + Width(LPlace, Btn) + Width(LFinal, Btn) + Width(LLegend, Btn) + Width(LPlay, Btn) + 40f;

        protected override void DrawContent()
        {
            bool open = FLLevelEditSession.IsOpen;
            bool locked = FLLevelEditSession.IsLocked;
            var mode = FLLevelEditTool.Mode;
            bool active = FLLevelEditTool.IsActiveTool;
            using (new EditorGUI.DisabledScope(!open))
            {
                if (GUILayout.Toggle(active && mode == FLEditMode.Select, new GUIContent(LSelect, "Bấm chọn mảnh, kéo để di chuyển (Esc)"), Btn)
                    && !(active && mode == FLEditMode.Select))
                    FLLevelEditTool.SetSelectMode();

                using (new EditorGUI.DisabledScope(locked))
                {
                    var r = GUILayoutUtility.GetRect(new GUIContent(LPlace), Btn);
                    bool on = mode == FLEditMode.Place;
                    string tip = FLLevelEditTool.Placing ? "Đang đặt: " + FLGlossary.PieceName(FLLevelEditTool.Placing) : "Mảnh đặt gần đây, hoặc mở Bảng mảnh";
                    if (GUI.Toggle(r, on, new GUIContent(LPlace, tip), Btn) != on) ShowPlaceMenu(r);

                    if (GUILayout.Toggle(mode == FLEditMode.PickFinal, new GUIContent(LFinal, "Bấm nút rồi bấm vào ống cứng ở cuối đường nước"), Btn)
                        != (mode == FLEditMode.PickFinal))
                    {
                        if (mode == FLEditMode.PickFinal) FLLevelEditTool.SetSelectMode();
                        else FLLevelEditTool.BeginPickFinal();
                    }
                }

                bool legend = FLLegendOverlay.AnyOpen;
                if (GUILayout.Toggle(legend, new GUIContent(LLegend, "Chú thích màu trong Scene"), Btn) != legend)
                    FLLegendOverlay.Toggle();

                GUILayout.Space(8);
                using (new EditorGUI.DisabledScope(FLLevelTestRunner.IsTesting || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    bool only = FLLevelEditorWindow.TestOnlySegment;
                    if (GUILayout.Button(new GUIContent(LPlay, only ? "Chơi thử tầng này" : "Chơi thử cả level"), Btn))
                        StartTest(only);
                }
            }
        }

        static void ShowPlaceMenu(Rect r)
        {
            var menu = new GenericMenu();
            var recent = FLLevelEditTool.RecentPieces;
            if (recent.Count == 0) menu.AddDisabledItem(new GUIContent("Chưa đặt mảnh nào gần đây"));
            foreach (var d in recent)
            {
                var dd = d;
                menu.AddItem(new GUIContent(FLGlossary.PieceName(dd)), FLLevelEditTool.Placing == dd, () => FLLevelEditTool.BeginPlacing(dd));
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Mở " + FLGlossary.BangManh + "..."), false, () => FLLevelEditorWindow.ShowWindow());
            menu.DropDown(r);
        }

        static void StartTest(bool onlyThisTang)
        {
            var level = FLLevelEditSession.Level;
            int seg = FLLevelEditSession.SegmentIndex;
            if (!level) return;
            FLLevelEditorUtil.Defer(() => FLLevelTestRunner.StartTest(level, seg, onlyThisTang,
                m => FLMessageCatalog.Title(m != null && m.segmentIndex >= 0 && m.segmentIndex < level.segments.Count
                                                ? level.segments[m.segmentIndex] : FLLevelEditSession.Segment, m)));
        }
    }

    // =====================================================================================================================
    // (c) legend
    // =====================================================================================================================

    public sealed class FLLegendOverlay : IMGUIOverlay
    {
        public const string Id = "flowlegend-le-legend";
        const string PrefOpen = "FL_LE_LegendOpen";

        static readonly List<FLLegendOverlay> _all = new List<FLLegendOverlay>();
        bool? _lastOpen;

        /// <summary>Folded by default ("collapsed by default", §4.12 c); remembered.</summary>
        static bool Unfolded { get => EditorPrefs.GetBool(PrefOpen, false); set => EditorPrefs.SetBool(PrefOpen, value); }

        /// <summary>The Scene overlays are no longer registered (user request 2026-12-21): never open.
        /// The legend is shown by <see cref="FLLegendWindow"/> (window "? > Chú thích màu").</summary>
        public static bool AnyOpen => false;

        /// <summary>FLEditorHooks.ShowLegend (window "? > Chú thích màu", empty-space menu): show + unfold.</summary>
        static void Show()
        {
            Unfolded = true;
            foreach (var o in _all) { o.displayed = true; o.collapsed = false; }
            SceneView.RepaintAll();
        }

        /// <summary>No-op: the overlay is not registered any more (see <see cref="FLLegendWindow"/>).</summary>
        public static void Toggle() { }

        // Rows and visibility come from the gizmo pass (FLLevelGizmos.LegendRows / VisibleLegendRows: the encodings drawn in
        // the last Scene repaint, A11), so the legend never lists something that is not on screen and never misses one.

        static GUIStyle _word, _meaning, _title;
        static GUIStyle WordStyle => _word ??= new GUIStyle(EditorStyles.miniLabel) { fontStyle = FontStyle.Bold };
        static GUIStyle MeaningStyle => _meaning ??= new GUIStyle(EditorStyles.miniLabel);
        static GUIStyle TitleStyle => _title ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 11 };

        public override void OnCreated()
        {
            _all.Add(this);
            FLEditorHooks.LegendRequested += Show;
            FLLevelGizmos.DrawnChanged += OnDrawnChanged;
            EditorApplication.update += Tick;
        }

        public override void OnWillBeDestroyed()
        {
            _all.Remove(this);
            FLEditorHooks.LegendRequested -= Show;
            FLLevelGizmos.DrawnChanged -= OnDrawnChanged;
            EditorApplication.update -= Tick;
        }

        /// <summary>Raised during a Scene repaint: only queue a repaint of the overlay (never draw from here).</summary>
        void OnDrawnChanged() => _dirty = true;
        bool _dirty;

        void Tick()
        {
            if (_dirty) { _dirty = false; if (containerWindow) containerWindow.Repaint(); }
            bool open = FLLevelEditSession.IsOpen;
            if (_lastOpen == open) return;
            _lastOpen = open;
            displayed = open;
        }

        public override void OnGUI()
        {
            if (!FLLevelEditSession.IsOpen) { GUILayout.Label("Chưa mở tầng nào.", MeaningStyle); return; }
            using (new GUILayout.HorizontalScope(GUILayout.MinWidth(230)))
            {
                GUILayout.Label("CHÚ THÍCH", TitleStyle);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Unfolded ? "▾" : "▸", EditorStyles.miniButton, GUILayout.Width(22))) Unfolded = !Unfolded;
            }
            if (!Unfolded) return;
            int shown = 0;
            foreach (var row in FLLevelGizmos.VisibleLegendRows())
            {
                shown++;
                using (new GUILayout.HorizontalScope())
                {
                    var r1 = GUILayoutUtility.GetRect(18, 14, GUILayout.Width(18), GUILayout.Height(14));
                    FLEditorColors.DrawSwatch(r1, row.shape, row.color);
                    var old = GUI.contentColor;
                    GUI.contentColor = row.color;
                    GUILayout.Label(row.swatch ?? "", WordStyle, GUILayout.Width(62));
                    GUI.contentColor = old;
                    GUILayout.Label(row.meaning, MeaningStyle);
                }
            }
            if (shown == 0) GUILayout.Label("Chưa có gì để chú thích.", MeaningStyle);
        }
    }

    // =====================================================================================================================
    // legend as a small utility window (replaces the floating Scene overlay)
    // =====================================================================================================================

    public sealed class FLLegendWindow : EditorWindow
    {
        public static void Open()
        {
            var w = GetWindow<FLLegendWindow>(true, "Chú thích màu", true);
            w.minSize = new Vector2(260, 120);
            w.Show();
        }

        void OnEnable() => FLLevelGizmos.DrawnChanged += Repaint;
        void OnDisable() => FLLevelGizmos.DrawnChanged -= Repaint;

        void OnGUI()
        {
            if (!FLLevelEditSession.IsOpen) { GUILayout.Label("Chưa mở tầng nào.", EditorStyles.miniLabel); return; }
            int shown = 0;
            foreach (var row in FLLevelGizmos.VisibleLegendRows())
            {
                shown++;
                using (new GUILayout.HorizontalScope())
                {
                    var r1 = GUILayoutUtility.GetRect(18, 14, GUILayout.Width(18), GUILayout.Height(14));
                    FLEditorColors.DrawSwatch(r1, row.shape, row.color);
                    var old = GUI.contentColor;
                    GUI.contentColor = row.color;
                    GUILayout.Label(row.swatch ?? "", EditorStyles.miniBoldLabel, GUILayout.Width(62));
                    GUI.contentColor = old;
                    GUILayout.Label(row.meaning, EditorStyles.miniLabel);
                }
            }
            if (shown == 0) GUILayout.Label("Chưa có gì để chú thích (Scene chưa vẽ mảnh nào).", EditorStyles.miniLabel);
        }
    }
}
