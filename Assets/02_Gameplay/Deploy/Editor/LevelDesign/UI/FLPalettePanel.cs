using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Bảng mảnh (UX spec §4.7, slice S2): search, "Gần đây" row, the 4 workflow groups of FLGlossary.PaletteGroups with large
    /// icons, Vietnamese names and one hint per piece. Click = placing mode (click again or Esc = stop), drag = drop into the
    /// Scene view (drag data "FLPieceDefinition", handled by FLLevelEditTool.HandleDragAndDrop). Unique pieces already in the
    /// tầng (Vòi sen, Thợ, Cô gái, Tường nền) show "đã có" and select the existing one (B16). Subscribes
    /// FLEditorHooks.PaletteFlashRequested ("Chỉ cho tôi": scroll + 2 s orange border). The "Cho chọn nền" toggle left the
    /// palette: the backdrop lock lives in the state line chip / Scene context menu (§4.5, §4.12).
    /// </summary>
    public class FLPalettePanel
    {
        // ------------------------------------------------------------------ layout
        const float BigCell = 96f, BigIcon = 72f, BigCellH = 104f;
        const float SmallCell = 64f, SmallIcon = 40f, SmallCellH = 70f;
        const float Gap = 4f, FlashSeconds = 2f;

        // ------------------------------------------------------------------ GD text (Vietnamese, glossary terms only)
        // GD text lives in FLGlossary (Palette* members); short local aliases keep the drawing code readable
        const string TitleText = FLGlossary.PaletteTitle;
        const string SearchPlaceholder = FLGlossary.PaletteSearchPlaceholder;
        const string RecentTitle = FLGlossary.PaletteRecent;
        const string BadgeHave = FLGlossary.PaletteHave;
        const string FooterIdle = FLGlossary.PaletteFooterIdle;
        const string FooterNoSession = FLGlossary.PaletteFooterNoSession;
        const string FooterNoLevel = FLGlossary.PaletteFooterNoLevel;
        const string FooterLocked = FLGlossary.PaletteFooterLocked;
        const string TipBig = FLGlossary.PaletteTipBig, TipSmall = FLGlossary.PaletteTipSmall;
        const string TipDecor = FLGlossary.PaletteTipDecor;
        const string TipCellAction = FLGlossary.PaletteTipCellAction;
        const string TipCellHave = FLGlossary.PaletteTipCellHave;
        const string ClearSearch = FLGlossary.PaletteClearSearch;
        static string FooterPlacing(FLPieceDefinition d) => FLGlossary.PaletteFooterPlacing(d);
        static string NoMatch(string s) => FLGlossary.PaletteNoMatch(s);
        static string HaveToast(FLPieceDefinition d) => FLGlossary.PaletteHaveToast(d);

        // ------------------------------------------------------------------ prefs (not GD-visible)
        const string PrefBig = "FL_LE_PaletteBig", PrefFold = "FL_LE_PaletteFold_", PrefRecent = "FL_LE_PaletteRecent";
        const int RecentMax = 5;

        // ------------------------------------------------------------------ state
        string _search = "";
        SearchField _searchField;
        Vector2 _scroll;
        FLPieceDefinition _pressed;
        Vector2 _pressPos;
        EditorWindow _host;
        bool _hooked;

        string _flashId;
        double _flashUntil;
        string _scrollToId;
        bool _ticking;
        readonly Dictionary<string, Rect> _cellRects = new Dictionary<string, Rect>();

        static readonly List<string> _recentIds = new List<string>();
        static bool _recentLoaded;
        static FLPieceDefinition _lastToolHead;

        GUIStyle _nameBig, _nameSmall, _badge, _groupHeader;

        // ================================================================== lifecycle

        /// <summary>Optional (S1 window OnEnable): subscribe the "Chỉ cho tôi" flash before the panel is first drawn.
        /// The panel also subscribes itself on its first OnGUI.</summary>
        public void OnEnable(EditorWindow host = null)
        {
            if (host) _host = host;
            Hook();
        }

        /// <summary>S1 window OnDisable: unsubscribe (FlashPaletteItem then returns false while no palette is shown).</summary>
        public void OnDisable()
        {
            if (_hooked) FLEditorHooks.PaletteFlashRequested -= OnFlashRequested;
            _hooked = false;
            FLPaletteIcons.Updated -= RepaintHost;
            StopTick();
        }

        void Hook()
        {
            if (_hooked) return;
            FLEditorHooks.PaletteFlashRequested -= OnFlashRequested;
            FLEditorHooks.PaletteFlashRequested += OnFlashRequested;
            FLPaletteIcons.Updated -= RepaintHost;
            FLPaletteIcons.Updated += RepaintHost;
            _hooked = true;
        }

        void RepaintHost()
        {
            if (_host) _host.Repaint();
            else if (HostDestroyed) OnDisable();
        }

        /// <summary>The window that drew this panel was closed (Unity object destroyed, C# reference still set).</summary>
        bool HostDestroyed => !ReferenceEquals(_host, null) && !_host;

        // ================================================================== host contract

        /// <summary>S0 frozen host contract (S1 window): the panel draws itself inside <paramref name="area"/> (window coordinates).</summary>
        public void OnGUI(FLLevelEditorWindow w, Rect area)
        {
            GUILayout.BeginArea(area);
            try { Draw(w, area.width, true); }
            finally { GUILayout.EndArea(); }
        }

        /// <summary>Old overload (current window tab layout), kept until S1 lands.</summary>
        public void OnGUI(FLLevelEditorWindow w, float width) => Draw(w, width, false);

        // ================================================================== drawing

        void Draw(FLLevelEditorWindow w, float width, bool ownArea)
        {
            if (w) _host = w;
            Hook();
            EnsureStyles();
            var e = Event.current;

            DrawTitle();

            var lib = FLLevelEditSession.Library;
            if (!lib)
            {
                GUILayout.Label(FLEditorColors.GlyphWarn + " " + FLGlossary.NoLibrary, FLEditorColors.Card);
                return;
            }

            SyncRecent();
            bool canPlace = FLLevelEditSession.IsOpen && !FLLevelEditSession.IsLocked;
            var seg = FLLevelEditSession.IsOpen ? FLLevelEditSession.Segment : null;

            // Esc in the palette stops placing (the Scene tool handles Esc / right click in the Scene)
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && FLLevelEditTool.Placing)
            {
                FLLevelEditTool.CancelPlacing();
                e.Use();
            }

            var visible = Collect(lib);
            DrawSearch(visible);

            _scroll = ownArea ? EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true)) : EditorGUILayout.BeginScrollView(_scroll);
            float avail = Mathf.Max(SmallCell, width - 18f);
            bool big = EditorPrefs.GetBool(PrefBig, true);
            bool searching = !string.IsNullOrEmpty(_search.Trim());

            if (!searching) DrawRecent(lib, avail, canPlace, seg);

            int shown = 0;
            for (int g = 0; g < FLGlossary.PaletteGroups.Length; g++)
            {
                var defs = visible[g];
                if (defs.Count == 0) continue;
                shown += defs.Count;
                var grp = FLGlossary.PaletteGroups[g];
                bool open = searching || EditorPrefs.GetBool(PrefFold + g, true);
                var header = new GUIContent($"{grp.title} ({defs.Count})", grp.Contains(FLPieceCategory.Backdrop) ? TipDecor : null);
                bool now = EditorGUILayout.Foldout(open, header, true, _groupHeader);
                if (!searching && now != open) EditorPrefs.SetBool(PrefFold + g, now);
                if (!now) continue;
                DrawGrid(defs, avail, big, canPlace, seg, true);
                GUILayout.Space(4);
            }

            if (shown == 0 && searching)
            {
                GUILayout.Label(NoMatch(_search.Trim()), FLEditorColors.Hint);
                if (GUILayout.Button(ClearSearch, GUILayout.Width(90))) { _search = ""; GUI.FocusControl(null); }
            }
            EditorGUILayout.EndScrollView();

            ApplyPendingScroll();

            // footer hint
            string footer = !FLLevelEditSession.Level ? FooterNoLevel
                : !FLLevelEditSession.IsOpen ? FooterNoSession
                : FLLevelEditSession.IsLocked ? FooterLocked
                : FLLevelEditTool.Placing ? FooterPlacing(FLLevelEditTool.Placing)
                : FooterIdle;
            GUILayout.Box(GUIContent.none, GUILayout.ExpandWidth(true), GUILayout.Height(1f));
            GUILayout.Label(footer, FLEditorColors.Hint);

            if (e.rawType == EventType.MouseUp) _pressed = null;
        }

        void DrawTitle()
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(TitleText, FLEditorColors.Title);
                GUILayout.FlexibleSpace();
                bool big = EditorPrefs.GetBool(PrefBig, true);
                bool nb = GUILayout.Toggle(big, new GUIContent("▦ to", TipBig), EditorStyles.miniButtonLeft, GUILayout.Width(44));
                bool ns = GUILayout.Toggle(!big, new GUIContent("▤ nhỏ", TipSmall), EditorStyles.miniButtonRight, GUILayout.Width(48));
                if (nb != big) EditorPrefs.SetBool(PrefBig, nb);
                else if (ns == big) EditorPrefs.SetBool(PrefBig, !ns);
            }
        }

        void DrawSearch(List<FLPieceDefinition>[] visible)
        {
            _searchField ??= new SearchField();
            var e = Event.current;
            // Enter with exactly one match: start placing it
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && _searchField.HasFocus())
            {
                FLPieceDefinition only = null; int n = 0;
                foreach (var l in visible) foreach (var d in l) { only = d; n++; }
                if (n == 1 && !string.IsNullOrEmpty(_search)) { Click(only, FLLevelEditSession.IsOpen && !FLLevelEditSession.IsLocked, FLLevelEditSession.Segment); e.Use(); }
            }
            var r = GUILayoutUtility.GetRect(1f, 20f, GUILayout.ExpandWidth(true));
            _search = _searchField.OnGUI(r, _search) ?? "";
            if (string.IsNullOrEmpty(_search) && !_searchField.HasFocus() && e.type == EventType.Repaint)
                GUI.Label(new Rect(r.x + 18f, r.y + 1f, r.width - 36f, r.height), SearchPlaceholder, FLEditorColors.Hint);
            GUILayout.Space(2);
        }

        void DrawRecent(FLPieceLibrary lib, float avail, bool canPlace, FLSegmentData seg)
        {
            var defs = new List<FLPieceDefinition>();
            foreach (var id in _recentIds)
            {
                var d = lib.Get(id);
                if (d && d.showInPalette && FLGlossary.PaletteGroupOf(d.category) >= 0) defs.Add(d);
            }
            if (defs.Count == 0) return;
            GUILayout.Label(RecentTitle, EditorStyles.miniBoldLabel);
            int cols = Mathf.Max(1, Mathf.FloorToInt((avail + Gap) / (SmallCell + Gap)));
            var row = GUILayoutUtility.GetRect(avail, SmallCellH + Gap);
            for (int c = 0; c < cols && c < defs.Count; c++)
                DrawCell(new Rect(row.x + c * (SmallCell + Gap), row.y, SmallCell, SmallCellH), defs[c], true, canPlace, seg, false);
            GUILayout.Space(2);
        }

        void DrawGrid(List<FLPieceDefinition> defs, float avail, bool big, bool canPlace, FLSegmentData seg, bool record)
        {
            float cw = big ? BigCell : SmallCell, ch = big ? BigCellH : SmallCellH;
            int cols = Mathf.Max(1, Mathf.FloorToInt((avail + Gap) / (cw + Gap)));
            for (int i = 0; i < defs.Count; i += cols)
            {
                var row = GUILayoutUtility.GetRect(avail, ch + Gap);
                for (int c = 0; c < cols && i + c < defs.Count; c++)
                    DrawCell(new Rect(row.x + c * (cw + Gap), row.y, cw, ch), defs[i + c], !big, canPlace, seg, record);
            }
        }

        void DrawCell(Rect r, FLPieceDefinition def, bool small, bool canPlace, FLSegmentData seg, bool record)
        {
            var e = Event.current;
            string haveUid = ExistingUnique(seg, def);
            bool active = FLLevelEditTool.Placing == def;
            bool hover = r.Contains(e.mousePosition);
            bool flashing = _flashId != null && def.id == _flashId && EditorApplication.timeSinceStartup < _flashUntil;
            float iconSize = small ? SmallIcon : BigIcon;

            if (e.type == EventType.Repaint)
            {
                if (record) _cellRects[def.id] = r;
                var oldColor = GUI.color;
                if (!canPlace) { var c = GUI.color; c.a *= 0.4f; GUI.color = c; }
                EditorStyles.helpBox.Draw(r, GUIContent.none, false, false, false, false);
                var iconRect = new Rect(r.x + (r.width - iconSize) * 0.5f, r.y + 3f, iconSize, iconSize);
                FLPaletteIcons.Draw(iconRect, def);
                var lr = new Rect(r.x + 2f, iconRect.yMax + 1f, r.width - 4f, r.yMax - iconRect.yMax - 2f);
                GUI.Label(lr, FLGlossary.PieceName(def), small ? _nameSmall : _nameBig);
                GUI.color = oldColor;

                if (haveUid != null)
                {
                    var size = _badge.CalcSize(new GUIContent(BadgeHave));
                    var br = new Rect(r.xMax - size.x - 3f, r.y + 3f, size.x, size.y);
                    EditorGUI.DrawRect(br, FLEditorColors.TagBack);
                    GUI.Label(br, BadgeHave, _badge);
                }
                if (flashing)
                {
                    float t = (float)(_flashUntil - EditorApplication.timeSinceStartup);
                    var fc = FLEditorColors.Flash;
                    fc.a *= 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f));
                    Outline(r, fc, 3f);
                }
                else if (active) DashedOutline(r, FLEditorColors.Placing, 2f);   // "đang đặt" = the ghost's colour + dashes
                else if (hover && canPlace) Outline(r, FLEditorColors.Hover, 1f);
            }

            GUI.Label(r, new GUIContent("", Tooltip(def, haveUid != null)), GUIStyle.none);

            switch (e.type)
            {
                case EventType.MouseDown when hover && e.button == 0:
                    _pressed = def; _pressPos = e.mousePosition;
                    e.Use();
                    break;
                case EventType.MouseDrag when _pressed == def && canPlace && haveUid == null && (e.mousePosition - _pressPos).magnitude > 6f:
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.SetGenericData("FLPieceDefinition", def);
                    DragAndDrop.objectReferences = new Object[] { def };
                    DragAndDrop.StartDrag(FLGlossary.PieceName(def));
                    PushRecent(def.id);
                    _pressed = null;
                    e.Use();
                    break;
                case EventType.MouseUp when _pressed == def:
                    _pressed = null;
                    if (hover) Click(def, canPlace, seg);
                    e.Use();
                    break;
            }
        }

        void Click(FLPieceDefinition def, bool canPlace, FLSegmentData seg)
        {
            if (!def) return;
            if (!FLLevelEditSession.IsOpen)
            {
                FLLevelEditorUtil.Notify(FLLevelEditSession.Level ? FooterNoSession : FooterNoLevel);
                return;
            }
            string haveUid = ExistingUnique(seg, def);
            if (haveUid != null)
            {
                // B16: a unique piece is selected, never duplicated (selection works on a locked template too)
                FLLevelEditTool.CancelPlacing();
                FLLevelEditorUtil.FrameUid(haveUid);
                FLLevelEditorUtil.Toast(HaveToast(def));
                return;
            }
            if (!canPlace) { FLLevelEditSession.GuardLocked(); return; }
            if (FLLevelEditTool.Placing == def) { FLLevelEditTool.CancelPlacing(); return; }
            FLLevelEditTool.BeginPlacing(def);
            PushRecent(def.id);
        }

        static string ExistingUnique(FLSegmentData seg, FLPieceDefinition def)
        {
            if (seg == null || !def || !def.uniqueName) return null;
            foreach (var p in seg.pieces)
                if (p != null && p.piece == def && !string.IsNullOrEmpty(p.uid)) return p.uid;
            return null;
        }

        static string Tooltip(FLPieceDefinition def, bool have)
        {
            string name = FLGlossary.PieceName(def);
            string hint = FLGlossary.PieceHint(def.id);
            var sb = new StringBuilder();
            if (!hint.StartsWith(name, StringComparison.OrdinalIgnoreCase)) sb.Append(name).Append('\n');
            sb.Append(hint).Append('\n');
            sb.Append(have ? TipCellHave : TipCellAction);
            return sb.ToString();
        }

        static void Outline(Rect r, Color c, float t)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, t), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, t, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        static void DashedOutline(Rect r, Color c, float t)
        {
            const float dash = 6f, gap = 4f;
            for (float x = r.x; x < r.xMax; x += dash + gap)
            {
                float w = Mathf.Min(dash, r.xMax - x);
                EditorGUI.DrawRect(new Rect(x, r.y, w, t), c);
                EditorGUI.DrawRect(new Rect(x, r.yMax - t, w, t), c);
            }
            for (float y = r.y; y < r.yMax; y += dash + gap)
            {
                float h = Mathf.Min(dash, r.yMax - y);
                EditorGUI.DrawRect(new Rect(r.x, y, t, h), c);
                EditorGUI.DrawRect(new Rect(r.xMax - t, y, t, h), c);
            }
        }

        void EnsureStyles()
        {
            if (_nameBig != null) return;
            _nameBig = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.UpperCenter, wordWrap = true, clipping = TextClipping.Clip, fontSize = 11 };
            _nameSmall = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, wordWrap = true, clipping = TextClipping.Clip };
            _badge = new GUIStyle(FLEditorColors.Tag) { fontSize = 9 };
            _badge.normal.textColor = FLEditorColors.Info;
            _groupHeader = new GUIStyle(EditorStyles.foldoutHeader) { fontStyle = FontStyle.Bold };
        }

        // ================================================================== search

        List<FLPieceDefinition>[] Collect(FLPieceLibrary lib)
        {
            var groups = new List<FLPieceDefinition>[FLGlossary.PaletteGroups.Length];
            for (int i = 0; i < groups.Length; i++) groups[i] = new List<FLPieceDefinition>();
            string[] tokens = Tokens(_search);
            var weak = new List<FLPieceDefinition>[groups.Length];
            for (int i = 0; i < weak.Length; i++) weak[i] = new List<FLPieceDefinition>();
            foreach (var d in lib.pieces)
            {
                if (!d || !d.showInPalette) continue;
                int g = FLGlossary.PaletteGroupOf(d.category);
                if (g < 0) continue;
                int m = Match(d, g, tokens);
                if (m == 2) groups[g].Add(d);
                else if (m == 1) weak[g].Add(d);
            }
            for (int i = 0; i < groups.Length; i++) groups[i].AddRange(weak[i]);   // name matches first
            return groups;
        }

        /// <summary>0 = no match, 1 = matches the hint / group words only, 2 = every token in the name.</summary>
        static int Match(FLPieceDefinition d, int group, string[] tokens)
        {
            if (tokens.Length == 0) return 2;
            string name = Fold(FLGlossary.PieceName(d) + " " + d.displayName);
            string more = name + " " + Fold(FLGlossary.PaletteGroups[group].title + " " + FLGlossary.CategoryWord(d.category) + " " +
                                            Alias(d.category) + " " + FLGlossary.PieceHint(d.id) + " " + d.id);
            bool allName = true;
            foreach (var t in tokens)
            {
                if (!more.Contains(t)) return 0;
                if (!name.Contains(t)) allName = false;
            }
            return allName ? 2 : 1;
        }

        /// <summary>Old words GDs may still type (glossary "Replaces" column).</summary>
        static string Alias(FLPieceCategory c)
        {
            switch (c)
            {
                case FLPieceCategory.Source: return "nguồn bể";
                case FLPieceCategory.Hose: return "dây kéo";
                case FLPieceCategory.Character: return "người";
                case FLPieceCategory.Backdrop: return "tường phông";
                default: return "";
            }
        }

        static string[] Tokens(string s)
        {
            s = Fold(s ?? "");
            return s.Split(new[] { ' ', ',', ';', '.', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>Lower case without Vietnamese diacritics ("Ống mềm" -> "ong mem"), so "mem" finds "mềm".</summary>
        static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.ToLowerInvariant().Replace('đ', 'd');
            var n = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(n.Length);
            foreach (char c in n)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        // ================================================================== recent

        static void LoadRecent()
        {
            if (_recentLoaded) return;
            _recentLoaded = true;
            _recentIds.Clear();
            foreach (var id in EditorPrefs.GetString(PrefRecent, "").Split('|'))
                if (!string.IsNullOrEmpty(id) && !_recentIds.Contains(id)) _recentIds.Add(id);
        }

        static void PushRecent(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            LoadRecent();
            _recentIds.Remove(id);
            _recentIds.Insert(0, id);
            while (_recentIds.Count > RecentMax) _recentIds.RemoveAt(_recentIds.Count - 1);
            EditorPrefs.SetString(PrefRecent, string.Join("|", _recentIds));
        }

        /// <summary>Pieces placed from elsewhere (Scene context menu "Đặt mảnh gần đây", mode toolbar) join the row too.</summary>
        static void SyncRecent()
        {
            LoadRecent();
            var tool = FLLevelEditTool.RecentPieces;
            var head = tool.Count > 0 ? tool[0] : null;
            if (head && head != _lastToolHead) PushRecent(head.id);
            _lastToolHead = head;
        }

        // ================================================================== flash ("Chỉ cho tôi")

        void OnFlashRequested(string pieceId)
        {
            if (HostDestroyed) { OnDisable(); return; }
            var lib = FLLevelEditSession.Library;
            var def = lib ? lib.Get(pieceId) : null;
            if (!def) return;
            int g = FLGlossary.PaletteGroupOf(def.category);
            if (g >= 0) EditorPrefs.SetBool(PrefFold + g, true);
            if (!string.IsNullOrEmpty(_search) && Match(def, Mathf.Max(0, g), Tokens(_search)) == 0) _search = "";
            _flashId = def.id;
            _flashUntil = EditorApplication.timeSinceStartup + FlashSeconds;
            _scrollToId = def.id;
            StartTick();
            RepaintHost();
        }

        void ApplyPendingScroll()
        {
            if (_scrollToId == null || Event.current.type != EventType.Repaint) return;
            if (_cellRects.TryGetValue(_scrollToId, out var r))
            {
                _scroll.y = Mathf.Max(0f, r.y - 28f);
                _scrollToId = null;
                RepaintHost();
            }
        }

        void StartTick()
        {
            if (_ticking) return;
            _ticking = true;
            EditorApplication.update += Tick;
        }

        void StopTick()
        {
            if (!_ticking) return;
            _ticking = false;
            EditorApplication.update -= Tick;
        }

        void Tick()
        {
            RepaintHost();
            if (EditorApplication.timeSinceStartup >= _flashUntil && _scrollToId == null)
            {
                _flashId = null;
                StopTick();
                RepaintHost();
            }
        }
    }

    /// <summary>
    /// Palette icons from the 2D prefabs (Res/Prefabs/FlowLegend). AssetPreview of those prefabs is often blank or tiny, so the
    /// icon is a render of the piece's own renderers, framed to their bounds:
    ///   1. a baked PNG in Res/Sprites/FlowLegend/EditorIcons whose import tag matches the prefab's current dependency hash (menu below);
    ///   2. else a live render into a cached texture (queued, a few per editor tick, outside OnGUI);
    ///   3. while that is pending or when it fails: the largest sprite of the prefab, then def.icon, then AssetPreview;
    ///   4. pieces without any renderer (spawn points): the marker shape (FLEditorColors.Marker).
    /// Renders twice (black and white background) to recover true alpha whatever the shaders' blend modes are.
    /// </summary>
    public static class FLPaletteIcons
    {
        public const string IconsDir = FLPaths.EditorIconsFL;
        const string BakeTag = "fl2d-icon:";
        const int LiveSize = 192, BakeSize = 256, PerTick = 2;
        const string BakeMenu = "FlowLegend/Level Editor/Nâng cao/Tạo lại ảnh bảng mảnh (lập trình)";

        sealed class Entry
        {
            public Texture2D tex;          // baked asset or live render
            public bool owned;             // live render: destroy on clear
            public bool done;              // live render attempted
            public bool stale;             // project changed: re-check the hash on next use
            public string hash;
            public Sprite sprite; public bool spriteDone;
        }

        static readonly Dictionary<FLPieceDefinition, Entry> _cache = new Dictionary<FLPieceDefinition, Entry>();
        static readonly List<FLPieceDefinition> _queue = new List<FLPieceDefinition>();
        static bool _pumpHooked;

        /// <summary>Raised after new icons are ready (palette repaints).</summary>
        public static event Action Updated;

        static FLPaletteIcons()
        {
            EditorApplication.projectChanged += MarkStale;
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
        }

        static void MarkStale() { foreach (var kv in _cache) kv.Value.stale = true; }

        public static void Clear()
        {
            foreach (var kv in _cache)
                if (kv.Value.owned && kv.Value.tex) Object.DestroyImmediate(kv.Value.tex);
            _cache.Clear();
            _queue.Clear();
        }

        static string Hash(FLPieceDefinition def)
        {
            if (!def || !def.prefab2D) return "";
            return AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(def.prefab2D)).ToString();
        }

        public static string IconPath(FLPieceDefinition def) => IconsDir + "/" + def.id + ".png";

        static Entry Get(FLPieceDefinition def)
        {
            if (_cache.TryGetValue(def, out var e))
            {
                if (!e.stale) return e;
                e.stale = false;
                if (Hash(def) == e.hash) return e;
                if (e.owned && e.tex) Object.DestroyImmediate(e.tex);
                _cache.Remove(def);
            }
            e = new Entry { hash = Hash(def) };
            var imp = AssetImporter.GetAtPath(IconPath(def));
            if (imp && imp.userData == BakeTag + e.hash)
            {
                e.tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath(def));
                e.done = e.tex;
            }
            _cache[def] = e;
            return e;
        }

        /// <summary>Draws the icon of <paramref name="def"/> fitted into <paramref name="r"/> (Repaint only).</summary>
        public static void Draw(Rect r, FLPieceDefinition def)
        {
            if (!def || Event.current.type != EventType.Repaint) return;
            if (!FLLevelEditorUtil.HasVisual(def))
            {
                float s = Mathf.Min(r.width, r.height) * 0.6f;
                FLEditorColors.DrawSwatch(new Rect(r.center.x - s * 0.5f, r.center.y - s * 0.5f, s, s), FLShape.Marker, FLEditorColors.Marker);
                return;
            }
            var e = Get(def);
            if (e.tex) { GUI.DrawTexture(r, e.tex, ScaleMode.ScaleToFit, true); return; }
            if (!e.done) Enqueue(def);
            if (DrawMainSprite(r, def, e)) return;
            if (def.icon) { GUI.DrawTexture(r, def.icon, ScaleMode.ScaleToFit, true); return; }
            var prev = def.prefab2D ? (AssetPreview.GetAssetPreview(def.prefab2D) ?? AssetPreview.GetMiniThumbnail(def.prefab2D)) : null;
            if (prev) GUI.DrawTexture(r, prev, ScaleMode.ScaleToFit, true);
            else GUI.Label(r, FLGlossary.PieceName(def), EditorStyles.centeredGreyMiniLabel);
        }

        static bool DrawMainSprite(Rect r, FLPieceDefinition def, Entry e)
        {
            if (!e.spriteDone)
            {
                e.spriteDone = true;
                float best = 0f;
                if (def.prefab2D)
                    foreach (var sr in def.prefab2D.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        if (!sr || !sr.enabled || !sr.sprite || !sr.gameObject.activeInHierarchy) continue;
                        var sz = sr.sprite.bounds.size;
                        var sc = sr.transform.lossyScale;
                        float area = Mathf.Abs(sz.x * sc.x * sz.y * sc.y);
                        if (area > best) { best = area; e.sprite = sr.sprite; }
                    }
            }
            var sp = e.sprite;
            if (!sp || !sp.texture) return false;
            Rect tr;
            try { tr = sp.textureRect; } catch { tr = sp.rect; }
            var tex = sp.texture;
            var uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            float aspect = tr.width / Mathf.Max(1f, tr.height);
            Rect fit = r;
            if (aspect > r.width / r.height) { fit.height = r.width / aspect; fit.y += (r.height - fit.height) * 0.5f; }
            else { fit.width = r.height * aspect; fit.x += (r.width - fit.width) * 0.5f; }
            GUI.DrawTextureWithTexCoords(fit, tex, uv, true);
            return true;
        }

        static void Enqueue(FLPieceDefinition def)
        {
            if (_queue.Contains(def)) return;
            _queue.Add(def);
            if (!_pumpHooked) { _pumpHooked = true; EditorApplication.update += Pump; }
        }

        static void Pump()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            int n = 0;
            while (_queue.Count > 0 && n < PerTick)
            {
                var def = _queue[0];
                _queue.RemoveAt(0);
                if (!def) continue;
                var e = Get(def);
                if (e.done) continue;
                e.done = true;
                e.tex = FLLevelEditorUtil.Quiet(() => Render(def, LiveSize), null);
                e.owned = e.tex;
                n++;
            }
            if (n > 0) Updated?.Invoke();
            if (_queue.Count == 0) { _pumpHooked = false; EditorApplication.update -= Pump; }
        }

        // ------------------------------------------------------------------ rendering

        /// <summary>Renders the 2D prefab of <paramref name="def"/> (edit view copy: gameplay stripped, painter's order) into a
        /// square texture with true alpha, framed to its renderers. Null when it has no renderer or the result is blank.</summary>
        public static Texture2D Render(FLPieceDefinition def, int size)
        {
            if (!def || !def.prefab2D || !FLLevelEditorUtil.HasVisual(def)) return null;
            var scene = EditorSceneManager.NewPreviewScene();
            var prevActive = RenderTexture.active;
            try
            {
                var root = new GameObject("IconRoot");
                SceneManager.MoveGameObjectToScene(root, scene);
                var view = FLLevelEditorUtil.InstantiateView(def, root.transform);
                if (!view) return null;
                FLLevelEditorUtil.SortViews(root.transform);

                bool any = false;
                var b = new Bounds();
                foreach (var rd in root.GetComponentsInChildren<Renderer>(false))
                {
                    if (!rd.enabled || rd is ParticleSystemRenderer || rd is SpriteMask || rd is TrailRenderer) continue;
                    if (rd is SpriteRenderer sr && !sr.sprite) continue;
                    var rb = rd.bounds;
                    if (rb.size.x <= 0f && rb.size.y <= 0f) continue;
                    if (!any) { b = rb; any = true; } else b.Encapsulate(rb);
                }
                if (!any) return null;

                // same light as the edit scene / FL2DLevelBuilder (character hat / hair materials are lit)
                var lgo = new GameObject("IconLight");
                SceneManager.MoveGameObjectToScene(lgo, scene);
                lgo.transform.rotation = new Quaternion(0.2199739f, 0.2907716f, -0.2787007f, 0.8884759f);
                var light = lgo.AddComponent<Light>();
                light.type = LightType.Directional; light.color = Color.white; light.intensity = 1f; light.shadows = LightShadows.None;

                var cgo = new GameObject("IconCamera");
                SceneManager.MoveGameObjectToScene(cgo, scene);
                var cam = cgo.AddComponent<Camera>();
                cam.enabled = false;
                cam.scene = scene;
                cam.cameraType = CameraType.Preview;
                cam.orthographic = true;
                cam.aspect = 1f;
                cam.orthographicSize = Mathf.Max(0.01f, Mathf.Max(b.extents.x, b.extents.y) * 1.06f);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.allowHDR = false;
                cam.allowMSAA = true;
                cgo.transform.SetPositionAndRotation(new Vector3(b.center.x, b.center.y, b.min.z - 10f), Quaternion.identity);
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = b.size.z + 20f;

                var onBlack = Shoot(cam, size, Color.black);
                var onWhite = Shoot(cam, size, Color.white);
                var px = new Color[onBlack.Length];
                int solid = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    Color k = onBlack[i], w = onWhite[i];
                    float a = 1f - ((w.r - k.r) + (w.g - k.g) + (w.b - k.b)) / 3f;
                    a = Mathf.Clamp01(a);
                    if (a > 0.1f) solid++;
                    px[i] = a > 0.004f ? new Color(Mathf.Clamp01(k.r / a), Mathf.Clamp01(k.g / a), Mathf.Clamp01(k.b / a), a) : Color.clear;
                }
                if (solid < size * size * 0.002f) return null;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Icon_" + def.id, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels(px);
                tex.Apply(false, false);
                return tex;
            }
            finally
            {
                RenderTexture.active = prevActive;
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        static Color[] Shoot(Camera cam, int size, Color background)
        {
            var msaa = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            var flat = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
            try
            {
                cam.backgroundColor = background;
                cam.targetTexture = msaa;
                cam.Render();
                cam.targetTexture = null;
                Graphics.Blit(msaa, flat);   // resolve MSAA
                RenderTexture.active = flat;
                var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
                t.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                t.Apply(false, false);
                var px = t.GetPixels();
                Object.DestroyImmediate(t);
                return px;
            }
            finally
            {
                RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(msaa);
                RenderTexture.ReleaseTemporary(flat);
            }
        }

        // ------------------------------------------------------------------ bake menu (programmer tool, runs on demand)

        /// <summary>Writes Res/Sprites/FlowLegend/EditorIcons/&lt;id&gt;.png for every piece with a visible 2D prefab, tagged with the prefab's
        /// dependency hash (the palette then uses the PNG until the prefab changes). Existing PNGs keep their GUID, so
        /// FLPieceDefinition.icon references stay valid. Piece definitions are not modified.</summary>
        [MenuItem(BakeMenu, false, 140)]
        public static void BakeIcons()
        {
            var lib = FLLevelEditorUtil.LoadLibrary();
            if (!lib) { Debug.LogWarning("[LevelEditor] " + FLGlossary.NoLibrary); return; }
            Directory.CreateDirectory(IconsDir);
            var written = new List<(string path, string hash)>();
            var log = new StringBuilder();
            try
            {
                for (int i = 0; i < lib.pieces.Count; i++)
                {
                    var def = lib.pieces[i];
                    if (!def) continue;
                    EditorUtility.DisplayProgressBar("Ảnh bảng mảnh", def.id, (float)i / Mathf.Max(1, lib.pieces.Count));
                    if (!def.prefab2D || !FLLevelEditorUtil.HasVisual(def)) { log.AppendLine($"  skip {def.id}: no visible 2D prefab"); continue; }
                    Texture2D tex = null;
                    try { tex = Render(def, BakeSize); }
                    catch (Exception ex) { log.AppendLine($"  FAIL {def.id}: {ex.Message}"); }
                    if (!tex) { log.AppendLine($"  skip {def.id}: render blank (kept existing file)"); continue; }
                    string path = IconPath(def);
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    written.Add((path, Hash(def)));
                    string iconPath = def.icon ? AssetDatabase.GetAssetPath(def.icon) : "";
                    if (iconPath != path) log.AppendLine($"  note {def.id}: definition icon points to '{iconPath}', not {path} (definition left unchanged)");
                }
            }
            finally { EditorUtility.ClearProgressBar(); }

            AssetDatabase.Refresh();
            foreach (var (path, hash) in written)
            {
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.isReadable = false;
                ti.userData = BakeTag + hash;
                ti.SaveAndReimport();
            }
            Clear();
            Updated?.Invoke();
            Debug.Log($"[LevelEditor] Palette icons: {written.Count} PNG written to {IconsDir}\n{log}");
        }
    }
}
