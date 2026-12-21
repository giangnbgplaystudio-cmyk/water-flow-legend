using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// State icon of whole levels (✓ ▲ ✕ ○) for the level dropdown and "Quản lý level". The open level is read from
    /// FLLevelEditSession.SegmentState (B9); other levels are validated lazily, one tầng per editor tick (window Update).
    /// Owner: S1.
    /// </summary>
    public static class FLLevelStateCache
    {
        static readonly Dictionary<FLLevelData, FLSegState[]> _states = new Dictionary<FLLevelData, FLSegState[]>();
        static readonly List<(FLLevelData level, int seg)> _queue = new List<(FLLevelData, int)>();

        /// <summary>Raised when a lazily computed state arrives (repaint the dropdown / manager rows).</summary>
        public static event Action Changed;

        public static FLSegState Of(FLLevelData l)
        {
            if (!l || l.segments.Count == 0) return FLSegState.Unknown;
            var arr = new FLSegState[l.segments.Count];
            if (l == FLLevelEditSession.Level)
                for (int i = 0; i < arr.Length; i++) arr[i] = FLLevelEditSession.SegmentState(i);
            else
            {
                if (!_states.TryGetValue(l, out var cached) || cached.Length != l.segments.Count)
                {
                    cached = new FLSegState[l.segments.Count];
                    _states[l] = cached;
                    for (int i = 0; i < cached.Length; i++) if (!_queue.Contains((l, i))) _queue.Add((l, i));
                }
                arr = cached;
            }
            return Aggregate(arr);
        }

        /// <summary>Error beats everything; an unchecked tầng hides a "✓" / "▲" that is not certain yet.</summary>
        public static FLSegState Aggregate(IList<FLSegState> states)
        {
            bool unknown = false, warn = false;
            foreach (var s in states)
            {
                if (s == FLSegState.Error) return FLSegState.Error;
                if (s == FLSegState.Unknown) unknown = true;
                if (s == FLSegState.Warn) warn = true;
            }
            return unknown ? FLSegState.Unknown : warn ? FLSegState.Warn : FLSegState.Ok;
        }

        public static void Set(FLLevelData l, int seg, FLSegState s)
        {
            if (!l || seg < 0 || seg >= l.segments.Count) return;
            if (!_states.TryGetValue(l, out var arr) || arr.Length != l.segments.Count) { arr = new FLSegState[l.segments.Count]; _states[l] = arr; }
            arr[seg] = s;
            _queue.Remove((l, seg));
            Changed?.Invoke();
        }

        public static void Invalidate(FLLevelData l)
        {
            if (!l) return;
            _states.Remove(l);
            _queue.RemoveAll(q => q.level == l);
        }

        /// <summary>One validation per call (window Update). Skipped while the GD drags, plays or compiles.</summary>
        static double _nextTick;

        public static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < _nextTick) return;
            _nextTick = now + 0.15;   // background work: keep the editor responsive
            if (_queue.Count == 0 || FLLevelEditSession.Interacting || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            var (l, i) = _queue[0];
            _queue.RemoveAt(0);
            if (!l || i < 0 || i >= l.segments.Count || l == FLLevelEditSession.Level) return;
            if (!_states.TryGetValue(l, out var arr) || arr.Length != l.segments.Count) return;
            arr[i] = FLLevelEditorUtil.Quiet(() => FLLevelEditSession.StateOf(FLLevelValidator.ValidateSegment(l, i, new FLValidationOptions())), FLSegState.Unknown);
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// "Quản lý level" (UX spec §4.6): the list of levels (reorder by drag ≡ or ▲▼), create / duplicate / delete with safe
    /// dialogs, the open level's info fields, "Kiểm tra cả level", and the inline "Tạo level mới" card. Replaces the middle
    /// area of the window until closed (✕ Đóng / Esc). Replaces the old left-column FLLevelListPanel. Owner: S1.
    /// </summary>
    public class FLLevelManagerPanel
    {
        enum StartFrom { Starter = 0, Empty = 1, Copy = 2 }

        readonly List<FLLevelData> _view = new List<FLLevelData>();
        ReorderableList _rl;
        FLLevelEditorWindow _w;
        Vector2 _scroll;
        bool _techFold;
        List<FLValidationReport> _check;
        FLLevelData _checkFor;

        // new level card
        string _newName = "";
        StartFrom _from = StartFrom.Starter;
        int _copyIndex;

        public bool IsOpen { get; private set; }
        public bool Creating { get; private set; }

        bool _createFromList;   // "Huỷ" in the create card goes back to the list (true) or closes the panel (false)

        /// <summary>From outside (level dropdown, welcome card): <paramref name="create"/> = straight to the "Tạo level mới" card.</summary>
        public void Open(bool create)
        {
            IsOpen = true;
            Creating = create;
            _createFromList = false;
            if (create) ResetCreateCard();
        }

        void OpenCreateFromList()
        {
            Creating = true;
            _createFromList = true;
            ResetCreateCard();
        }

        public void Close() { IsOpen = false; Creating = false; }

        void ResetCreateCard()
        {
            var list = FLLevelEditorUtil.LoadList(false);
            _newName = "Level " + ((list ? list.levels.Count : 0) + 1);
            _from = StartFrom.Starter;
            _copyIndex = 0;
        }

        // =================================================================== shared file ops (top bar, banner, welcome card)

        /// <summary>File name the next CreateLevel / DuplicateLevel will write (same rule as FLLevelAssets.NextLevelPath).</summary>
        public static string PredictFileName(int fromNumber)
        {
            var list = FLLevelEditorUtil.LoadList(false);
            int count = list ? list.levels.Count : 0;
            string f = FLLevelAssets.PredictFileName(fromNumber);
            return fromNumber <= count ? f + " (các level sau lùi 1 số)" : f;
        }

        static string FileName(FLLevelData l) => FLLevelAssets.FileName(l);

        static string DisplayName(FLLevelData l) => !l ? "" : string.IsNullOrEmpty(l.displayName) ? l.name : l.displayName;

        static int PieceCount(FLLevelData l)
        {
            int n = 0;
            if (l) foreach (var s in l.segments) if (s != null) n += s.pieces.Count;
            return n;
        }

        /// <summary>"Tạo bản sao để sửa" (template banner) and "Nhân bản": dialog with the file name, copy, open, toast.</summary>
        public static FLLevelData DuplicateAndOpen(FLLevelEditorWindow w, FLLevelData src)
        {
            if (!src) return null;
            var list = FLLevelEditorUtil.LoadList(true);
            if (!list) return null;
            int at = list.levels.IndexOf(src);
            at = at < 0 ? list.levels.Count : at + 1;
            string file = PredictFileName(at + 1);
            if (!EditorUtility.DisplayDialog("Tạo bản sao level",
                    $"Tạo bản sao của \"{FLFriendlyNames.Level(src)}\"?\n\nFile mới: {file}\nBản sao không lấy lại bằng Ctrl+Z được: muốn bỏ thì dùng nút Xoá trong Quản lý level.",
                    "Tạo bản sao", "Huỷ")) return null;
            if (FLLevelEditSession.Level == src && FLLevelEditSession.IsDirty) FLLevelEditSession.Save();
            var copy = FLLevelEditorUtil.Try(() => FLLevelAssets.DuplicateLevel(list, src), "Tạo bản sao level", null);
            if (!copy) return null;
            FLLevelStateCache.Invalidate(copy);
            w.SelectLevel(copy);
            FLLevelEditorUtil.Toast("Đã tạo bản sao: " + FLFriendlyNames.Level(copy) + " (" + FileName(copy) + ")");
            return copy;
        }

        /// <summary>Delete with a dialog whose default (Enter) button is Huỷ. Only the explicit "Xoá level" button deletes.</summary>
        public static bool DeleteWithDialog(FLLevelEditorWindow w, FLLevelData l)
        {
            if (!l) return false;
            if (FLLevelEditSession.IsTemplate(l)) { FLLevelEditorUtil.Toast("Level mẫu không xoá được ở đây."); return false; }
            var list = FLLevelEditorUtil.LoadList(false);
            string msg = $"Xoá level \"{l.levelNumber} · {DisplayName(l)}\" ({l.segments.Count} tầng, {PieceCount(l)} mảnh)?\n\n" +
                         "Các level sau sẽ lên 1 số (file được đánh lại tên). Ctrl+Z KHÔNG lấy lại được;\n" +
                         $"nội dung cũ của {FileName(l)} được chép vào {FLLevelStore.BackupDir}.";
            // ok (Enter) = Huỷ; the cancel button is hidden (Esc / close also return 1); only alt (2) deletes
            int r = EditorUtility.DisplayDialogComplex("Xoá level", msg, "Huỷ (mặc định)", "", "Xoá level");
            if (r != 2) return false;
            int idx = list ? list.levels.IndexOf(l) : -1;
            string label = FLFriendlyNames.Level(l);
            if (!FLLevelEditorUtil.Try(() => FLLevelAssets.DeleteLevel(list, l), "Xoá level")) return false;
            FLLevelStateCache.Invalidate(l);   // FLLevelAssets.DeleteLevel closes the session when l was open
            FLLevelData next = list && list.levels.Count > 0 ? list.levels[Mathf.Clamp(idx, 0, list.levels.Count - 1)] : null;
            if (next) w.SelectLevel(next); else w.SelectLevel(null);
            FLLevelEditorUtil.Toast("Đã xoá " + label + ". Bản cũ nằm trong " + FLLevelStore.BackupDir + ".");
            return true;
        }

        // =================================================================== GUI

        public void OnGUI(FLLevelEditorWindow w, Rect area)
        {
            _w = w;
            GUILayout.BeginArea(area);
            try
            {
                _scroll = EditorGUILayout.BeginScrollView(_scroll);
                if (Creating) DrawCreateCard();
                else DrawManager();
                EditorGUILayout.EndScrollView();
            }
            finally { GUILayout.EndArea(); }
        }

        void Header(string title)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(title, FLEditorColors.Title);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent(FLEditorColors.GlyphError + " Đóng", "Đóng (Esc)"), GUILayout.Width(70))) Close();
            }
        }

        // ------------------------------------------------------------------ list

        void DrawManager()
        {
            Header("QUẢN LÝ LEVEL");
            var list = FLLevelEditorUtil.LoadList(false);
            if (!list || list.levels.Count == 0)
            {
                GUILayout.Label("Chưa có level nào.", FLEditorColors.Hint);
                if (GUILayout.Button("+ Tạo level mới...", GUILayout.Height(24), GUILayout.Width(160))) OpenCreateFromList();
                return;
            }
            GUILayout.Label("Kéo ≡ để đổi thứ tự (hoặc bấm ▲ ▼). Số level tự đánh lại.", FLEditorColors.Hint);
            if (Event.current.type == EventType.Layout) FLLevelAssets.FixNumbers(list);
            _view.Clear();
            _view.AddRange(list.levels);
            if (_rl == null)
            {
                _rl = new ReorderableList(_view, typeof(FLLevelData), true, false, false, false) { elementHeight = 22f };
                _rl.drawElementCallback = DrawRow;
                _rl.onSelectCallback = rl =>
                {
                    if (rl.index >= 0 && rl.index < _view.Count && _view[rl.index] && _view[rl.index] != _w.CurrentLevel) _w.SelectLevel(_view[rl.index]);
                };
                _rl.onReorderCallbackWithDetails = (rl, from, to) =>
                {
                    var l2 = FLLevelEditorUtil.LoadList(false);
                    if (FLLevelEditorUtil.Try(() => FLLevelAssets.MoveLevel(l2, from, to), "Đổi thứ tự level"))
                        FLLevelEditorUtil.Toast("Đã đổi thứ tự level · " + FLGlossary.UndoHint);
                };
            }
            _rl.list = _view;
            _rl.index = _view.IndexOf(_w.CurrentLevel);
            _rl.DoLayoutList();

            var cur = _w.CurrentLevel;
            bool template = FLLevelEditSession.IsTemplate(cur);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("+ Tạo level mới...", EditorStyles.miniButtonLeft)) OpenCreateFromList();
                using (new EditorGUI.DisabledScope(!cur))
                {
                    if (GUILayout.Button(new GUIContent("Nhân bản", "Tạo một level mới giống hệt level đang chọn (file mới)"), EditorStyles.miniButtonMid))
                    {
                        var c = cur;
                        FLLevelEditorUtil.Defer(() => DuplicateAndOpen(_w, c));
                    }
                }
                using (new EditorGUI.DisabledScope(!cur || template))
                {
                    var tip = template ? "Level mẫu không xoá được ở đây" : "Xoá file level, các level sau lên 1 số (Ctrl+Z không lấy lại được)";
                    if (GUILayout.Button(new GUIContent("Xoá...", tip), EditorStyles.miniButtonRight))
                    {
                        var c = cur;
                        FLLevelEditorUtil.Defer(() => DeleteWithDialog(_w, c));
                    }
                }
                GUILayout.FlexibleSpace();
            }
            if (template) GUILayout.Label("Level mẫu không xoá được ở đây.", FLEditorColors.Hint);

            if (cur) DrawSelected(cur);
        }

        void DrawRow(Rect r, int i, bool active, bool focused)
        {
            if (i < 0 || i >= _view.Count) return;
            var l = _view[i];
            if (!l) { EditorGUI.LabelField(r, "(level đã mất)"); return; }
            r.y += 2; r.height = 18;
            var style = l == _w.CurrentLevel ? EditorStyles.boldLabel : EditorStyles.label;
            float right = r.xMax;
            var down = new Rect(right - 24, r.y, 24, r.height); right -= 26;
            var up = new Rect(right - 24, r.y, 24, r.height); right -= 30;
            var st = FLLevelStateCache.Of(l);
            var glyph = new Rect(right - 20, r.y, 20, r.height); right -= 24;
            var count = new Rect(right - 60, r.y, 60, r.height); right -= 64;
            var num = new Rect(r.x, r.y, 26, r.height);
            var name = new Rect(r.x + 28, r.y, Mathf.Max(20, right - r.x - 28), r.height);
            EditorGUI.LabelField(num, l.levelNumber.ToString(), style);
            EditorGUI.LabelField(name, new GUIContent(DisplayName(l) + (FLLevelEditSession.IsTemplate(l) ? " " + FLEditorColors.GlyphLock : ""),
                                                      FileName(l)), style);
            EditorGUI.LabelField(count, l.segments.Count + " tầng", EditorStyles.miniLabel);
            FLEditorColors.DrawGlyph(glyph, FLEditorColors.Glyph(st), FLEditorColors.SegState(st));
            GUI.Label(glyph, new GUIContent("", FLGlossary.SegStateLabel(st)));
            using (new EditorGUI.DisabledScope(i == 0))
                if (GUI.Button(up, new GUIContent("▲", "Lên trên"), EditorStyles.miniButtonLeft)) Move(i, i - 1);
            using (new EditorGUI.DisabledScope(i >= _view.Count - 1))
                if (GUI.Button(down, new GUIContent("▼", "Xuống dưới"), EditorStyles.miniButtonRight)) Move(i, i + 1);
        }

        void Move(int from, int to)
        {
            var list = FLLevelEditorUtil.LoadList(false);
            if (FLLevelEditorUtil.Try(() => FLLevelAssets.MoveLevel(list, from, to), "Đổi thứ tự level"))
                FLLevelEditorUtil.Toast("Đã đổi thứ tự level · " + FLGlossary.UndoHint);
        }

        // ------------------------------------------------------------------ selected level

        void DrawSelected(FLLevelData level)
        {
            GUILayout.Space(8);
            GUILayout.Box(GUIContent.none, GUILayout.ExpandWidth(true), GUILayout.Height(1));   // divider (no colour meaning)
            GUILayout.Space(4);
            GUILayout.Label("LEVEL ĐANG CHỌN: " + level.levelNumber + " · " + DisplayName(level) +
                            (FLLevelEditSession.IsTemplate(level) ? " " + FLEditorColors.GlyphLock : ""), FLEditorColors.Title);

            bool locked = FLLevelEditSession.IsLockedLevel(level);
            if (locked) GUILayout.Label(FLGlossary.LockedShort + ": bấm \"" + FLGlossary.MakeCopy + "\" ở thanh trên để sửa bản sao.", FLEditorColors.Hint);
            using (new EditorGUI.DisabledScope(locked))
            {
                float lw = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 170;
                EditorGUI.BeginChangeCheck();
                string dn = EditorGUILayout.DelayedTextField("Tên level", level.displayName);
                float delay;
                using (new GUILayout.HorizontalScope())
                {
                    delay = EditorGUILayout.FloatField(new GUIContent("Thời gian chờ chuyển tầng", "Sau khi thắng một tầng, chờ bao lâu rồi camera chuyển sang tầng sau"), level.nextSegmentDelay);
                    GUILayout.Label("giây", GUILayout.Width(32));
                }
                EditorGUILayout.LabelField("Ghi chú cho team");
                string notes = EditorGUILayout.TextArea(level.designerNotes, GUILayout.MinHeight(36));
                string obj = level.levelObjectName;
                _techFold = EditorGUILayout.Foldout(_techFold, "Kỹ thuật (lập trình)", true);
                if (_techFold)
                {
                    EditorGUI.indentLevel++;
                    obj = EditorGUILayout.DelayedTextField(new GUIContent("Tên object level", "Tên GameObject của level trong scene (bản gốc: Level_1)"), level.levelObjectName);
                    EditorGUILayout.LabelField("File", FileName(level));
                    EditorGUI.indentLevel--;
                }
                if (EditorGUI.EndChangeCheck())
                    FLLevelEditSession.MutateLevel(level, "Sửa thông tin level", l =>
                    {
                        l.displayName = dn; l.nextSegmentDelay = Mathf.Max(0f, delay); l.levelObjectName = obj; l.designerNotes = notes;
                    });
                EditorGUIUtility.labelWidth = lw;
            }

            GUILayout.Space(6);
            if (GUILayout.Button(new GUIContent("Kiểm tra cả level", "Kiểm tra mọi tầng của level này"), GUILayout.Height(22), GUILayout.Width(150)))
            {
                _check = FLLevelEditorUtil.Try(() => FLLevelValidator.ValidateLevel(level), "Kiểm tra cả level", null);
                _checkFor = level;
                if (_check != null)
                    foreach (var r in _check)
                        if (r != null && r.segmentIndex >= 0) FLLevelStateCache.Set(level, r.segmentIndex, FLLevelEditSession.StateOf(r));
            }
            if (_check != null && _checkFor == level) DrawCheck(level);
        }

        void DrawCheck(FLLevelData level)
        {
            foreach (var r in _check)
            {
                if (r == null) continue;
                if (r.segmentIndex < 0 || r.segmentIndex >= level.segments.Count)
                {
                    foreach (var m in r.messages)
                    {
                        string t = FLLevelEditorUtil.Quiet(() => FLMessageCatalog.Title(null, m), null);
                        GUILayout.Label(FLEditorColors.Glyph(m.severity) + " " + (string.IsNullOrEmpty(t) ? FLGlossary.Bucket(m.severity) : t), FLEditorColors.StepRow);
                    }
                    continue;
                }
                var seg = level.segments[r.segmentIndex];
                int e = r.Count(FLSeverity.Error), wn = r.Count(FLSeverity.Warning);
                var st = FLLevelEditSession.StateOf(r);
                string state = e > 0 ? $"{FLEditorColors.GlyphError} {e} {FLGlossary.PhaiSua.ToLower()}"
                             : wn > 0 ? $"{FLEditorColors.GlyphWarn} {wn} {FLGlossary.NenSua.ToLower()}"
                             : FLEditorColors.GlyphOk;
                string solve = e == 0 ? FLLevelValidator.SolutionSummary(r) : "";   // B12: the one solution count
                if (solve.Length > 0) state += " · " + solve;
                using (new GUILayout.HorizontalScope())
                {
                    var c = GUI.contentColor;
                    GUI.contentColor = FLEditorColors.SegState(st);
                    GUILayout.Label(FLFriendlyNames.Tang(r.segmentIndex) + (seg != null && !string.IsNullOrEmpty(seg.name) ? " · " + seg.name : "") + ":  " + state, FLEditorColors.StepRow);
                    GUI.contentColor = c;
                    GUILayout.FlexibleSpace();
                    int si = r.segmentIndex;
                    if (GUILayout.Button("Mở", EditorStyles.miniButton, GUILayout.Width(44))) { _w.SelectSegment(si, true); Close(); }
                }
            }
        }

        // ------------------------------------------------------------------ "Tạo level mới" card

        void DrawCreateCard()
        {
            var list = FLLevelEditorUtil.LoadList(false);
            var levels = new List<FLLevelData>();
            if (list) foreach (var l in list.levels) if (l) levels.Add(l);

            using (new GUILayout.VerticalScope(FLEditorColors.Card))
            {
                GUILayout.Label("TẠO LEVEL MỚI", FLEditorColors.Title);
                GUILayout.Space(4);
                float lw = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 80;
                _newName = EditorGUILayout.TextField("Tên level", _newName);
                EditorGUIUtility.labelWidth = lw;
                GUILayout.Space(4);
                GUILayout.Label("Bắt đầu từ:");
                if (GUILayout.Toggle(_from == StartFrom.Starter, "Có sẵn bồn nước, sàn, phòng tắm, vòi sen, nhân vật", EditorStyles.radioButton)) _from = StartFrom.Starter;
                GUILayout.Label("      (khuyên dùng: chỉ cần xếp ống)", FLEditorColors.Hint);
                if (GUILayout.Toggle(_from == StartFrom.Empty, "Trống hoàn toàn", EditorStyles.radioButton)) _from = StartFrom.Empty;
                using (new EditorGUI.DisabledScope(levels.Count == 0))
                using (new GUILayout.HorizontalScope())
                {
                    if (GUILayout.Toggle(_from == StartFrom.Copy, "Chép từ level có sẵn", EditorStyles.radioButton, GUILayout.Width(150))) _from = StartFrom.Copy;
                    var labels = new string[levels.Count];
                    for (int i = 0; i < levels.Count; i++) labels[i] = FLFriendlyNames.LevelShort(levels[i]).Replace('/', '-');
                    _copyIndex = Mathf.Clamp(_copyIndex, 0, Mathf.Max(0, levels.Count - 1));
                    int ni = EditorGUILayout.Popup(_copyIndex, labels);
                    if (ni != _copyIndex) { _copyIndex = ni; _from = StartFrom.Copy; }
                }
                GUILayout.Space(4);
                string file;
                if (_from == StartFrom.Copy && levels.Count > 0)
                {
                    int at = list.levels.IndexOf(levels[_copyIndex]);
                    file = PredictFileName((at < 0 ? list.levels.Count : at + 1) + 1);
                }
                else file = PredictFileName((list ? list.levels.Count : 0) + 1);
                GUILayout.Label($"File sẽ tạo: {file} (xoá bằng nút Xoá, không Ctrl+Z)", FLEditorColors.Hint);
                GUILayout.Space(6);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Huỷ", GUILayout.Width(80), GUILayout.Height(24))) { if (_createFromList) Creating = false; else Close(); }
                    using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_newName) || (_from == StartFrom.Copy && levels.Count == 0)))
                        if (GUILayout.Button("Tạo level", FLEditorColors.BigButton, GUILayout.Width(120)))
                        {
                            string name = _newName.Trim();
                            var mode = _from;
                            var src = mode == StartFrom.Copy && levels.Count > 0 ? levels[_copyIndex] : null;
                            FLLevelEditorUtil.Defer(() => Create(name, mode, src));
                        }
                }
            }
        }

        void Create(string name, StartFrom mode, FLLevelData src)
        {
            var list = FLLevelEditorUtil.LoadList(true);   // the list asset is created silently on the first level (§4.11)
            if (!list) return;
            if (FLLevelEditSession.IsDirty) FLLevelEditSession.Save();
            FLLevelData l;
            if (mode == StartFrom.Copy)
            {
                l = FLLevelEditorUtil.Try(() => FLLevelAssets.DuplicateLevel(list, src), "Tạo level", null);
                if (l)
                {
                    l.displayName = name;
                    l.isTemplate = false;
                    FLLevelAssets.SaveLevel(l);
                }
            }
            else
            {
                l = FLLevelEditorUtil.Try(() => FLLevelAssets.CreateLevel(list, name, mode == StartFrom.Starter), "Tạo level", null);
                if (l && l.segments.Count > 0 && l.segments[0] != null && l.segments[0].name == "Segment_1")
                {
                    l.segments[0].name = "Tầng 1";   // GD-facing default name (data name; unique within the level)
                    FLLevelAssets.SaveLevel(l);
                }
            }
            if (!l) return;
            Close();
            FLLevelStateCache.Invalidate(l);
            _w.SelectLevel(l);
            _w.OnLevelCreated(l, mode == StartFrom.Starter);
            FLLevelEditorUtil.Toast("Đã tạo " + FLFriendlyNames.Level(l));
        }
    }
}
