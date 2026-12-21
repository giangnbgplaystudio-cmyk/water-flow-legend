using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>B13: the 3 modes of the Scene tool (mode toolbar overlay).</summary>
    public enum FLEditMode { Select, Place, PickFinal }

    /// <summary>
    /// Scene view tool of the Level Editor: pick / multi-select / move (end-to-end snap, then grid), rotate 90,
    /// delete, duplicate, nudge, placing from the palette (ghost + click or drag &amp; drop), hose handles and final pick.
    /// All edits are data ops on the FLLevelData asset (FLLevelEdit / FLLevelGeometry from lane 1) through the session.
    /// UX (S5a): hover (MouseMove, 30 Hz), right-click menu (ContextClick), double-click = frame, Alt = no snap (also when
    /// held at mouse-down), R / G / [ ] / arrows / F only while this tool is active. The help text lives in the Scene
    /// overlays (FLSceneOverlays: status bar, mode toolbar, legend), fed by <see cref="CurrentHint"/> / <see cref="HintChanged"/>.
    /// </summary>
    [EditorTool("FlowLegend Level Edit")]
    public class FLLevelEditTool : EditorTool
    {
        const string PrefGrid = "FL_LE_GridStep", PrefGridOn = "FL_LE_GridOn", PrefPickBackdrop = "FL_LE_PickBackdrop";
        static readonly float[] GridSteps = { 1f, 0.5f, 0.25f };
        static readonly int ToolHash = "FLLevelEditTool".GetHashCode();
        const string GhostUid = "__ghost__";
        const double HoverInterval = 1.0 / 30.0;

        // white "chấm trắng" handle of the hose rest length (spec §4.8 / §4.12)
        static Color HoseRestHandle => FLEditorColors.HoseHandle;

        GUIContent _icon;
        public override GUIContent toolbarIcon =>
            _icon ??= new GUIContent("LE", "Level Editor: xếp mảnh (bấm chọn, kéo di chuyển, R xoay, G lưới, giữ Alt: không bắt dính, chuột phải: menu)");

        // ---------------- settings
        public static bool GridOn { get => EditorPrefs.GetBool(PrefGridOn, true); set => EditorPrefs.SetBool(PrefGridOn, value); }
        public static float GridStepValue { get => EditorPrefs.GetFloat(PrefGrid, 0.5f); set => EditorPrefs.SetFloat(PrefGrid, value); }
        public static float Grid => GridOn ? GridStepValue : 0f;
        /// <summary>Background, floors and rooms are not picked by clicks unless this is on (they cover everything).</summary>
        public static bool PickBackdrop { get => EditorPrefs.GetBool(PrefPickBackdrop, false); set => EditorPrefs.SetBool(PrefPickBackdrop, value); }

        public static bool IsActiveTool => ToolManager.activeToolType == typeof(FLLevelEditTool);

        // ---------------- placing
        public static FLPieceDefinition Placing { get; private set; }
        static int _placingSteps;
        static FLPlacedPiece _ghostPiece;
        static GameObject _ghostView;
        static bool _ghostVisible;

        // ---------------- pick final
        public static bool PickingFinal { get; private set; }

        // ---------------- drag
        enum DragKind { None, Pending, Move, Rect }
        static DragKind _drag;
        static Vector2 _downGui, _rectNow, _lastMouse;
        static Vector3 _downWorld;
        static string _primary;
        static bool _noSnap;
        static readonly Dictionary<string, Vector3> _starts = new Dictionary<string, Vector3>();
        static Quaternion _primaryStartRot;
        /// <summary>Snap of the current drag / ghost (gizmos draw the candidate line + gap).</summary>
        public static FLSnapInfo LastSnap;
        public static string LastSnapMovingUid;
        public static bool IsDragging => _drag == DragKind.Move;

        // ---------------- hover
        static double _lastHoverTime;

        // =================================================================== activation

        [InitializeOnLoadMethod]
        static void InitHooks()
        {
            FLLevelEditSession.SelectionChanged += RaiseHintChanged;
            FLLevelEditSession.ReportChanged += RaiseHintChanged;
            FLLevelEditSession.SessionChanged += OnSessionChanged;
            ToolManager.activeToolChanged += RaiseHintChanged;
        }

        static void OnSessionChanged()
        {
            if (HoverUid != null && FLLevelEditSession.PieceOf(HoverUid) == null) HoverUid = null;
            RaiseHintChanged();
        }

        public static void Activate()
        {
            if (!IsActiveTool) ToolManager.SetActiveTool<FLLevelEditTool>();
        }

        public override void OnWillBeDeactivated()
        {
            CancelPlacing();
            PickingFinal = false;
            _drag = DragKind.None;
            FLLevelEditSession.Interacting = false;
            SetHover(null);
        }

        public static void BeginPlacing(FLPieceDefinition def)
        {
            if (!FLLevelEditSession.IsOpen) { FLLevelEditorUtil.Notify("Mở một tầng trong cửa sổ Level Editor trước."); return; }
            if (FLLevelEditSession.GuardLocked()) return;
            CancelPlacing();
            PickingFinal = false;
            Placing = def;
            _placingSteps = 0;
            RememberRecent(def);
            Activate();
            var sv = SceneView.lastActiveSceneView;
            if (sv) sv.Focus();
            SceneView.RepaintAll();
            RaiseHintChanged();
        }

        public static void CancelPlacing()
        {
            bool was = Placing;
            Placing = null;
            _ghostPiece = null;
            if (_ghostView) Object.DestroyImmediate(_ghostView);
            _ghostView = null;
            _ghostVisible = false;
            LastSnapMovingUid = null;
            SceneView.RepaintAll();
            if (was) RaiseHintChanged();
        }

        public static void BeginPickFinal()
        {
            if (!FLLevelEditSession.IsOpen) return;
            if (FLLevelEditSession.GuardLocked()) return;
            CancelPlacing();
            PickingFinal = true;
            Activate();
            FLLevelEditorUtil.Notify("Bấm vào một ống cứng: ống đó sẽ là ống đích (Esc: thôi).");
            RaiseHintChanged();
        }

        /// <summary>Mode "Chọn &amp; kéo" (mode toolbar, S5a addition): stops placing / picking and activates the tool.</summary>
        public static void SetSelectMode()
        {
            bool changed = Placing || PickingFinal;
            CancelPlacing();
            PickingFinal = false;
            Activate();
            if (changed) RaiseHintChanged();
            SceneView.RepaintAll();
        }

        // =================================================================== B13 (frozen in S0, owner S5a): API for the overlays

        /// <summary>Exactly 3 modes (mode toolbar overlay): Chọn & kéo, Đặt mảnh, Chọn ống đích.</summary>
        public static FLEditMode Mode => Placing ? FLEditMode.Place : PickingFinal ? FLEditMode.PickFinal : FLEditMode.Select;

        /// <summary>Uid of the piece under the mouse (null = none). Set from MouseMove (throttled 30 Hz) via SetHover.</summary>
        public static string HoverUid { get; private set; }

        /// <summary>Raised when Mode, hover, selection-dependent hint or drag snap changes (status bar overlay repaints).</summary>
        public static event Action HintChanged;

        static void RaiseHintChanged()
        {
            try { HintChanged?.Invoke(); }
            catch (Exception e) { FLLevelEditorUtil.LogOnce(e); }
        }

        /// <summary>Called from MouseMove with PickUid(mouse, true) (backdrops included so the lock hint can show).</summary>
        public static void SetHover(string uid)
        {
            if (HoverUid == uid) return;
            HoverUid = uid;
            RaiseHintChanged();
            SceneView.RepaintAll();
        }

        static readonly List<FLPieceDefinition> _recent = new List<FLPieceDefinition>();
        /// <summary>Last 5 placed definitions, newest first ("Đặt mảnh ▾" in the mode toolbar).</summary>
        public static IReadOnlyList<FLPieceDefinition> RecentPieces { get { _recent.RemoveAll(d => !d); return _recent; } }

        static void RememberRecent(FLPieceDefinition def)
        {
            if (!def) return;
            _recent.Remove(def);
            _recent.Insert(0, def);
            while (_recent.Count > 5) _recent.RemoveAt(_recent.Count - 1);
        }

        /// <summary>True while a drag holds Alt (no snap): the status bar says so.</summary>
        public static bool NoSnapHeld => _drag == DragKind.Move && _noSnap;

        /// <summary>Status bar text for the current state (UX spec §4.12 table). Computed on read.</summary>
        public static string CurrentHint
        {
            get
            {
                if (!FLLevelEditSession.IsOpen) return "Chưa mở tầng nào. Mở cửa sổ Level Editor (Ctrl+Alt+L).";
                var seg = FLLevelEditSession.Segment;
                if (FLLevelEditSession.IsLocked) return FLGlossary.LockedHint;
                if (!IsActiveTool)
                    return "Công cụ Level Editor đang tắt: bấm chuột, R, G, mũi tên đang là của Unity. Bấm [Bật] hoặc \"Chọn & kéo\" để dùng lại.";
                if (Placing)
                    return $"ĐANG ĐẶT {FLGlossary.PieceName(Placing)} · bấm: đặt · R: xoay · giữ Shift: đặt nhiều · Esc / chuột phải: thôi";
                if (PickingFinal) return "CHỌN ỐNG ĐÍCH · bấm vào một ống cứng · Esc: thôi";
                if (_drag == DragKind.Move)
                {
                    var prim = seg.Find(_primary);
                    bool hose = prim != null && prim.piece && prim.piece.IsHose;
                    if (_noSnap) return "Thả để đặt · không bắt dính (đang giữ Alt) · thả Alt để bắt dính lại";
                    if (LastSnap.snapped)
                    {
                        string t = FLFriendlyNames.PieceEnd(seg, LastSnap.targetUid, LastSnap.targetPort);
                        if (hose) return $"Thả để đặt · gốc sẽ gắn vào {t}";
                        return $"Thả để đặt · sẽ nối với {t} khe {LastSnap.gap:0.00} · giữ Alt: không bắt dính";
                    }
                    if (hose) return "Thả để đặt · ✕ gốc chưa chạm đầu ống nào";
                    return GridOn ? $"Thả để đặt · bắt theo lưới {GridStepValue:0.##}" : "Thả để đặt · lưới đang tắt";
                }
                var sel = FLLevelEditSession.Selection;
                if (sel.Count == 1)
                {
                    var p = seg.Find(sel[0]);
                    if (p != null && p.piece && p.piece.IsHose) return "Kéo chấm trắng: độ dài lúc thả · kéo vòng xanh ngọc: tầm kéo";
                    return $"{FLFriendlyNames.Piece(p)} · R xoay · Ctrl+D nhân bản · Del xoá · mũi tên dịch (Shift ×5) · bấm đúp: tới mảnh";
                }
                if (sel.Count > 1) return $"{FLFriendlyNames.Count(seg, sel)} · R xoay cả nhóm · Ctrl+D nhân bản · Del xoá";
                var hover = HoverUid != null ? seg.Find(HoverUid) : null;
                if (hover != null)
                {
                    if (hover.piece && IsBackdrop(hover.piece.category) && !PickBackdrop)
                        return $"{FLFriendlyNames.Piece(hover)} đang khoá. Bấm [mở] ở thanh dưới để chọn được.";
                    return $"{FLFriendlyNames.Piece(hover)} : bấm để chọn · kéo để di chuyển (tự bắt dính)";
                }
                return "Bấm mảnh để chọn · kéo chỗ trống để chọn nhiều · chuột phải vào mảnh: menu";
            }
        }

        /// <summary>Other slices add items to the right-click menu here (args: menu, piece uid or null for empty space).</summary>
        public static event Action<GenericMenu, string> ContextMenuBuilding;

        /// <summary>Right-click menu of a piece (uid) or of empty space (null), shown on EventType.ContextClick when not
        /// placing / picking.</summary>
        public static GenericMenu BuildContextMenu(string uid)
        {
            var menu = new GenericMenu();
            var seg = FLLevelEditSession.Segment;
            var p = uid != null ? seg?.Find(uid) : null;
            bool locked = FLLevelEditSession.IsLocked;
            void Item(string label, bool enabled, GenericMenu.MenuFunction f)
            {
                if (enabled) menu.AddItem(new GUIContent(label), false, f); else menu.AddDisabledItem(new GUIContent(label));
            }
            if (p != null)
            {
                menu.AddDisabledItem(new GUIContent(FLFriendlyNames.Piece(p)));
                menu.AddSeparator("");
                void SelectIt() { if (!FLLevelEditSession.IsSelected(uid)) FLLevelEditSession.Select(uid, false, false); }
                Item("Xoay ↶ 90°\tR", !locked, () => { SelectIt(); RotateSelection(+1); });
                Item("Xoay ↷ 90°\tShift+R", !locked, () => { SelectIt(); RotateSelection(-1); });
                Item("Nhân bản\tCtrl+D", !locked, () => { SelectIt(); DuplicateSelection(); });
                Item("Xoá\tDel", !locked, () => { SelectIt(); DeleteSelection(); });
                bool rigid = p.piece && p.piece.HasPipe && !p.piece.IsHose;
                bool isFinal = seg.finalConnectors.Exists(f => f != null && f.pieceUid == uid);
                bool hose = p.piece && p.piece.IsHose;
                if (rigid || hose) menu.AddSeparator("");
                if (rigid && !isFinal)
                    Item(FLEditorColors.GlyphTarget + " Đặt làm ống đích", !locked, () => ChooseOutlet(p, null));
                if (isFinal)
                    Item("Đặt vòi sen dưới đầu ra", !locked, PlaceShowerUnderFinal);
                if (hose)
                    Item("Hiện vùng với tới", true, () => { FLLevelGizmos.ShowAllHoseReach = true; SceneView.RepaintAll(); });
                menu.AddSeparator("");
                Item("Tới mảnh\tF", true, () => FLLevelEditorUtil.FrameUid(uid));
            }
            else
            {
                var recent = RecentPieces;
                if (recent.Count == 0) menu.AddDisabledItem(new GUIContent("Đặt mảnh gần đây (chưa có)"));
                foreach (var d in recent)
                {
                    var dd = d;
                    Item("Đặt mảnh gần đây/" + FLGlossary.PieceName(dd), !locked, () => BeginPlacing(dd));
                }
                Item("Bật/tắt lưới\tG", true, ToggleGrid);
                Item(PickBackdrop ? "Khoá nền" : "Mở khoá nền", true, TogglePickBackdrop);
                Item("Chú thích màu", true, FLEditorHooks.ShowLegend);
            }
            try { ContextMenuBuilding?.Invoke(menu, p != null ? uid : null); }
            catch (Exception e) { FLLevelEditorUtil.LogOnce(e); }
            return menu;
        }

        /// <summary>"Nền: khoá [mở]" chip / menu: backdrop, floor and room clickable or not.</summary>
        public static void TogglePickBackdrop()
        {
            PickBackdrop = !PickBackdrop;
            SceneView.RepaintAll();
            RaiseHintChanged();
        }

        // =================================================================== shortcuts
        // All in FLLevelEditShortcutContext: active only while this tool is the active tool, a tầng is open and a Scene view
        // has focus. Outside it Unity keeps its own keys (R = Scale tool, G, [ ], arrows, F), so the keys never do something
        // half-way (F33). The status bar says when the tool is off.

        [Shortcut("FlowLegend/Level Editor/Rotate +90", typeof(FLLevelEditShortcutContext), KeyCode.R)]
        static void ShortcutRotateCcw(ShortcutArguments a) => RotateSelection(+1);

        [Shortcut("FlowLegend/Level Editor/Rotate -90", typeof(FLLevelEditShortcutContext), KeyCode.R, ShortcutModifiers.Shift)]
        static void ShortcutRotateCw(ShortcutArguments a) => RotateSelection(-1);

        [Shortcut("FlowLegend/Level Editor/Frame Selection", typeof(FLLevelEditShortcutContext), KeyCode.F)]
        static void ShortcutFrame(ShortcutArguments a)
        {
            if (!FrameSelection()) { var sv = SceneView.lastActiveSceneView; if (sv) sv.FrameSelected(); }
        }

        [Shortcut("FlowLegend/Level Editor/Toggle Grid", typeof(FLLevelEditShortcutContext), KeyCode.G)]
        static void ShortcutToggleGrid(ShortcutArguments a) => ToggleGrid();

        [Shortcut("FlowLegend/Level Editor/Grid Finer", typeof(FLLevelEditShortcutContext), KeyCode.RightBracket)]
        static void ShortcutGridFiner(ShortcutArguments a) => StepGrid(+1);

        [Shortcut("FlowLegend/Level Editor/Grid Coarser", typeof(FLLevelEditShortcutContext), KeyCode.LeftBracket)]
        static void ShortcutGridCoarser(ShortcutArguments a) => StepGrid(-1);

        [Shortcut("FlowLegend/Level Editor/Nudge Left", typeof(FLLevelEditShortcutContext), KeyCode.LeftArrow)]
        static void ShortcutNudgeL(ShortcutArguments a) => NudgeSelection(Vector2.left, 1f);
        [Shortcut("FlowLegend/Level Editor/Nudge Right", typeof(FLLevelEditShortcutContext), KeyCode.RightArrow)]
        static void ShortcutNudgeR(ShortcutArguments a) => NudgeSelection(Vector2.right, 1f);
        [Shortcut("FlowLegend/Level Editor/Nudge Up", typeof(FLLevelEditShortcutContext), KeyCode.UpArrow)]
        static void ShortcutNudgeU(ShortcutArguments a) => NudgeSelection(Vector2.up, 1f);
        [Shortcut("FlowLegend/Level Editor/Nudge Down", typeof(FLLevelEditShortcutContext), KeyCode.DownArrow)]
        static void ShortcutNudgeD(ShortcutArguments a) => NudgeSelection(Vector2.down, 1f);
        [Shortcut("FlowLegend/Level Editor/Nudge Left x5", typeof(FLLevelEditShortcutContext), KeyCode.LeftArrow, ShortcutModifiers.Shift)]
        static void ShortcutNudgeL5(ShortcutArguments a) => NudgeSelection(Vector2.left, 5f);
        [Shortcut("FlowLegend/Level Editor/Nudge Right x5", typeof(FLLevelEditShortcutContext), KeyCode.RightArrow, ShortcutModifiers.Shift)]
        static void ShortcutNudgeR5(ShortcutArguments a) => NudgeSelection(Vector2.right, 5f);
        [Shortcut("FlowLegend/Level Editor/Nudge Up x5", typeof(FLLevelEditShortcutContext), KeyCode.UpArrow, ShortcutModifiers.Shift)]
        static void ShortcutNudgeU5(ShortcutArguments a) => NudgeSelection(Vector2.up, 5f);
        [Shortcut("FlowLegend/Level Editor/Nudge Down x5", typeof(FLLevelEditShortcutContext), KeyCode.DownArrow, ShortcutModifiers.Shift)]
        static void ShortcutNudgeD5(ShortcutArguments a) => NudgeSelection(Vector2.down, 5f);

        public static void ToggleGrid()
        {
            GridOn = !GridOn;
            FLLevelEditorUtil.Notify(GridOn ? $"Lưới: {GridStepValue}" : "Lưới: tắt");
            SceneView.RepaintAll();
            RaiseHintChanged();
        }

        public static void StepGrid(int dir)
        {
            int i = Array.IndexOf(GridSteps, GridStepValue); if (i < 0) i = 1;
            i = Mathf.Clamp(i + dir, 0, GridSteps.Length - 1);
            GridStepValue = GridSteps[i]; GridOn = true;
            FLLevelEditorUtil.Notify($"Lưới: {GridStepValue}");
            SceneView.RepaintAll();
            RaiseHintChanged();
        }

        /// <summary>Moves the selection by one grid step (0.5 when the grid is off) times <paramref name="mult"/>.</summary>
        public static bool NudgeSelection(Vector2 dir, float mult)
        {
            if (FLLevelEditSession.Selection.Count == 0 || GUIUtility.hotControl != 0 || _drag != DragKind.None) return false;
            if (FLLevelEditSession.GuardLocked()) return true;
            float step = (GridStepValue > 0 ? GridStepValue : 0.5f) * mult;
            var uids = new List<string>(FLLevelEditSession.Selection);
            FLLevelEditSession.Mutate("Dịch mảnh", s =>
            {
                foreach (var u in uids) { var p = s.Find(u); if (p != null) p.position += (Vector3)(dir * step); }
            });
            return true;
        }

        /// <summary>Frames the Scene view on the selection footprints ("Tới mảnh", F). False when nothing is selected.</summary>
        public static bool FrameSelection()
        {
            var sel = FLLevelEditSession.Selection;
            if (!FLLevelEditSession.IsOpen || sel.Count == 0) return false;
            if (sel.Count == 1) { FLLevelEditorUtil.FrameUid(sel[0]); return true; }
            bool any = false; var b = new Bounds();
            foreach (var u in sel)
            {
                var p = FLLevelEditSession.PieceOf(u); if (p == null) continue;
                var r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(p), Rect.zero);
                if (r.width <= 0f && r.height <= 0f) r = new Rect((Vector2)p.position - Vector2.one, Vector2.one * 2f);
                var rb = new Bounds(new Vector3(r.center.x, r.center.y, 0f), new Vector3(r.width, r.height, 1f));
                if (!any) { b = rb; any = true; } else b.Encapsulate(rb);
            }
            if (!any) return false;
            b.Expand(new Vector3(2f, 2f, 0f));
            var sv = SceneView.lastActiveSceneView;
            if (sv) sv.Frame(b, false);
            return true;
        }

        // =================================================================== GUI

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView sv)) return;
            if (!FLLevelEditSession.IsOpen) return;   // the status bar overlay says "Chưa mở tầng nào"
            var e = Event.current;
            int id = GUIUtility.GetControlID(ToolHash, FocusType.Passive);

            if (!Placing && !PickingFinal && FLLevelEditSession.Selection.Count == 1 && _drag == DragKind.None)
                DrawHoseHandles();

            switch (e.GetTypeForControl(id))
            {
                case EventType.Layout:
                    HandleUtility.AddDefaultControl(id);
                    break;

                case EventType.MouseMove:
                    _lastMouse = e.mousePosition;
                    if (Placing) { UpdateGhost(e.mousePosition, e.alt); SetHover(null); e.Use(); break; }
                    UpdateHover(e.mousePosition, false);
                    break;

                case EventType.MouseLeaveWindow:
                    SetHover(null);
                    break;

                case EventType.MouseDown:
                    if (e.button == 1 && (Placing || PickingFinal)) { CancelPlacing(); PickingFinal = false; RaiseHintChanged(); e.Use(); break; }
                    if (e.button != 0) break;
                    if (HandleUtility.nearestControl != id) break;   // a handle / an error pin is under the mouse
                    // Alt + click on empty space stays Unity navigation; Alt + click on a piece = drag without snapping (F32)
                    if (e.alt && !Placing && !PickingFinal && PickUid(e.mousePosition, PickBackdrop) == null) break;
                    OnMouseDown(e, id);
                    break;

                case EventType.MouseDrag:
                    _lastMouse = e.mousePosition;
                    if (GUIUtility.hotControl != id) { if (Placing) UpdateGhost(e.mousePosition, e.alt); break; }
                    OnMouseDrag(e.mousePosition, e.alt);
                    e.Use();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id || e.button != 0) break;
                    OnMouseUp(e);
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;

                case EventType.ContextClick:
                    if (Placing || PickingFinal) { e.Use(); break; }
                    if (_drag != DragKind.None) break;
                    BuildContextMenu(PickUid(e.mousePosition, PickBackdrop)).ShowAsContext();
                    e.Use();
                    break;

                case EventType.KeyDown:
                    OnKeyDown(e);
                    break;

                case EventType.KeyUp:
                    if (e.keyCode == KeyCode.LeftAlt || e.keyCode == KeyCode.RightAlt) OnAltChanged(false);
                    break;

                case EventType.ValidateCommand:
                    if (IsOurCommand(e.commandName)) e.Use();
                    break;

                case EventType.ExecuteCommand:
                    if (IsOurCommand(e.commandName)) { ExecuteCommand(e.commandName); e.Use(); }
                    break;

                case EventType.Repaint:
                    if (_drag == DragKind.Rect) DrawRect();
                    break;
            }
        }

        static bool IsOurCommand(string c) =>
            FLLevelEditSession.Selection.Count > 0 && (c == "Delete" || c == "SoftDelete" || c == "Duplicate" || c == "FrameSelected");

        static void ExecuteCommand(string c)
        {
            if (c == "Delete" || c == "SoftDelete") DeleteSelection();
            else if (c == "Duplicate") DuplicateSelection();
            else if (c == "FrameSelected") FrameSelection();
        }

        // ------------------------------------------------------------------- hover

        static void UpdateHover(Vector2 guiPos, bool force)
        {
            if (_drag != DragKind.None) return;
            double now = EditorApplication.timeSinceStartup;
            if (!force && now - _lastHoverTime < HoverInterval) return;
            _lastHoverTime = now;
            // first what a click would pick, then (to explain the lock) a backdrop under the mouse
            string uid = PickUid(guiPos, PickBackdrop) ?? (PickBackdrop ? null : PickUid(guiPos, true));
            SetHover(uid);
        }

        // ------------------------------------------------------------------- mouse

        static void OnMouseDown(Event e, int id)
        {
            if (Placing)
            {
                UpdateGhost(e.mousePosition, e.alt);
                PlaceGhost();
                if (!e.shift) CancelPlacing();
                e.Use();
                return;
            }
            if (PickingFinal)
            {
                string uid = PickUid(e.mousePosition, false);
                var p = FLLevelEditSession.PieceOf(uid);
                if (p == null || !p.piece || !p.piece.HasPipe || p.piece.IsHose)
                    FLLevelEditorUtil.Notify("Hãy bấm vào một ống cứng (không phải ống mềm).");
                else
                {
                    PickingFinal = false;
                    RaiseHintChanged();
                    ChooseOutlet(p, FLLevelEditorUtil.MouseOnPlane(e.mousePosition));
                }
                e.Use();
                return;
            }

            string hit = PickUid(e.mousePosition, PickBackdrop);
            bool ctrl = e.control || e.command;
            if (e.clickCount == 2 && hit != null && !ctrl && !e.shift)
            {
                // double-click: select + frame ("Tới mảnh"; the hint of a selected piece says "bấm đúp: tới mảnh")
                FLLevelEditorUtil.FrameUid(hit);
                _drag = DragKind.None;
                e.Use();
                return;
            }
            _downGui = e.mousePosition;
            _downWorld = FLLevelEditorUtil.MouseOnPlane(e.mousePosition);
            _noSnap = e.alt;
            if (hit != null)
            {
                if (ctrl) FLLevelEditSession.Select(hit, false, true);
                else if (e.shift) FLLevelEditSession.Select(hit, true, false);
                else if (!FLLevelEditSession.IsSelected(hit)) FLLevelEditSession.Select(hit, false, false);
                if (FLLevelEditSession.IsSelected(hit))
                {
                    _primary = hit;
                    _drag = DragKind.Pending;
                }
                else _drag = DragKind.None;
            }
            else
            {
                if (!ctrl && !e.shift) FLLevelEditSession.SetSelection(null);
                _drag = DragKind.Rect;
                _rectNow = e.mousePosition;
            }
            SetHover(null);
            GUIUtility.hotControl = id;
            e.Use();
        }

        static void OnMouseDrag(Vector2 mouse, bool alt)
        {
            if (_drag == DragKind.Rect) { _rectNow = mouse; SceneView.RepaintAll(); return; }
            if (_drag == DragKind.Pending)
            {
                if ((mouse - _downGui).magnitude < 3f) return;
                BeginMove();
            }
            if (_drag != DragKind.Move) return;
            ApplyMove(mouse, alt);
        }

        static void ApplyMove(Vector2 mouse, bool alt)
        {
            var seg = FLLevelEditSession.Segment;
            var prim = seg?.Find(_primary);
            if (prim == null) { _drag = DragKind.None; return; }
            bool hadSnap = LastSnap.snapped; string hadTarget = LastSnap.targetUid; int hadPort = LastSnap.targetPort; bool hadNoSnap = _noSnap;
            _noSnap = alt;
            Vector3 w = FLLevelEditorUtil.MouseOnPlane(mouse);
            Vector3 delta = w - _downWorld; delta.z = 0f;
            Vector3 start = _starts[_primary];
            Vector3 proposed = start + delta;
            prim.rotation = _primaryStartRot;
            Vector3 target = SnapPosition(seg, prim, proposed, alt, _starts.Keys, out var info);
            LastSnap = info; LastSnapMovingUid = _primary;
            if (info.snapped && prim.piece && prim.piece.IsHose && _starts.Count == 1 && info.rotationSteps >= 0
                && info.rotationSteps != FLLevelGeometryQuiet.RotationSteps(prim.rotation))
                prim.rotation = FLLevelGeometryQuiet.FromSteps(info.rotationSteps, prim.rotation);
            Vector3 d = target - start; d.z = 0f;
            foreach (var kv in _starts)
            {
                var p = seg.Find(kv.Key);
                if (p != null) p.position = kv.Value + d;
            }
            FLLevelEditSession.RePose(_starts.Keys);
            bool rigidSnap = info.snapped && !(prim.piece && prim.piece.IsHose);   // its gap number changes along the snap
            if (rigidSnap || hadSnap != info.snapped || hadTarget != info.targetUid || hadPort != info.targetPort || hadNoSnap != _noSnap)
                RaiseHintChanged();
            SceneView.RepaintAll();
        }

        /// <summary>Alt pressed / released during a drag or while placing: re-evaluate the snap at the last mouse position.</summary>
        static void OnAltChanged(bool alt)
        {
            if (_drag == DragKind.Move) ApplyMove(_lastMouse, alt);
            else if (Placing && _ghostVisible) UpdateGhost(_lastMouse, alt);
        }

        static void BeginMove()
        {
            if (FLLevelEditSession.GuardLocked()) { _drag = DragKind.None; return; }
            var seg = FLLevelEditSession.Segment;
            _starts.Clear();
            foreach (var u in FLLevelEditSession.Selection)
            {
                var p = seg.Find(u);
                if (p != null) _starts[u] = p.position;
            }
            var prim = seg.Find(_primary);
            if (prim == null || _starts.Count == 0) { _drag = DragKind.None; return; }
            _primaryStartRot = prim.rotation;
            _drag = DragKind.Move;
            FLLevelEditSession.Interacting = true;
            RaiseHintChanged();
        }

        static void OnMouseUp(Event e)
        {
            var was = _drag;
            if (_drag == DragKind.Move) CommitMove();
            else if (_drag == DragKind.Pending && !e.shift && !(e.control || e.command))
                FLLevelEditSession.Select(_primary, false, false);   // click on an already selected piece: select only it
            else if (_drag == DragKind.Rect) FinishRect(e.shift || e.control || e.command);
            _drag = DragKind.None;
            _noSnap = false;
            LastSnap = default;
            LastSnapMovingUid = null;
            FLLevelEditSession.Interacting = false;
            if (was == DragKind.Move) RaiseHintChanged();
            UpdateHover(e.mousePosition, true);
        }

        static void CommitMove()
        {
            var seg = FLLevelEditSession.Segment;
            var prim = seg?.Find(_primary);
            if (seg == null || prim == null) return;
            var finals = new Dictionary<string, Vector3>();
            foreach (var kv in _starts) { var p = seg.Find(kv.Key); if (p != null) finals[kv.Key] = p.position; }
            Quaternion finalRot = prim.rotation;
            bool moved = finalRot != _primaryStartRot;
            foreach (var kv in finals) if (kv.Value != _starts[kv.Key]) moved = true;
            // revert, record, re-apply: Undo sees exactly one change for the whole drag
            foreach (var kv in _starts) { var p = seg.Find(kv.Key); if (p != null) p.position = kv.Value; }
            prim.rotation = _primaryStartRot;
            if (!moved || FLLevelEditSession.GuardLocked()) { FLLevelEditSession.RePose(_starts.Keys); return; }
            Undo.RecordObject(FLLevelEditSession.Level, "Di chuyển mảnh");
            foreach (var kv in finals) seg.Find(kv.Key).position = kv.Value;
            prim.rotation = finalRot;
            FLLevelEditSession.AfterDataChanged();
        }

        static void FinishRect(bool additive)
        {
            var seg = FLLevelEditSession.Segment; if (seg == null) return;
            var r = GuiRect(_downGui, _rectNow);
            if (r.width < 3 && r.height < 3) return;
            var sel = additive ? new List<string>(FLLevelEditSession.Selection) : new List<string>();
            foreach (var p in seg.pieces)
            {
                if (p == null || !Pickable(p, PickBackdrop)) continue;
                Vector2 c = PieceCenter(p);
                if (r.Contains(HandleUtility.WorldToGUIPoint(new Vector3(c.x, c.y, 0))) && !sel.Contains(p.uid)) sel.Add(p.uid);
            }
            FLLevelEditSession.SetSelection(sel);
        }

        static Rect GuiRect(Vector2 a, Vector2 b) =>
            Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

        static void DrawRect()
        {
            Handles.BeginGUI();
            var r = GuiRect(_downGui, _rectNow);
            var c = FLEditorColors.Selected;   // rectangle selection = "Đang chọn"
            EditorGUI.DrawRect(r, new Color(c.r, c.g, c.b, 0.12f));
            Handles.color = new Color(c.r, c.g, c.b, 0.9f);
            Handles.DrawPolyLine(new Vector3(r.xMin, r.yMin), new Vector3(r.xMax, r.yMin), new Vector3(r.xMax, r.yMax),
                                 new Vector3(r.xMin, r.yMax), new Vector3(r.xMin, r.yMin));
            Handles.EndGUI();
        }

        // ------------------------------------------------------------------- keys

        static void OnKeyDown(Event e)
        {
            switch (e.keyCode)
            {
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt:
                    OnAltChanged(true);
                    return;
                case KeyCode.Escape:
                    if (Placing || PickingFinal) { CancelPlacing(); PickingFinal = false; RaiseHintChanged(); }
                    else FLLevelEditSession.SetSelection(null);
                    e.Use();
                    return;
                case KeyCode.G:
                    if (e.control || e.command || e.alt) return;
                    ToggleGrid();
                    e.Use();
                    return;
                case KeyCode.LeftBracket:
                case KeyCode.RightBracket:
                    StepGrid(e.keyCode == KeyCode.RightBracket ? 1 : -1);
                    e.Use();
                    return;
                case KeyCode.Backspace:
                case KeyCode.Delete:
                    if (FLLevelEditSession.Selection.Count > 0) { DeleteSelection(); e.Use(); }
                    return;
                case KeyCode.D:
                    if ((e.control || e.command) && FLLevelEditSession.Selection.Count > 0) { DuplicateSelection(); e.Use(); }
                    return;
                case KeyCode.LeftArrow: Nudge(e, Vector2.left); return;
                case KeyCode.RightArrow: Nudge(e, Vector2.right); return;
                case KeyCode.UpArrow: Nudge(e, Vector2.up); return;
                case KeyCode.DownArrow: Nudge(e, Vector2.down); return;
            }
        }

        static void Nudge(Event e, Vector2 dir)
        {
            if (e.alt) return;   // Alt+arrows: Unity's fly mode
            if (NudgeSelection(dir, e.shift ? 5f : 1f)) e.Use();
        }

        // ------------------------------------------------------------------- commands on the selection

        public static void RotateSelection(int delta)
        {
            if (Placing)
            {
                _placingSteps = ((_placingSteps + delta) % 4 + 4) % 4;
                _ghostPiece = null;   // rebuilt with the new rotation
                if (_ghostView) Object.DestroyImmediate(_ghostView);
                if (_ghostVisible) UpdateGhostAt(_lastGhostWorld, false);
                SceneView.RepaintAll();
                return;
            }
            if (_drag == DragKind.Move) return;
            var uids = new List<string>(FLLevelEditSession.Selection);
            if (uids.Count == 0) return;
            FLLevelEditSession.Mutate(delta > 0 ? "Xoay trái 90°" : "Xoay phải 90°", s =>
            {
                foreach (var u in uids)
                {
                    var p = s.Find(u); if (p == null) continue;
                    bool wasLinked = uids.Count == 1 && IsLinked(s, u);
                    FLLevelEdit.RotatePiece(p, delta);
                    if (wasLinked)
                    {
                        // keep the joint: re-snap end-to-end only (no grid) around the rotated pose
                        try
                        {
                            var pos = FLLevelGeometry.Snap(s, p, p.position, 0f, new List<string> { u }, out var si);
                            if (si.snapped) p.position = pos;
                        }
                        catch (NotImplementedException) { }
                    }
                }
            });
        }

        static bool IsLinked(FLSegmentData s, string uid) =>
            FLLevelEditorUtil.Quiet(() => FLLevelGeometry.PreviewLinks(s).Exists(l => l.aUid == uid || l.bUid == uid), false);

        /// <summary>Del / context menu "Xoá". <paramref name="toast"/> false: the caller toasts itself (the inspector's
        /// "Xoá" button says which piece), so the GD sees one toast per action.</summary>
        public static void DeleteSelection() => DeleteSelection(true);

        public static void DeleteSelection(bool toast)
        {
            var uids = new List<string>(FLLevelEditSession.Selection);
            if (uids.Count == 0) return;
            if (FLLevelEditSession.GuardLocked()) return;
            FLLevelEditSession.Mutate(uids.Count == 1 ? "Xoá mảnh" : $"Xoá {uids.Count} mảnh", s =>
            {
                foreach (var u in uids) FLLevelEdit.RemovePiece(s, u);
            });
            FLLevelEditSession.SetSelection(null);
            if (toast) FLLevelEditorUtil.Toast((uids.Count == 1 ? "Đã xoá 1 mảnh" : $"Đã xoá {uids.Count} mảnh") + " · " + FLGlossary.UndoHint);
        }

        public static void DuplicateSelection()
        {
            var uids = new List<string>(FLLevelEditSession.Selection);
            if (uids.Count == 0) return;
            var created = new List<string>();
            FLLevelEditSession.Mutate("Nhân bản mảnh", s =>
            {
                foreach (var u in uids)
                {
                    var np = FLLevelEdit.DuplicatePiece(s, u, new Vector3(0.5f, -0.5f, 0f));
                    if (np != null) created.Add(np.uid);
                }
            });
            if (created.Count > 0) FLLevelEditSession.SetSelection(created);
        }

        // ------------------------------------------------------------------- snapping

        /// <summary>End-to-end snap first, then grid (lane 1 FLLevelGeometry.Snap). Alt = raw position.</summary>
        static Vector3 SnapPosition(FLSegmentData seg, FLPlacedPiece moving, Vector3 proposed, bool noSnap,
                                    ICollection<string> ignore, out FLSnapInfo info)
        {
            info = default;
            if (noSnap) return proposed;
            try { return FLLevelGeometry.Snap(seg, moving, proposed, Grid, ignore, out info); }
            catch (NotImplementedException) { }
            catch (Exception ex) { FLLevelEditorUtil.LogOnce(ex); }
            float g = Grid;   // until lane 1 lands: plain grid
            if (g <= 0f) return proposed;
            return new Vector3(Mathf.Round(proposed.x / g) * g, Mathf.Round(proposed.y / g) * g, proposed.z);
        }

        // ------------------------------------------------------------------- placing (ghost)

        static Vector3 _lastGhostWorld;
        static Quaternion _ghostBaseRot = Quaternion.identity;

        static void UpdateGhost(Vector2 guiPos, bool noSnap) => UpdateGhostAt(FLLevelEditorUtil.MouseOnPlane(guiPos), noSnap);

        /// <summary>World-space version (no camera needed: also used from the R shortcut while placing).</summary>
        static void UpdateGhostAt(Vector3 w, bool noSnap)
        {
            var def = Placing; var seg = FLLevelEditSession.Segment;
            if (!def || seg == null) return;
            _lastGhostWorld = w;
            if (_ghostPiece == null || _ghostPiece.piece != def)
            {
                _ghostPiece = FLLevelEditorUtil.Quiet(() =>
                {
                    var scratch = new FLSegmentData();
                    var gp = FLLevelEdit.AddPiece(scratch, def, w, _placingSteps);
                    if (gp != null) gp.uid = GhostUid;
                    return gp;
                }, null) ?? new FLPlacedPiece
                {
                    uid = GhostUid, piece = def, nodeName = def.defaultName,
                    rotation = FLLevelGeometryQuiet.FromSteps(_placingSteps, Quaternion.identity) * def.defaultRotation,
                    scale = def.defaultScale, liquidConverter = def.defaultLiquid, hasHose = def.IsHose,
                };
                if (_ghostView) Object.DestroyImmediate(_ghostView);
                _ghostBaseRot = _ghostPiece.rotation;
            }
            Vector3 proposed = new Vector3(w.x, w.y, def.defaultPosition.z);
            _ghostPiece.rotation = _ghostBaseRot;
            _ghostPiece.position = SnapPosition(seg, _ghostPiece, proposed, noSnap, null, out var info);
            // hoses snapped onto a pipe end turn their RotationRoot to the end's outward (FLSnapInfo.rotationSteps is absolute)
            if (info.snapped && def.IsHose && info.rotationSteps >= 0)
                _ghostPiece.rotation = FLLevelGeometryQuiet.FromSteps(info.rotationSteps, _ghostBaseRot);
            bool snapChanged = info.snapped != LastSnap.snapped || info.targetUid != LastSnap.targetUid;
            LastSnap = info; LastSnapMovingUid = GhostUid;
            if (!_ghostView)
            {
                var root = FLLevelEditSession.Root;
                if (def.prefab2D && root)
                {
                    _ghostView = FLLevelEditorUtil.InstantiateView(def, root);
                    _ghostView.name = "__placing_ghost__";
                    // the ghost is drawn over the level (piece-internal order from the prefab bake order)
                    foreach (var r in _ghostView.GetComponentsInChildren<Renderer>(true)) r.sortingLayerName = "FX";
                    foreach (var t in _ghostView.GetComponentsInChildren<Transform>(true))
                        t.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.HideInHierarchy | HideFlags.NotEditable;
                }
            }
            if (_ghostView) FLLevelEditSession.PoseView(_ghostView, _ghostPiece);
            _ghostVisible = true;
            if (snapChanged) RaiseHintChanged();
            SceneView.RepaintAll();
        }

        public static FLPlacedPiece GhostPiece => Placing && _ghostVisible ? _ghostPiece : null;

        static void PlaceGhost()
        {
            var def = Placing;
            if (!def || _ghostPiece == null) return;
            if (FLLevelEditSession.GuardLocked()) return;
            Vector3 pos = _ghostPiece.position;
            Quaternion rot = _ghostPiece.rotation;
            int steps = _placingSteps;
            string uid = null;
            FLLevelEditSession.Mutate("Đặt " + FLGlossary.PieceName(def), s =>
            {
                var np = FLLevelEdit.AddPiece(s, def, pos, steps);
                if (np == null) return;
                np.rotation = rot;   // same as AddPiece's unless a hose was auto-rotated by the snap
                uid = np.uid;
            });
            if (uid != null) FLLevelEditSession.SetSelection(new[] { uid });
        }

        /// <summary>Palette drag &amp; drop into the Scene view (called from the session's duringSceneGui).</summary>
        public static void HandleDragAndDrop(SceneView sv)
        {
            var e = Event.current;
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform && e.type != EventType.DragExited) return;
            var def = DragAndDrop.GetGenericData("FLPieceDefinition") as FLPieceDefinition;
            if (!def) foreach (var o in DragAndDrop.objectReferences) if (o is FLPieceDefinition d) { def = d; break; }
            if (!def) return;
            if (e.type == EventType.DragExited) { if (Placing == def && _drag == DragKind.None) CancelPlacing(); return; }
            if (FLLevelEditSession.IsLocked) { DragAndDrop.visualMode = DragAndDropVisualMode.Rejected; e.Use(); return; }
            if (Placing != def) { CancelPlacing(); Placing = def; _placingSteps = 0; RememberRecent(def); RaiseHintChanged(); }
            UpdateGhost(e.mousePosition, e.alt);
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                PlaceGhost();
                CancelPlacing();
                Activate();
            }
            e.Use();
        }

        // ------------------------------------------------------------------- picking

        public static bool IsBackdrop(FLPieceCategory c) =>
            c == FLPieceCategory.Backdrop || c == FLPieceCategory.Floor || c == FLPieceCategory.Room;

        static bool Pickable(FLPlacedPiece p, bool allowBackdrop) =>
            allowBackdrop || !p.piece || !IsBackdrop(p.piece.category);

        public static string PickUid(Vector2 guiPos, bool allowBackdrop)
        {
            // markers (spawn points, girl, tutorial text, camera bounds: no renderer) are drawn on top of everything,
            // so a click on their disc picks them before any mesh behind them
            string marker = PickMarker(guiPos);
            if (marker != null) return marker;
            var ignore = new List<GameObject>();
            if (_ghostView) ignore.AddRange(Descendants(_ghostView));
            bool anyHit = false;
            for (int i = 0; i < 12; i++)
            {
                var go = HandleUtility.PickGameObject(guiPos, false, ignore.ToArray());
                if (!go) break;
                anyHit = true;
                string uid = FLLevelEditSession.UidOf(go);
                var p = FLLevelEditSession.PieceOf(uid);
                if (p != null && Pickable(p, allowBackdrop)) return uid;
                var v = FLLevelEditSession.ViewOf(uid);
                if (v) ignore.AddRange(Descendants(v)); else ignore.Add(go);
            }
            // geometric fallback: markers (no renderer), hose tubes (generated at runtime), then footprints
            var seg = FLLevelEditSession.Segment; if (seg == null) return null;
            string best = null; float bestD = 14f;
            foreach (var p in seg.pieces)
            {
                if (p == null || !Pickable(p, allowBackdrop)) continue;
                bool noMesh = !p.piece || !FLLevelEditorUtil.HasVisual(p.piece) || p.piece.IsHose;
                if (!noMesh) continue;
                Vector2 c = p.piece && p.piece.IsHose ? HoseMid(p) : (Vector2)p.position;
                float d = (HandleUtility.WorldToGUIPoint(new Vector3(c.x, c.y, 0)) - guiPos).magnitude;
                if (d < bestD) { bestD = d; best = p.uid; }
            }
            if (best != null) return best;
            // footprints: pieces without a view mesh, or every piece if renderer picking found nothing at all
            // (smallest footprint wins so a pipe beats the room behind it)
            Vector2 w = FLLevelEditorUtil.MouseOnPlane(guiPos);
            float bestArea = float.MaxValue;
            foreach (var p in seg.pieces)
            {
                if (p == null || !Pickable(p, allowBackdrop) || !p.piece) continue;
                if (FLLevelEditorUtil.HasVisual(p.piece) && anyHit) continue;
                var r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(p), Rect.zero);
                float area = r.width * r.height;
                if (r.width > 0 && r.Contains(w) && area < bestArea) { bestArea = area; best = p.uid; }
            }
            return best;
        }

        /// <summary>Nearest marker piece whose drawn disc (radius 0.5 world, at least 14 px) contains the click.</summary>
        static string PickMarker(Vector2 guiPos)
        {
            var seg = FLLevelEditSession.Segment; if (seg == null) return null;
            Vector2 w = FLLevelEditorUtil.MouseOnPlane(guiPos);
            string best = null; float bestD = float.MaxValue;
            foreach (var p in seg.pieces)
            {
                if (p == null || !p.piece || p.piece.IsHose || FLLevelEditorUtil.HasVisual(p.piece)) continue;
                float px = (HandleUtility.WorldToGUIPoint(new Vector3(p.position.x, p.position.y, 0)) - guiPos).magnitude;
                float wd = Vector2.Distance(w, p.position);
                if (px > 14f && wd > 0.5f) continue;
                if (wd < bestD) { bestD = wd; best = p.uid; }
            }
            return best;
        }

        static IEnumerable<GameObject> Descendants(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) yield return t.gameObject;
        }

        static Vector2 HoseMid(FLPlacedPiece p)
        {
            Vector2 a = p.position;
            Vector2 b = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseRestFinish(p), a);
            return (a + b) * 0.5f;
        }

        public static Vector2 PieceCenter(FLPlacedPiece p)
        {
            var r = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldFootprint(p), Rect.zero);
            return r.width > 0 || r.height > 0 ? r.center : (Vector2)p.position;
        }

        // ------------------------------------------------------------------- ống đích (A12: never port numbers)

        /// <summary>"🎯 Đặt làm ống đích" on <paramref name="p"/>: one free end = set it (+ vòi sen) in one Undo step; several =
        /// a menu worded with directions ("Đầu ra ở bên phải"), nearest to <paramref name="click"/> first.</summary>
        static void ChooseOutlet(FLPlacedPiece p, Vector3? click)
        {
            var seg = FLLevelEditSession.Segment;
            if (seg == null || p == null || !p.piece) return;
            string uid = p.uid;
            var free = FLLevelEditorUtil.Quiet(() => FLLevelEdit.FindOutletPorts(seg, uid), null) ?? new List<int>();
            if (free.Count == 1) { SetFinal(uid, free[0]); return; }
            var ports = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.WorldPorts(p), null);
            var candidates = new List<int>(free);
            if (candidates.Count == 0 && ports != null)
                foreach (var wp in ports) if (!wp.isHoseFixed && !wp.isHoseFree) candidates.Add(wp.index);
            if (candidates.Count == 0) { FLLevelEditorUtil.Notify("Ống này không có đầu nào làm đầu ra được."); return; }
            if (candidates.Count == 1) { SetFinal(uid, candidates[0]); return; }
            if (click.HasValue && ports != null)
            {
                Vector2 c = click.Value;
                float D(int k) { foreach (var wp in ports) if (wp.index == k) return Vector2.Distance(wp.position, c); return float.MaxValue; }
                candidates.Sort((a, b) => D(a).CompareTo(D(b)));
            }
            var menu = new GenericMenu();
            menu.AddDisabledItem(new GUIContent("Đầu nào đổ nước xuống vòi sen?"));
            menu.AddSeparator("");
            var used = new Dictionary<string, int>();
            for (int i = 0; i < candidates.Count; i++)
            {
                int k = candidates[i];
                string label = FLFriendlyNames.OutletChoice(p, k);
                used[label] = used.TryGetValue(label, out int n) ? n + 1 : 1;
                if (used[label] > 1) label += $" (thứ {used[label]})";
                if (i == 0 && click.HasValue) label += " · gần chỗ bấm";
                menu.AddItem(new GUIContent(label), false, () => SetFinal(uid, k));
            }
            menu.ShowAsContext();
        }

        static void SetFinal(string uid, int port)
        {
            if (FLLevelEditSession.GuardLocked()) return;
            var lib = FLLevelEditSession.Library;
            FLLevelEditSession.Mutate("Chọn ống đích", s =>
            {
                FLLevelEdit.SetFinal(s, uid, port);
                if (lib) FLLevelEdit.PlaceShowerUnder(s, uid, port, lib);
            });
            var seg = FLLevelEditSession.Segment;
            bool shower = seg != null && seg.pieces.Exists(q => q != null && q.piece && q.piece.category == FLPieceCategory.Shower);
            FLLevelEditorUtil.Toast($"Đã chọn {FLFriendlyNames.Piece(seg, uid)} làm ống đích"
                                    + (shower ? " · vòi sen đã dời tới dưới đầu ra" : "") + " · " + FLGlossary.UndoHint);
        }

        static void PlaceShowerUnderFinal()
        {
            if (FLLevelEditSession.GuardLocked()) return;
            var seg = FLLevelEditSession.Segment; var lib = FLLevelEditSession.Library;
            if (seg == null || !lib) return;
            if (!FLLevelEditorUtil.Quiet(() => FLFixActions.FinalOutlet(seg, out _, out _), false))
            { FLLevelEditorUtil.Notify("Chưa tìm thấy đầu ra của ống đích."); return; }
            FLFixActions.FinalOutlet(seg, out string uid, out int port);
            FLLevelEditSession.Mutate("Đặt vòi sen", s => FLLevelEdit.PlaceShowerUnder(s, uid, port, lib));
            FLLevelEditorUtil.Toast("Đã dời vòi sen tới dưới đầu ra · " + FLGlossary.UndoHint);
        }

        // ------------------------------------------------------------------- hose handles

        static void DrawHoseHandles()
        {
            var p = FLLevelEditSession.PieceOf(FLLevelEditSession.Primary);
            if (p == null || !p.piece || !p.piece.IsHose) return;
            var def = p.piece;
            bool locked = FLLevelEditSession.IsLocked;
            Vector2 root2 = FLLevelGizmos.HoseRoot(p);
            Vector3 root = new Vector3(root2.x, root2.y, 0f);
            Vector2 wallOut = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseWallOut(p), Vector2.zero);
            if (wallOut.sqrMagnitude < 1e-6f) return;
            wallOut.Normalize();

            // rest Finish dot ("chấm trắng"): drag along the RotationRoot axis -> restLength (step 0.5)
            Vector2 finish = FLLevelEditorUtil.Quiet(() => FLLevelGeometry.HoseRestFinish(p), root2);
            Vector2 rrOrigin = FLLevelEditorUtil.Quiet(() =>
                (Vector2)FLLevelGeometry.NodeMatrix(p, def.hose.rotationRootNode).MultiplyPoint3x4(Vector3.zero), root2);
            float hs = HandleUtility.GetHandleSize(root) * 0.09f;
            Vector2 ringPt = root2 + wallOut * p.hose.maxDragDistance;
            if (!locked)
            {
                Handles.color = HoseRestHandle;
                EditorGUI.BeginChangeCheck();
                Vector3 nf = Handles.FreeMoveHandle(new Vector3(finish.x, finish.y, 0f), hs, Vector3.zero, Handles.DotHandleCap);
                if (EditorGUI.EndChangeCheck())
                {
                    float proj = Vector2.Dot((Vector2)nf - rrOrigin, wallOut);
                    float len = Mathf.Max(0.5f, Mathf.Round(proj / 0.5f) * 0.5f);
                    if (!Mathf.Approximately(len, p.hose.restLength))
                        FLLevelEditSession.Mutate("Độ dài lúc thả", s => { var q = s.Find(p.uid); if (q != null) q.hose.restLength = len; });
                }

                // ring handle ("vòng xanh ngọc"): maxDragDistance (step 0.5, 1..12)
                Handles.color = FLEditorColors.Hose;
                EditorGUI.BeginChangeCheck();
                Vector3 nr = Handles.FreeMoveHandle(new Vector3(ringPt.x, ringPt.y, 0f), hs * 1.2f, Vector3.zero, Handles.CircleHandleCap);
                if (EditorGUI.EndChangeCheck())
                {
                    float r = Mathf.Clamp(Mathf.Round(Vector2.Distance(nr, root2) / 0.5f) * 0.5f, 1f, 12f);
                    if (!Mathf.Approximately(r, p.hose.maxDragDistance))
                        FLLevelEditSession.Mutate("Tầm kéo", s => { var q = s.Find(p.uid); if (q != null) q.hose.maxDragDistance = r; });
                }
            }
            Handles.Label(new Vector3(ringPt.x, ringPt.y, 0f), $"  tầm kéo {p.hose.maxDragDistance:0.#}", EditorStyles.whiteMiniLabel);
            Handles.Label(new Vector3(finish.x, finish.y, 0f), $"  dài {p.hose.restLength:0.##}", EditorStyles.whiteMiniLabel);
        }
    }

    /// <summary>Lane 1 rotation helpers with a local fallback while the stubs are not implemented (UI only).</summary>
    static class FLLevelGeometryQuiet
    {
        public static int RotationSteps(Quaternion q)
        {
            try { return FLLevelGeometry.RotationSteps(q); }
            catch (NotImplementedException) { }
            float z = q.eulerAngles.z;
            int s = Mathf.RoundToInt(z / 90f);
            return Mathf.Abs(Mathf.DeltaAngle(z, s * 90f)) < 0.01f ? ((s % 4) + 4) % 4 : -1;
        }

        public static Quaternion FromSteps(int steps, Quaternion fallback)
        {
            try { return FLLevelGeometry.FromSteps(steps); }
            catch (NotImplementedException) { return Quaternion.Euler(0, 0, 90f * steps); }
        }
    }

    /// <summary>Shortcut context of the Level Editor tool: active only while FLLevelEditTool is the active tool,
    /// a tầng is open and a Scene view has keyboard focus. Being a registered (tool) context it takes the key
    /// before Unity's own window/tool bindings of the same key (R, G, [ ], arrows, F); elsewhere Unity keeps them.</summary>
    [InitializeOnLoad]
    public class FLLevelEditShortcutContext : IShortcutContext
    {
        static readonly FLLevelEditShortcutContext Instance = new FLLevelEditShortcutContext();

        static FLLevelEditShortcutContext()
        {
            EditorApplication.update += Register;   // first editor tick (not delayCall, see FLLevelEditorUtil.Defer)
        }

        static void Register()
        {
            EditorApplication.update -= Register;
            try { ShortcutManager.RegisterContext(Instance); }
            catch (Exception e) { Debug.LogException(e); }
        }

        public bool active =>
            FLLevelEditTool.IsActiveTool && FLLevelEditSession.IsOpen && EditorWindow.focusedWindow is SceneView
            && GUIUtility.hotControl == 0 && !EditorGUIUtility.editingTextField;
    }
}
