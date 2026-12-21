using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Left column: ordered level list (FLLevelList) and the segments of the selected level.</summary>
    public class FLLevelListPanel
    {
        readonly List<FLLevelData> _levelsView = new List<FLLevelData>();
        readonly List<FLSegmentData> _segsView = new List<FLSegmentData>();
        ReorderableList _levels, _segs;
        FLLevelList _list;
        FLLevelEditorWindow _w;
        Vector2 _scroll;
        bool _infoFold;

        public void OnGUI(FLLevelEditorWindow w)
        {
            _w = w;
            if (!_list) _list = FLLevelEditorUtil.LoadList(false);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            if (!_list)
            {
                EditorGUILayout.HelpBox("Chưa có danh sách level (Res/Levels/FLLevelList.asset).", MessageType.Info);
                if (GUILayout.Button("Tạo danh sách level")) _list = FLLevelEditorUtil.LoadList(true);
                if (GUILayout.Button("Import 3 đoạn gốc làm mẫu"))
                    FLLevelEditorUtil.Defer(() =>
                    {
                        if (!EditorApplication.ExecuteMenuItem("FlowLegend/Level Editor/2. Import Original Segments (P_1..P_3)"))
                            FLLevelEditorUtil.Notify("Import: " + FLLevelEditorUtil.NotReady);
                        _list = null;
                    });
                EditorGUILayout.EndScrollView();
                return;
            }
            DrawLevels();
            GUILayout.Space(6);
            var level = w.CurrentLevel;
            if (level)
            {
                DrawLevelInfo(level);
                GUILayout.Space(4);
                DrawSegments(level);
            }
            EditorGUILayout.EndScrollView();
        }

        // =================================================================== levels

        void DrawLevels()
        {
            // numbers follow the list order; repair after an undo of an older edit restored a stale number
            if (Event.current.type == EventType.Layout) FLLevelAssets.FixNumbers(_list);
            _levelsView.Clear();
            _levelsView.AddRange(_list.levels);
            if (_levels == null)
            {
                _levels = new ReorderableList(_levelsView, typeof(FLLevelData), true, true, false, false);
                _levels.drawHeaderCallback = r => EditorGUI.LabelField(r, $"Level ({_list.levels.Count})", EditorStyles.boldLabel);
                _levels.drawElementCallback = (r, i, active, focused) =>
                {
                    if (i >= _levelsView.Count) return;
                    var l = _levelsView[i];
                    string label = l ? $"{FLLevelEditorUtil.LevelLabel(l)}   ({l.segments.Count} đoạn)" : "(asset đã mất)";
                    EditorGUI.LabelField(r, label, l == _w.CurrentLevel ? EditorStyles.boldLabel : EditorStyles.label);
                };
                _levels.onSelectCallback = rl =>
                {
                    if (rl.index >= 0 && rl.index < _levelsView.Count && _levelsView[rl.index]) _w.SelectLevel(_levelsView[rl.index]);
                };
                _levels.onReorderCallbackWithDetails = (rl, from, to) =>
                    FLLevelEditorUtil.Try(() => FLLevelAssets.MoveLevel(_list, from, to), "Đổi thứ tự level");
            }
            _levels.index = _levelsView.IndexOf(_w.CurrentLevel);
            _levels.DoLayoutList();

            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("+ Mới", "Tạo level mới (tạo file mới, không Undo được: muốn bỏ thì bấm Xoá)"), EditorStyles.miniButtonLeft))
                {
                    var m = new GenericMenu();
                    m.AddItem(new GUIContent("Level trống"), false, () => CreateLevel(false));
                    m.AddItem(new GUIContent("Level có sẵn mảnh khởi đầu (nền, sàn, bồn, phòng tắm, nhân vật)"), false, () => CreateLevel(true));
                    m.ShowAsContext();
                }
                using (new EditorGUI.DisabledScope(!_w.CurrentLevel))
                {
                    if (GUILayout.Button(new GUIContent("Nhân bản", "Tạo bản sao level đang chọn (asset mới)"), EditorStyles.miniButtonMid))
                    {
                        var src = _w.CurrentLevel;
                        var copy = FLLevelEditorUtil.Try(() => FLLevelAssets.DuplicateLevel(_list, src), "Nhân bản level", null);
                        if (copy) _w.SelectLevel(copy);
                    }
                    if (GUILayout.Button(new GUIContent("Xoá", "Chuyển file level vào Thùng rác (không Undo được)"), EditorStyles.miniButtonRight))
                        DeleteLevel(_w.CurrentLevel);
                }
            }
        }

        void CreateLevel(bool starter)
        {
            string name = "Level " + (_list.levels.Count + 1);
            var l = FLLevelEditorUtil.Try(() => FLLevelAssets.CreateLevel(_list, name, starter), "Tạo level", null);
            if (!l) return;
            _w.SelectLevel(l);
            if (l.segments.Count > 0) _w.SelectSegment(0, true);
        }

        void DeleteLevel(FLLevelData l)
        {
            if (!l) return;
            if (!EditorUtility.DisplayDialog("Xoá level", $"Xoá \"{FLLevelEditorUtil.LevelLabel(l)}\"?\nFile level sẽ được chuyển vào Thùng rác của Windows.\nKhông Undo được (muốn lấy lại thì khôi phục file từ Thùng rác).", "Xoá", "Huỷ")) return;
            bool open = FLLevelEditSession.Level == l;
            int idx = _list.levels.IndexOf(l);
            if (!FLLevelEditorUtil.Try(() => FLLevelAssets.DeleteLevel(_list, l), "Xoá level")) return;
            if (open) FLLevelEditSession.Close();
            var next = _list.levels.Count > 0 ? _list.levels[Mathf.Clamp(idx, 0, _list.levels.Count - 1)] : null;
            _w.SelectLevel(next);
        }

        void DrawLevelInfo(FLLevelData level)
        {
            _infoFold = EditorGUILayout.Foldout(_infoFold, "Thông tin level", true);
            if (!_infoFold) return;
            EditorGUI.indentLevel++;
            EditorGUILayout.LabelField("Số thứ tự", level.levelNumber.ToString());
            EditorGUI.BeginChangeCheck();
            string dn = EditorGUILayout.DelayedTextField("Tên hiển thị", level.displayName);
            float delay = EditorGUILayout.FloatField(new GUIContent("Chờ sang đoạn (s)", "FLLevel.nextSegmentDelay"), level.nextSegmentDelay);
            string obj = EditorGUILayout.DelayedTextField(new GUIContent("Tên object level", "Tên GameObject FLLevel trong scene (bản gốc: Level_1)"), level.levelObjectName);
            EditorGUILayout.LabelField("Ghi chú");
            string notes = EditorGUILayout.TextArea(level.designerNotes, GUILayout.MinHeight(36));
            if (EditorGUI.EndChangeCheck())
                FLLevelEditSession.MutateLevel(level, "Sửa thông tin level", l =>
                {
                    l.displayName = dn; l.nextSegmentDelay = Mathf.Max(0f, delay); l.levelObjectName = obj; l.designerNotes = notes;
                });
            EditorGUI.indentLevel--;
        }

        // =================================================================== segments

        void DrawSegments(FLLevelData level)
        {
            _segsView.Clear();
            _segsView.AddRange(level.segments);
            if (_segs == null)
            {
                _segs = new ReorderableList(_segsView, typeof(FLSegmentData), true, true, false, false);
                _segs.drawHeaderCallback = r => EditorGUI.LabelField(r, "Đoạn của level", EditorStyles.boldLabel);
                _segs.drawElementCallback = (r, i, active, focused) =>
                {
                    if (i >= _segsView.Count || _segsView[i] == null) return;
                    var s = _segsView[i];
                    bool open = FLLevelEditSession.IsOpen && FLLevelEditSession.Level == _w.CurrentLevel && FLLevelEditSession.SegmentIndex == i;
                    EditorGUI.LabelField(r, $"{i + 1}. {s.name}   ({s.pieces.Count} mảnh){(open ? "  [đang mở]" : "")}",
                                         open ? EditorStyles.boldLabel : EditorStyles.label);
                };
                _segs.onSelectCallback = rl => { if (rl.index >= 0) _w.SelectSegment(rl.index, true); };
                _segs.onReorderCallbackWithDetails = (rl, from, to) =>
                {
                    var lvl = _w.CurrentLevel;
                    FLLevelEditSession.MutateLevel(lvl, "Đổi thứ tự đoạn", l =>
                    {
                        var s = l.segments[from];
                        l.segments.RemoveAt(from);
                        l.segments.Insert(to, s);
                    });
                    _w.SelectSegment(to, FLLevelEditSession.Level == lvl);
                };
            }
            _segs.list = _segsView;
            _segs.index = level.segments.Count > 0 ? Mathf.Clamp(_w.CurrentSegmentIndex, 0, level.segments.Count - 1) : -1;
            _segs.DoLayoutList();

            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("+ Đoạn mới", "Thêm đoạn trống"), EditorStyles.miniButtonLeft))
                {
                    FLLevelEditSession.MutateLevel(level, "Thêm đoạn", l =>
                        l.segments.Add(new FLSegmentData { name = FLLevelEditorUtil.UniqueSegmentName(l, "Segment_New") }));
                    _w.SelectSegment(level.segments.Count - 1, true);
                }
                if (GUILayout.Button(new GUIContent("+ Đoạn từ mẫu...", "Chép một đoạn có sẵn (ví dụ đoạn gốc P_1..P_3)"), EditorStyles.miniButtonRight))
                    TemplateMenu(level).ShowAsContext();
            }
            using (new GUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(level.segments.Count == 0))
            {
                if (GUILayout.Button("Nhân bản đoạn", EditorStyles.miniButtonLeft))
                {
                    int i = _w.CurrentSegmentIndex;
                    FLSegmentData copy = null;
                    FLLevelEditSession.MutateLevel(level, "Nhân bản đoạn", l =>
                    {
                        copy = FLLevelEdit.CloneSegment(l.segments[i]);
                        copy.name = FLLevelEditorUtil.UniqueSegmentName(l, l.segments[i].name + "_copy");
                        l.segments.Insert(i + 1, copy);
                    });
                    if (copy != null) _w.SelectSegment(i + 1, true);
                }
                if (GUILayout.Button("Xoá đoạn", EditorStyles.miniButtonRight))
                {
                    int i = _w.CurrentSegmentIndex;
                    var s = level.segments[i];
                    if (EditorUtility.DisplayDialog("Xoá đoạn", $"Xoá đoạn \"{s.name}\" ({s.pieces.Count} mảnh)? Có thể Undo.", "Xoá", "Huỷ"))
                    {
                        FLLevelEditSession.MutateLevel(level, "Xoá đoạn", l => l.segments.RemoveAt(i));
                        if (level.segments.Count > 0) _w.SelectSegment(Mathf.Min(i, level.segments.Count - 1), FLLevelEditSession.IsEditSceneActive);
                    }
                }
            }
        }

        GenericMenu TemplateMenu(FLLevelData target)
        {
            var m = new GenericMenu();
            var all = FLLevelEditorUtil.Try(() => new List<(FLLevelData, int)>(FLLevelAssets.AllSegments(_list)), "Danh sách đoạn mẫu", null);
            if (all == null || all.Count == 0) { m.AddDisabledItem(new GUIContent("Chưa có đoạn nào")); return m; }
            foreach (var (lvl, si) in all)
            {
                if (!lvl || si < 0 || si >= lvl.segments.Count) continue;
                var src = lvl.segments[si];
                string label = $"{FLLevelEditorUtil.LevelLabel(lvl).Replace('/', '-')}/{si + 1}. {src.name}";
                m.AddItem(new GUIContent(label), false, () =>
                {
                    FLLevelEditSession.MutateLevel(target, "Thêm đoạn từ mẫu", l =>
                    {
                        var c = FLLevelEdit.CloneSegment(src);
                        c.name = FLLevelEditorUtil.UniqueSegmentName(l, c.name);
                        l.segments.Add(c);
                    });
                    _w.SelectSegment(target.segments.Count - 1, true);
                });
            }
            return m;
        }
    }
}
