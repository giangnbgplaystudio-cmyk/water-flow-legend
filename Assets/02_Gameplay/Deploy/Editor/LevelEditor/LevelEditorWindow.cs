using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Level Editor: mở / sửa / kiểm tra / chơi thử Assets/Resources/Levels/Level_{n}.txt.
    /// Cửa sổ có: (1) chọn level, (2) khay mảnh, (3) đổi loại mảnh đang chọn. Bấm một mảnh là nó hiện ra trong tab Scene
    /// đang mở (<see cref="LevelWorld"/>), căn chỉnh ở đó bằng công cụ có sẵn của Unity. Luật, bộ giải và cách ghi file dùng chung
    /// với game và bộ sinh màn; phần dữ liệu nằm ở <see cref="LevelEdit"/>.
    /// </summary>
    public class LevelEditorWindow : EditorWindow
    {
        const long LiveBudget = 40000, SaveBudget = 400000;
        const float TopH = 21f, DefLevelsW = 250f, DefSelH = 124f, DefStatusH = 58f;
        const string SizeKey = "LevelEditor.Size.";

        [SerializeField] LevelData _level;
        [SerializeField] int _number = 1;
        [SerializeField] int _index;
        [SerializeField] string _savedText = "", _diskText = "";
        [SerializeField] Vector2 _levelScroll, _partScroll, _selScroll;
        [SerializeField] bool _levelInfo, _midRoom, _back;
        [SerializeField] int _tab;
        float _levelsW, _selH, _statusH;

        string[] _keys = new string[0];
        readonly Dictionary<string, PuzzleCheck> _checks = new Dictionary<string, PuzzleCheck>();
        readonly List<string> _loose = new List<string>();
        double _syncAt;
        string _hint = "";
        int[] _numbers = new int[0];
        string[] _names = new string[0];

        /// <summary>Bề ngang mục 1 đang hiện.</summary>
        float LevelsW => Mathf.Clamp(_levelsW, 150f, Mathf.Max(150f, position.width - 200f));

        /// <summary>null khi chưa mở được file nào (Unity không giữ null cho field được serialize).</summary>
        LevelData Level => _level != null && _level.number > 0 ? _level : null;

        // ------------------------------------------------------------------ mở

        [MenuItem("Water Flow/Level Editor %&l", false, 0)]   // Ctrl+Alt+L
        public static void ShowWindow()
        {
            var w = GetWindow<LevelEditorWindow>("Level Editor", true);
            w.minSize = new Vector2(540f, 480f);
            w.Show();
        }

        void OnEnable()
        {
            _levelsW = EditorPrefs.GetFloat(SizeKey + "Levels", DefLevelsW);
            _selH = EditorPrefs.GetFloat(SizeKey + "Selected", DefSelH);
            _statusH = EditorPrefs.GetFloat(SizeKey + "Status", DefStatusH);
            wantsMouseMove = true;   // vạch chia sáng lên khi rê chuột tới
            saveChangesMessage = "Màn đang sửa chưa lưu.";
            EditorApplication.playModeStateChanged += OnPlayMode;
            RefreshList();
            if (Level == null) Open(_number); else Changed();
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
        }

        void OnDestroy() => PutAway();

        /// <summary>Đọc phần đang sửa vào cửa sổ rồi dọn câu đố khỏi scene.</summary>
        void PutAway()
        {
            Sync(LevelWorld.Current);
            LevelWorld.Close();
            _loose.Clear();
            Repaint();
        }

        void OnPlayMode(PlayModeStateChange s)
        {
            // vào Play: dọn các mảnh khỏi scene, thoát Play thì đặt lại
            if (s == PlayModeStateChange.ExitingEditMode && LevelWorld.Current) { _back = true; PutAway(); }
            if (s == PlayModeStateChange.EnteredEditMode && _back) { _back = false; ShowPuzzle(); }
        }

        static string PathOf(int n) => GamePaths.LevelsDir + "/" + string.Format(GamePaths.LevelFileFormat, n) + ".txt";
        static string ReadFile(int n) => File.Exists(PathOf(n)) ? File.ReadAllText(PathOf(n)).Replace("\r\n", "\n") : "";

        void RefreshList()
        {
            var l = new List<int>();
            if (Directory.Exists(GamePaths.LevelsDir))
                foreach (var f in Directory.GetFiles(GamePaths.LevelsDir, "Level_*.txt"))
                    if (int.TryParse(Path.GetFileNameWithoutExtension(f).Substring(6), out int n)) l.Add(n);
            l.Sort();
            _numbers = l.ToArray();
            _names = l.ConvertAll(n =>
            {
                var m = Regex.Match(ReadFile(n), "\"name\": \"([^\"]*)\"");
                return "Màn " + n + (m.Success ? " · " + m.Groups[1].Value.Replace("/", "-") : "");
            }).ToArray();
        }

        void Open(int n)
        {
            var text = ReadFile(n);
            LevelData data = null;
            try { if (text.Length > 0) data = JsonUtility.FromJson<LevelData>(text); }
            catch (Exception e) { Debug.LogException(e); }
            if (data == null)
            {
                _hint = "Không đọc được " + PathOf(n);
                return;
            }
            if (n != _number) _index = 0;
            _level = data;
            _number = n;
            _diskText = text;
            _savedText = LevelJsonWriter.Write(data);
            _hint = "";
            Changed();
            if (LevelWorld.Current) ShowPuzzle();
        }

        /// <summary>true = được phép rời màn đang sửa (đã lưu, hoặc chọn bỏ).</summary>
        bool LeaveOk()
        {
            Sync(LevelWorld.Current);
            if (!hasUnsavedChanges) return LooseOk();
            int c = EditorUtility.DisplayDialogComplex("Level Editor", "Màn " + _number + " chưa lưu.", "Lưu", "Huỷ", "Bỏ thay đổi");
            return c == 2 || (c == 0 && Save(true));
        }

        /// <summary>Vòi chưa gắn không nằm trong dữ liệu màn: hỏi trước khi bỏ.</summary>
        bool LooseOk() => !LevelWorld.Current || _loose.Count == 0 ||
            EditorUtility.DisplayDialog("Level Editor", _loose[0] + "\nRời câu đố này thì các vòi đó bị xoá.", "Rời đi", "Ở lại");

        /// <summary>Đưa câu đố đang chọn ra tab Scene.</summary>
        LevelWorld ShowPuzzle()
        {
            var slots = Slots();
            if (_index >= slots.Count) { LevelWorld.Close(); return null; }
            var st = LevelWorld.Show(slots[_index].p, "Màn " + _number + " · " + Title(slots[_index]));
            _loose.Clear();
            return st;
        }

        void OnFocus()
        {
            // file đổi từ bên ngoài (sinh lại từ GDD, git): nạp lại nếu chưa sửa gì
            Sync(LevelWorld.Current);
            if (Level == null || hasUnsavedChanges || _loose.Count > 0) return;
            var t = ReadFile(_number);
            if (t.Length > 0 && t != _diskText) Open(_number);
        }

        // ------------------------------------------------------------------ câu đố của màn

        struct Slot { public BuildingData b; public FloorData f; public PuzzleData p; }

        List<Slot> Slots()
        {
            var l = new List<Slot>();
            if (Level != null)
                foreach (var b in Level.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) l.Add(new Slot { b = b, f = f, p = p });
            return l;
        }

        PuzzleData Puzzle { get { var l = Slots(); return _index >= 0 && _index < l.Count ? l[_index].p : null; } }

        /// <summary>Đọc các mảnh trong tab Scene vào câu đố đang chọn.</summary>
        void Sync(LevelWorld st)
        {
            var slots = Slots();
            if (!st || !st.Root || _index >= slots.Count) return;
            _loose.Clear();
            var s = slots[_index];
            var p = SceneBoard.Collect(st.Root, s.p, _loose);
            if (_index < _keys.Length && LevelJsonWriter.Write(p) == _keys[_index]) return;
            s.f.puzzles[s.f.puzzles.IndexOf(s.p)] = p;
            Changed();
        }

        void Changed()
        {
            LevelEdit.Renumber(Level);
            var slots = Slots();
            _index = Mathf.Clamp(_index, 0, Mathf.Max(0, slots.Count - 1));
            _keys = slots.ConvertAll(s => LevelJsonWriter.Write(s.p)).ToArray();
            hasUnsavedChanges = LevelJsonWriter.Write(Level) != _savedText;
            Repaint();
        }

        PuzzleCheck CheckOf(int i) => i < _keys.Length && _checks.TryGetValue(_keys[i], out var c) ? c : null;

        void Update()
        {
            if (Level == null || EditorApplication.timeSinceStartup < _syncAt) return;
            _syncAt = EditorApplication.timeSinceStartup + 0.25;
            if (GUIUtility.hotControl == 0) Sync(LevelWorld.Current);
            // câu đang xem trước, mỗi nhịp một câu để cửa sổ không khựng
            int todo = CheckOf(_index) == null && _index < _keys.Length ? _index : -1;
            for (int i = 0; todo < 0 && i < _keys.Length; i++) if (CheckOf(i) == null) todo = i;
            if (todo < 0) return;
            if (_checks.Count > 300) _checks.Clear();
            _checks[_keys[todo]] = LevelEdit.Check(Slots()[todo].p, LiveBudget);
            Repaint();
        }

        // ------------------------------------------------------------------ lưu + chơi thử

        public override void SaveChanges()
        {
            if (Save(false)) base.SaveChanges();
        }

        bool Save(bool ask)
        {
            if (Level == null) return false;
            Sync(LevelWorld.Current);
            if (ReadFile(_number) != _diskText &&
                !EditorUtility.DisplayDialog("Level Editor", PathOf(_number) + " đã đổi từ bên ngoài sau khi bạn mở.\nGhi đè bằng bản đang sửa?", "Ghi đè", "Huỷ")) return false;

            var old = new HashSet<string>();
            var saved = JsonUtility.FromJson<LevelData>(_savedText);
            if (saved != null) foreach (var b in saved.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) old.Add(LevelJsonWriter.Write(p));

            var bad = new List<string>();
            if (_loose.Count > 0) bad.Add(_loose[0] + " Vòi đó sẽ không được lưu.");
            foreach (var s in Slots())
            {
                if (old.Contains(LevelJsonWriter.Write(s.p))) continue;   // câu không sửa: giữ nguyên lời giải trong file
                var c = LevelEdit.Finish(s.p, SaveBudget);
                if (!c.Ok) bad.Add(Title(s) + ": " + c.errors[0]);
            }
            Changed();
            var st = LevelWorld.Current;
            if (st && st.Root) SceneBoard.Adopt(st.Root, Slots()[_index].p);
            if (ask && bad.Count > 0 &&
                !EditorUtility.DisplayDialog("Level Editor", "Còn câu đố chưa chơi được:\n\n" + string.Join("\n", bad) + "\n\nVẫn lưu?", "Vẫn lưu", "Quay lại sửa")) return false;

            var text = LevelJsonWriter.Write(Level);
            try { File.WriteAllText(PathOf(_number), text, new UTF8Encoding(false)); }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Level Editor", "Không ghi được file:\n" + e.Message, "OK");
                return false;
            }
            AssetDatabase.ImportAsset(PathOf(_number), ImportAssetOptions.ForceSynchronousImport);
            _savedText = _diskText = text;
            Changed();
            RefreshList();
            _hint = "Đã lưu màn " + _number + ".";
            return true;
        }

        void PlayTest()
        {
            Sync(LevelWorld.Current);
            if (hasUnsavedChanges ? !Save(true) : !LooseOk()) return;
            PutAway();
            _back = true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { _back = false; ShowPuzzle(); return; }
            EditorSceneManager.OpenScene(GamePaths.GamePlayScene, OpenSceneMode.Single);
            SessionState.SetString(LevelController.EditorTestKey, _number + ":" + _index);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void HookPlayMode()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s != PlayModeStateChange.EnteredEditMode || SessionState.GetString(LevelController.EditorTestKey, "") == "") return;
                SessionState.EraseString(LevelController.EditorTestKey);
                if (!HasOpenInstances<LevelEditorWindow>()) return;
                FocusWindowIfItsOpen<LevelEditorWindow>();
            };
        }

        // ------------------------------------------------------------------ giao diện

        void OnGUI()
        {
            if (Event.current.type == EventType.MouseMove) Repaint();
            if (Level == null)
            {
                EditorGUILayout.HelpBox(string.IsNullOrEmpty(_hint) ? "Chưa mở màn nào." : _hint, MessageType.Warning);
                if (_numbers.Length > 0 && GUILayout.Button("Mở " + _names[0])) Open(_numbers[0]);
                return;
            }
            DrawTop();
            // ba vạch chia kéo được; cửa sổ nhỏ lại thì mục nào cũng còn chỗ
            float w = position.width, bottom = position.height;
            float left = LevelsW, status = Mathf.Clamp(_statusH, 28f, Mathf.Max(28f, bottom - TopH - 200f));
            float h = bottom - TopH - status, sel = Mathf.Clamp(_selH, 24f, Mathf.Max(24f, h - 100f));
            Splitter(new Rect(left, TopH, 1f, h), true, ref _levelsW, 1f, left, DefLevelsW);
            Splitter(new Rect(left, TopH + h - sel, w - left, 1f), false, ref _selH, -1f, sel, DefSelH);
            Splitter(new Rect(0f, TopH + h, w, 1f), false, ref _statusH, -1f, status, DefStatusH);
            Column(new Rect(0f, TopH, left, h), "1. Chọn level", ref _levelScroll, DrawLevels);
            Column(new Rect(left, TopH, w - left, h - sel), "2. Bấm để thả ra tab Scene", ref _partScroll, DrawPalette);
            Column(new Rect(left, TopH + h - sel, w - left, sel), "3. Mảnh đang chọn", ref _selScroll, DrawSelected);
            GUILayout.BeginArea(new Rect(4f, bottom - status + 3f, w - 8f, status - 6f));
            DrawStatus();
            GUILayout.EndArea();
        }

        /// <summary>Vạch chia giữa hai mục: kéo để đổi cỡ, bấm đúp để về cỡ gốc. Cỡ được nhớ cho lần mở sau.</summary>
        void Splitter(Rect line, bool vertical, ref float size, float dir, float shown, float def)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var grab = vertical ? new Rect(line.x - 3f, line.y, 7f, line.height) : new Rect(line.x, line.y - 3f, line.width, 7f);
            var e = Event.current;
            float mouse = vertical ? e.mousePosition.x : e.mousePosition.y, at = vertical ? line.x : line.y;
            EditorGUIUtility.AddCursorRect(grab, vertical ? MouseCursor.ResizeHorizontal : MouseCursor.ResizeVertical, id);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && grab.Contains(e.mousePosition):
                    if (e.clickCount == 2) { size = def; SaveSizes(); }
                    else GUIUtility.hotControl = id;
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    size = shown + dir * (mouse - at);
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    SaveSizes();
                    e.Use();
                    Repaint();
                    break;
                case EventType.Repaint:
                    bool on = GUIUtility.hotControl == id || (GUIUtility.hotControl == 0 && grab.Contains(e.mousePosition));
                    EditorGUI.DrawRect(line, new Color(0f, 0f, 0f, 0.35f));
                    if (on) EditorGUI.DrawRect(vertical ? new Rect(line.x - 1f, line.y, 3f, line.height) : new Rect(line.x, line.y - 1f, line.width, 3f), new Color(0.3f, 0.6f, 1f, 0.8f));
                    break;
            }
        }

        void SaveSizes()
        {
            EditorPrefs.SetFloat(SizeKey + "Levels", _levelsW);
            EditorPrefs.SetFloat(SizeKey + "Selected", _selH);
            EditorPrefs.SetFloat(SizeKey + "Status", _statusH);
        }

        static void Column(Rect r, string title, ref Vector2 scroll, Action body)
        {
            GUILayout.BeginArea(new Rect(r.x + 4f, r.y + 3f, r.width - 8f, r.height - 3f));
            GUILayout.Label(title, EditorStyles.boldLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            body();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        string Title(Slot s)
        {
            string t = Level.buildings.Count > 1 ? "Toà " + s.b.index + " · " : "";
            return t + (s.f.puzzles.Count > 1 ? "Lượt " + s.p.turn : "Tầng " + s.f.floor + "/" + s.f.floorCount);
        }

        void DrawTop()
        {
            GUILayout.BeginArea(new Rect(0f, 0f, position.width, TopH));
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                {
                    if (GUILayout.Button(hasUnsavedChanges ? "● Lưu" : "Đã lưu", EditorStyles.toolbarButton, GUILayout.Width(60))) Save(true);
                    if (GUILayout.Button("Bỏ thay đổi", EditorStyles.toolbarButton, GUILayout.Width(80)) &&
                        EditorUtility.DisplayDialog("Level Editor", "Nạp lại màn " + _number + " từ file, bỏ mọi thay đổi chưa lưu?", "Bỏ thay đổi", "Huỷ")) Open(_number);
                }
                GUILayout.Label(_hint, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!LevelWorld.Current))
                    if (GUILayout.Button("Dọn khỏi scene", EditorStyles.toolbarButton, GUILayout.Width(95)) && LooseOk()) PutAway();
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("▶ Chơi thử", EditorStyles.toolbarButton, GUILayout.Width(90))) { PlayTest(); GUIUtility.ExitGUI(); }
            }
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------------ cột 1: level

        static GUIStyle s_row;
        static GUIStyle RowStyle => s_row ?? (s_row = new GUIStyle(EditorStyles.miniButton) { alignment = TextAnchor.MiddleLeft });

        void DrawLevels()
        {
            for (int i = 0; i < _numbers.Length; i++)
            {
                int n = _numbers[i];
                bool cur = n == _number;
                EditorGUI.BeginChangeCheck();
                GUILayout.Toggle(cur, (cur && hasUnsavedChanges ? "● " : "") + _names[i], RowStyle, GUILayout.Width(LevelsW - 26f), GUILayout.Height(22f));
                if (EditorGUI.EndChangeCheck())
                {
                    if (!cur && LeaveOk()) { Open(n); ShowPuzzle(); }
                    else if (cur && !LevelWorld.Current) ShowPuzzle();
                    GUIUtility.ExitGUI();
                }
                if (cur) DrawPuzzles();
            }
            GUILayout.Space(6f);
            _levelInfo = EditorGUILayout.Foldout(_levelInfo, "Thông tin level (tên, thời gian, chữ)", true);
            if (_levelInfo) DrawInfo();
        }

        /// <summary>Các câu đố của level đang mở, thụt vào ngay dưới tên level.</summary>
        void DrawPuzzles()
        {
            var slots = Slots();
            for (int i = 0; i < slots.Count; i++)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(16f);
                    var c = CheckOf(i);
                    string mark = c == null ? "… " : !c.Ok ? "✕ " : c.warnings.Count > 0 ? "▲ " : "✓ ";
                    EditorGUI.BeginChangeCheck();
                    GUILayout.Toggle(i == _index, mark + Title(slots[i]), RowStyle, GUILayout.Width(LevelsW - 46f));
                    if (!EditorGUI.EndChangeCheck()) continue;
                    if (LevelWorld.Current)
                    {
                        if (i == _index) continue;
                        Sync(LevelWorld.Current);
                        if (!LooseOk()) continue;
                    }
                    _index = i;
                    ShowPuzzle();
                    GUIUtility.ExitGUI();
                }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(16f);
                float bw = (LevelsW - 46f) / 3f;
                if (GUILayout.Button("+ Câu", EditorStyles.miniButtonLeft, GUILayout.Width(bw))) InsertPuzzle(LevelEdit.NewPuzzle(Level.gridSize));
                using (new EditorGUI.DisabledScope(Puzzle == null))
                    if (GUILayout.Button("Chép", EditorStyles.miniButtonMid, GUILayout.Width(bw))) InsertPuzzle(JsonUtility.FromJson<PuzzleData>(JsonUtility.ToJson(Puzzle)));
                using (new EditorGUI.DisabledScope(slots.Count < 2))
                    if (GUILayout.Button("Xoá", EditorStyles.miniButtonRight, GUILayout.Width(bw)) &&
                        EditorUtility.DisplayDialog("Level Editor", "Xoá câu đố \"" + Title(slots[_index]) + "\"?", "Xoá", "Huỷ"))
                    {
                        slots[_index].f.puzzles.Remove(slots[_index].p);
                        Changed();
                        if (LevelWorld.Current) ShowPuzzle();
                        GUIUtility.ExitGUI();
                    }
            }
            GUILayout.Space(6f);
        }

        void InsertPuzzle(PuzzleData p)
        {
            Sync(LevelWorld.Current);
            if (!LooseOk()) return;
            var slots = Slots();
            if (slots.Count == 0)
            {
                var nb = new BuildingData(); var nf = new FloorData();
                nf.puzzles.Add(p); nb.floors.Add(nf); Level.buildings.Add(nb);
            }
            else
            {
                var s = slots[_index];
                // màn 1–4: các lượt chung một tầng; từ màn 5: mỗi câu một tầng
                if (s.f.puzzles.Count > 1 || Level.gridSize <= 3) s.f.puzzles.Insert(s.f.puzzles.IndexOf(s.p) + 1, p);
                else
                {
                    var nf = new FloorData(); nf.puzzles.Add(p);
                    s.b.floors.Insert(s.b.floors.IndexOf(s.f) + 1, nf);
                }
                _index++;
            }
            Changed();
            ShowPuzzle();
            GUIUtility.ExitGUI();
        }

        // ------------------------------------------------------------------ mảnh

        static readonly string[] Tabs = { "Ống", "Bình + van", "Khách" }, Rooms = { "Khung trên", "Giữa tầng" };

        void DrawPalette()
        {
            int tab = GUILayout.Toolbar(_tab, Tabs);
            if (tab != _tab) { _tab = tab; _partScroll = Vector2.zero; GUIUtility.ExitGUI(); }   // số nút khác nhau: vẽ lại từ đầu
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (_tab == 0)
                {
                    Group("Ống cố định", LevelPart.FixedPipes);
                    Group("Ống xoay (người chơi bấm để xoay)", LevelPart.TurnPipes);
                    Group("Vòi", s_hose);
                    Note("Khoá (van) nằm trên bình góc: xem thẻ Bình + van.\nChữ thập, cầu vượt, một chiều, ống trượt, van giữa ống, van hẹn giờ mới có hình, luật chơi chưa có nên chưa đặt được.");
                }
                else if (_tab == 1)
                {
                    Group("Bồn nước", LevelPart.Tubs);
                    Group("Bình giữa tầng", LevelPart.MidTanks);
                    Group("Bình góc, không van", LevelPart.CornerTanks);
                    Group("Bình góc, van khoá sẵn (người chơi phải mở)", LevelPart.LockedTanks);
                    Group("Bình góc mồi, van mở sẵn (người chơi phải khoá)", LevelPart.DecoyTanks);
                }
                else
                {
                    bool mid = GUILayout.Toolbar(_midRoom ? 1 : 0, Rooms) == 1;
                    if (mid != _midRoom) { _midRoom = mid; GUIUtility.ExitGUI(); }
                    var all = _midRoom ? LevelPart.MidCustomers : LevelPart.TopCustomers;
                    foreach (var q in ElementIds.Liquids)
                        Group("Cần " + LevelEdit.LiquidName(q), Array.FindAll(all, c => c.recipe.Length == 1 && c.recipe[0] == q));
                    if (_midRoom) Note("Khách cần 2 chất chỉ đứng ở khung trên.");
                    else Group("Cần 2 chất (khách pha)", Array.FindAll(all, c => c.recipe.Length > 1));
                }
            GUILayout.Space(8f);
            LevelWorld.Magnet = EditorGUILayout.ToggleLeft("Hút vào tâm ô khi thả gần", LevelWorld.Magnet);
            Note("Trong tab Scene:\n• Dời, xoay, nhân bản, xoá như object thường (W, E, Ctrl+D, Delete, Ctrl+Z).\n• Kéo từ chấm này sang chấm kia để nối vòi.");
        }

        static readonly LevelPart[] s_hose = { LevelPart.Hose };

        static void Note(string s) => GUILayout.Label(s, EditorStyles.wordWrappedMiniLabel);

        /// <summary>Câu đang chọn ở ngoài scene, dựng ra nếu chưa có.</summary>
        LevelWorld Stage() => LevelWorld.Current ? LevelWorld.Current : ShowPuzzle();

        /// <summary>Bề ngang cho lưới nút ở cột phải (trừ lề và thanh cuộn).</summary>
        float GridW => position.width - LevelsW - 26f;

        void Group(string title, LevelPart[] parts)
        {
            GUILayout.Space(4f);
            GUILayout.Label(title, EditorStyles.miniBoldLabel);
            var hit = LevelPart.Grid(GridW, parts);
            if (hit == null) return;
            var st = Stage();
            if (st && hit == LevelPart.Hose) st.SpawnHose();
            else if (st) st.Spawn(hit.New());
            GUIUtility.ExitGUI();   // mảnh đang chọn vừa đổi
        }

        /// <summary>Đổi loại mảnh đang chọn trong tab Scene.</summary>
        void DrawSelected()
        {
            var l = LevelWorld.Selected();
            var hose = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<LevelHose>() : null;
            if (l.Count == 0 && !hose) { Note("Chọn một ống, bình, khách hoặc vòi trong tab Scene để đổi ở đây."); return; }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (l.Count > 0) LevelPieceInspector.Draw(l, GridW); else LevelHoseInspector.Draw(hose);
        }

        void OnSelectionChange() => Repaint();

        // ------------------------------------------------------------------ thông tin + trạng thái

        void DrawInfo()
        {
            float lw = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 95f;
            var l = Level;
            var p = Puzzle;
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.DelayedTextField("Tên", l.name);
            string diff = EditorGUILayout.DelayedTextField("Độ khó", l.difficulty);
            float time = Mathf.Max(1f, EditorGUILayout.DelayedFloatField("Thời gian (giây)", l.timeSec));
            float s3 = EditorGUILayout.DelayedFloatField("3 sao khi còn ≥", l.star3TimeLeft);
            float s2 = EditorGUILayout.DelayedFloatField("2 sao khi còn ≥", l.star2TimeLeft);
            bool boss = EditorGUILayout.Toggle("Màn trùm", l.boss);
            string sit = p != null ? EditorGUILayout.DelayedTextField("Tình huống", p.situation) : "";
            string card = p != null ? EditorGUILayout.DelayedTextField("Thẻ hướng dẫn", p.ftueText) : "";
            EditorGUIUtility.labelWidth = lw;
            if (!EditorGUI.EndChangeCheck()) return;
            // đổi thời gian thì hai mốc sao đi theo tỉ lệ GDD
            if (!Mathf.Approximately(time, l.timeSec)) { s3 = LevelRules.DefaultStar3(time); s2 = LevelRules.DefaultStar2(time); }
            l.name = name; l.difficulty = diff; l.timeSec = time; l.star3TimeLeft = s3; l.star2TimeLeft = s2; l.boss = boss;
            if (p != null) { p.situation = sit; p.ftueText = card; }
            Changed();
        }

        /// <summary>Một dòng dưới cùng: câu đang mở chơi được chưa, sai chỗ nào.</summary>
        void DrawStatus()
        {
            var c = CheckOf(_index);
            if (_loose.Count > 0) EditorGUILayout.HelpBox(_loose[0], MessageType.Error);
            else if (c == null) EditorGUILayout.HelpBox("Đang kiểm tra…", MessageType.None);
            else if (!c.Ok) EditorGUILayout.HelpBox(string.Join("\n", c.errors), MessageType.Error);
            else
            {
                var st = c.solve.steps;
                string s = "Giải được: " + st.total + " bước (xoay " + st.rotate + ", cắm " + st.plug + ", rút " + st.unplug + ", van " + st.valve + ").";
                if (c.warnings.Count > 0) EditorGUILayout.HelpBox(s + "\n" + string.Join("\n", c.warnings), MessageType.Warning);
                else EditorGUILayout.HelpBox(s, MessageType.Info);
            }
        }
    }
}
