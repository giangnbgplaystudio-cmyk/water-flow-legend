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
    /// Cửa sổ chỉ có hai phần: (1) chọn level, (2) khay mảnh. Bấm một mảnh là nó hiện ra trong tab Scene
    /// (<see cref="LevelStage"/>), căn chỉnh ở đó bằng công cụ có sẵn của Unity. Luật, bộ giải và cách ghi file dùng chung
    /// với game và bộ sinh màn; phần dữ liệu nằm ở <see cref="LevelEdit"/>.
    /// </summary>
    public class LevelEditorWindow : EditorWindow
    {
        const long LiveBudget = 40000, SaveBudget = 400000;
        const float LevelsW = 250f, TopH = 21f, StatusH = 58f;

        [SerializeField] LevelData _level;
        [SerializeField] int _number = 1;
        [SerializeField] int _index;
        [SerializeField] string _savedText = "", _diskText = "";
        [SerializeField] Vector2 _levelScroll, _partScroll;
        [SerializeField] bool _levelInfo;

        string[] _keys = new string[0];
        readonly Dictionary<string, PuzzleCheck> _checks = new Dictionary<string, PuzzleCheck>();
        readonly List<string> _loose = new List<string>();
        double _syncAt;
        string _hint = "";
        int[] _numbers = new int[0];
        string[] _names = new string[0];

        /// <summary>null khi chưa mở được file nào (Unity không giữ null cho field được serialize).</summary>
        LevelData Level => _level != null && _level.number > 0 ? _level : null;

        // ------------------------------------------------------------------ mở

        [MenuItem("Water Flow/Level Editor %&l", false, 0)]   // Ctrl+Alt+L
        public static void ShowWindow()
        {
            var w = GetWindow<LevelEditorWindow>("Level Editor", true);
            w.minSize = new Vector2(440f, 420f);
            w.Show();
        }

        void OnEnable()
        {
            saveChangesMessage = "Màn đang sửa chưa lưu.";
            LevelStage.Closing += OnStageClosing;
            EditorApplication.playModeStateChanged += OnPlayMode;
            RefreshList();
            if (Level == null) Open(_number); else Changed();
        }

        void OnDisable()
        {
            LevelStage.Closing -= OnStageClosing;
            EditorApplication.playModeStateChanged -= OnPlayMode;
        }

        void OnDestroy() { if (LevelStage.Current) StageUtility.GoToMainStage(); }

        void OnStageClosing(LevelStage st) { Sync(st); Repaint(); }

        void OnPlayMode(PlayModeStateChange s)
        {
            // vào Play: trả tab Scene về scene thật
            if (s == PlayModeStateChange.ExitingEditMode && LevelStage.Current) StageUtility.GoToMainStage();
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
            if (LevelStage.Current) ShowPuzzle();
        }

        /// <summary>true = được phép rời màn đang sửa (đã lưu, hoặc chọn bỏ).</summary>
        bool LeaveOk()
        {
            Sync(LevelStage.Current);
            if (!hasUnsavedChanges) return LooseOk();
            int c = EditorUtility.DisplayDialogComplex("Level Editor", "Màn " + _number + " chưa lưu.", "Lưu", "Huỷ", "Bỏ thay đổi");
            return c == 2 || (c == 0 && Save(true));
        }

        /// <summary>Vòi chưa gắn không nằm trong dữ liệu màn: hỏi trước khi bỏ.</summary>
        bool LooseOk() => !LevelStage.Current || _loose.Count == 0 ||
            EditorUtility.DisplayDialog("Level Editor", _loose[0] + "\nRời câu đố này thì các vòi đó bị xoá.", "Rời đi", "Ở lại");

        /// <summary>Đưa câu đố đang chọn ra tab Scene.</summary>
        LevelStage ShowPuzzle()
        {
            var slots = Slots();
            if (_index >= slots.Count) { if (LevelStage.Current) StageUtility.GoToMainStage(); return null; }
            var st = LevelStage.Show(slots[_index].p, "Màn " + _number + " · " + Title(slots[_index]));
            _loose.Clear();
            return st;
        }

        void OnFocus()
        {
            // file đổi từ bên ngoài (sinh lại từ GDD, git): nạp lại nếu chưa sửa gì
            Sync(LevelStage.Current);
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
        void Sync(LevelStage st)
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
            if (GUIUtility.hotControl == 0) Sync(LevelStage.Current);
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
            Sync(LevelStage.Current);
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
            var st = LevelStage.Current;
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
            Sync(LevelStage.Current);
            if (hasUnsavedChanges ? !Save(true) : !LooseOk()) return;
            StageUtility.GoToMainStage();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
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
                GetWindow<LevelEditorWindow>().ShowPuzzle();
            };
        }

        // ------------------------------------------------------------------ giao diện

        void OnGUI()
        {
            if (Level == null)
            {
                EditorGUILayout.HelpBox(string.IsNullOrEmpty(_hint) ? "Chưa mở màn nào." : _hint, MessageType.Warning);
                if (_numbers.Length > 0 && GUILayout.Button("Mở " + _names[0])) Open(_numbers[0]);
                return;
            }
            DrawTop();
            float h = position.height - TopH - StatusH;
            Column(new Rect(0f, TopH, LevelsW, h), "1. Chọn level", ref _levelScroll, DrawLevels);
            Column(new Rect(LevelsW, TopH, position.width - LevelsW, h), "2. Bấm để thả ra tab Scene", ref _partScroll, DrawPalette);
            GUILayout.BeginArea(new Rect(4f, position.height - StatusH + 3f, position.width - 8f, StatusH - 6f));
            DrawStatus();
            GUILayout.EndArea();
            var line = new Color(0f, 0f, 0f, 0.35f);
            EditorGUI.DrawRect(new Rect(LevelsW, TopH, 1f, h), line);
            EditorGUI.DrawRect(new Rect(0f, TopH + h, position.width, 1f), line);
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
                    else if (cur && !LevelStage.Current) ShowPuzzle();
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
                    if (LevelStage.Current)
                    {
                        if (i == _index) continue;
                        Sync(LevelStage.Current);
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
                        if (LevelStage.Current) ShowPuzzle();
                        GUIUtility.ExitGUI();
                    }
            }
            GUILayout.Space(6f);
        }

        void InsertPuzzle(PuzzleData p)
        {
            Sync(LevelStage.Current);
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

        struct Item { public string label, icon, kind, arg; public bool rot; public int taps; }

        static readonly Item[] Pipes =
        {
            new Item { label = "Ống thẳng", icon = "Pipe/Basic/pipe_straight.png", kind = ElementKinds.Joint, arg = "I" },
            new Item { label = "Ống L", icon = "Pipe/Basic/pipe_elbow_short.png", kind = ElementKinds.Joint, arg = "L" },
            new Item { label = "Ống T", icon = "Pipe/Basic/joint_tee_short.png", kind = ElementKinds.Joint, arg = "T" },
            new Item { label = "Ống thẳng, xoay được", icon = "Pipe/Basic/pipe_straight.png", kind = ElementKinds.Joint, arg = "I", rot = true },
            new Item { label = "Ống L, xoay được", icon = "Pipe/Basic/pipe_elbow_short.png", kind = ElementKinds.Joint, arg = "L", rot = true },
            new Item { label = "Ống T, xoay được", icon = "Pipe/Basic/joint_tee_short.png", kind = ElementKinds.Joint, arg = "T", rot = true },
            new Item { label = "Đầu bịt", icon = "Pipe/Basic/end_cap.png", kind = ElementKinds.Cap, arg = "" },
        };

        static readonly Item[] Tanks =
        {
            new Item { label = "Bồn nước 1 vòi", icon = "Source/tub_body.png", kind = ElementKinds.Tub, taps = 1 },
            new Item { label = "Bồn nước 2 vòi", icon = "Source/tub_body.png", kind = ElementKinds.Tub, taps = 2 },
            new Item { label = "Bình gas giữa tầng", icon = "Source/tank_mid_gas.png", kind = ElementKinds.TankMid, arg = ElementIds.Gas },
            new Item { label = "Bình xăng giữa tầng", icon = "Source/tank_mid_xang.png", kind = ElementKinds.TankMid, arg = ElementIds.Xang },
            new Item { label = "Bình xà bông giữa tầng", icon = "Source/tank_mid_soap.png", kind = ElementKinds.TankMid, arg = ElementIds.Soap },
            new Item { label = "Bình gas góc", icon = "Source/tank_corner_gas.png", kind = ElementKinds.TankCorner, arg = ElementIds.Gas },
            new Item { label = "Bình xăng góc", icon = "Source/tank_corner_xang.png", kind = ElementKinds.TankCorner, arg = ElementIds.Xang },
            new Item { label = "Bình xà bông góc", icon = "Source/tank_corner_soap.png", kind = ElementKinds.TankCorner, arg = ElementIds.Soap },
        };

        static readonly Item[] Customers =
        {
            new Item { label = "Khách khung trên", icon = "Customer/cust_fishtank/body.png", kind = ElementKinds.Customer, arg = "cust_fishtank" },
            new Item { label = "Khách giữa tầng", icon = "Customer/cust_plant/body.png", kind = ElementKinds.CustomerMid, arg = "cust_plant" },
        };

        void DrawPalette()
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                Group("Ống", Pipes);
                if (PartButton("Vòi mềm", "Hose/hose_green.png")) Stage()?.SpawnHose();
                Group("Bình dung dịch", Tanks);
                Group("Khách", Customers);
            }
            GUILayout.Space(8f);
            LevelStage.Magnet = EditorGUILayout.ToggleLeft("Hút vào tâm ô khi thả gần", LevelStage.Magnet);
            using (new EditorGUI.DisabledScope(!LevelStage.Current))
                if (GUILayout.Button("Xoay 90° mảnh đang chọn")) LevelStage.Current.TurnSelected();
            GUILayout.Label("Trong tab Scene:\n• Dời, xoay, nhân bản, xoá như object thường (W, E, Ctrl+D, Delete, Ctrl+Z).\n• Kéo từ chấm này sang chấm kia để nối vòi.\n• Chọn mảnh rồi sửa loại, chất, van ở Inspector.",
                EditorStyles.wordWrappedMiniLabel);
        }

        /// <summary>Phòng Scene của câu đang chọn, mở ra nếu đang đóng.</summary>
        LevelStage Stage() => LevelStage.Current ? LevelStage.Current : ShowPuzzle();

        void Group(string title, Item[] items)
        {
            GUILayout.Space(4f);
            GUILayout.Label(title, EditorStyles.miniBoldLabel);
            foreach (var it in items)
                if (PartButton(it.label, it.icon)) Stage()?.Spawn(LevelEdit.NewElement(it.kind, it.arg, it.rot, it.taps));
        }

        static bool PartButton(string label, string icon)
        {
            var r = GUILayoutUtility.GetRect(10f, 28f, GUILayout.ExpandWidth(true));
            bool hit = GUI.Button(r, GUIContent.none);
            Fit(icon, new Rect(r.x + 5f, r.y + 3f, 34f, r.height - 6f));
            GUI.Label(new Rect(r.x + 46f, r.y, r.width - 46f, r.height), label, PartStyle);
            return hit;
        }

        /// <summary>Hình nhỏ trên nút.</summary>
        static void Fit(string rel, Rect r)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(GamePaths.Sprites + "/" + rel);
            if (t) GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
        }

        static GUIStyle s_part;
        static GUIStyle PartStyle => s_part ?? (s_part = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft });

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
