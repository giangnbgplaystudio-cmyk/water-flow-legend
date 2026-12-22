using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FlowLegend.PlumberRush.LevelGen;
using FlowLegend.PlumberRush.Model;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FlowLegend.PlumberRush.EditorTools
{
    /// <summary>
    /// Level Editor của Plumber Rush: mở / sửa / kiểm tra / chơi thử Assets/Resources/PlumberRush/Levels/Level_{n}.txt.
    /// Cột trái: mảnh để đặt. Giữa: bàn chơi (đúng toạ độ PRGeometry). Phải: thuộc tính + kiểm tra + lời giải.
    /// Luật, bộ giải và cách ghi file dùng chung với game và bộ sinh màn; thao tác dữ liệu nằm ở <see cref="PRLevelEdit"/>.
    /// </summary>
    public class PRLevelEditorWindow : EditorWindow
    {
        const long LiveBudget = 40000, SaveBudget = 400000;
        const float LeftW = 150f, RightW = 300f, TopH = 50f;

        [SerializeField] PRLevelEditDoc _doc;
        [SerializeField] int _number = 1;
        [SerializeField] int _index;
        [SerializeField] string _savedText = "", _diskText = "";
        [SerializeField] int _tool = -1;
        [SerializeField] Vector2 _rightScroll;

        int _selE = -1, _selH = -1, _step;
        PRPuzzleEngine _engine;
        string[] _keys = new string[0];
        readonly Dictionary<string, PRPuzzleCheck> _checks = new Dictionary<string, PRPuzzleCheck>();
        double _checkAt;
        string _hint = "";
        int[] _numbers = new int[0];
        string[] _names = new string[0];
        PRLiquidLibrary _liquids;

        // kéo trên bàn
        enum Drag { None, Hose, Element }
        Drag _drag;
        int _dragE, _dragP;
        Vector2 _mouse;

        PRLevelData Level => _doc ? _doc.level : null;

        // ------------------------------------------------------------------ mở

        [MenuItem("FlowLegend/Level Editor/Open Level Editor %&l", false, 0)]   // Ctrl+Alt+L
        public static void ShowWindow()
        {
            var w = GetWindow<PRLevelEditorWindow>("Level Editor", true, typeof(FlowLegend.LevelDesign.EditorTools.FLLevelEditorWindow));
            w.minSize = new Vector2(900f, 560f);
            w.Show();
        }

        void OnEnable()
        {
            wantsMouseMove = true;
            saveChangesMessage = "Màn đang sửa chưa lưu.";
            _liquids = AssetDatabase.LoadAssetAtPath<PRLiquidLibrary>(FLPaths.DataPR + "/PRLiquidLibrary.asset");
            Undo.undoRedoPerformed += OnUndo;
            RefreshList();
            if (!_doc || Level == null) Open(_number);
            else Changed();
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndo;
            foreach (var t in s_tex.Values) if (t) DestroyImmediate(t);
            s_tex.Clear();
        }

        void OnDestroy() { if (_doc) DestroyImmediate(_doc); }

        void OnUndo() { if (Level != null) { Changed(); Repaint(); } }

        static string PathOf(int n) => FLPaths.LevelsPRDir + "/" + string.Format(FLPaths.LevelPRFileFormat, n) + ".txt";
        static string ReadFile(int n) => File.Exists(PathOf(n)) ? File.ReadAllText(PathOf(n)).Replace("\r\n", "\n") : "";

        void RefreshList()
        {
            var l = new List<int>();
            if (Directory.Exists(FLPaths.LevelsPRDir))
                foreach (var f in Directory.GetFiles(FLPaths.LevelsPRDir, "Level_*.txt"))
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
            PRLevelData data = null;
            try { if (text.Length > 0) data = JsonUtility.FromJson<PRLevelData>(text); }
            catch (Exception e) { Debug.LogException(e); }
            if (data == null)
            {
                _hint = "Không đọc được " + PathOf(n);
                return;
            }
            if (!_doc)
            {
                _doc = CreateInstance<PRLevelEditDoc>();
                _doc.hideFlags = HideFlags.HideAndDontSave;
            }
            Undo.ClearUndo(_doc);
            if (n != _number) _index = 0;
            _doc.level = data;
            _number = n;
            _diskText = text;
            _savedText = PRJsonWriter.Write(data);
            _selE = _selH = -1;
            _hint = "";
            Changed();
        }

        /// <summary>true = được phép rời màn đang sửa (đã lưu, hoặc chọn bỏ).</summary>
        bool LeaveOk()
        {
            if (!hasUnsavedChanges) return true;
            int c = EditorUtility.DisplayDialogComplex("Level Editor", "Màn " + _number + " chưa lưu.", "Lưu", "Huỷ", "Bỏ thay đổi");
            return c == 2 || (c == 0 && Save(true));
        }

        void TryOpen(int n) { if (n != _number && LeaveOk()) Open(n); }

        void OnFocus()
        {
            // file đổi từ bên ngoài (sinh lại từ GDD, git): nạp lại nếu chưa sửa gì
            if (Level == null || hasUnsavedChanges) return;
            var t = ReadFile(_number);
            if (t.Length > 0 && t != _diskText) Open(_number);
        }

        // ------------------------------------------------------------------ câu đố của màn

        struct Slot { public PRBuildingData b; public PRFloorData f; public PRPuzzleData p; }

        List<Slot> Slots()
        {
            var l = new List<Slot>();
            if (Level != null)
                foreach (var b in Level.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) l.Add(new Slot { b = b, f = f, p = p });
            return l;
        }

        PRPuzzleData Puzzle { get { var l = Slots(); return _index >= 0 && _index < l.Count ? l[_index].p : null; } }

        /// <summary>Mọi thay đổi dữ liệu đi qua đây: ghi undo, sửa, đánh số lại, tính lại.</summary>
        void Edit(string name, Action a)
        {
            Undo.RecordObject(_doc, name);
            a();
            PRLevelEdit.Renumber(Level);
            EditorUtility.SetDirty(_doc);
            Changed();
        }

        void Changed()
        {
            var slots = Slots();
            _index = Mathf.Clamp(_index, 0, Mathf.Max(0, slots.Count - 1));
            _keys = slots.ConvertAll(s => PRJsonWriter.Write(s.p)).ToArray();
            hasUnsavedChanges = PRJsonWriter.Write(Level) != _savedText;
            _checkAt = EditorApplication.timeSinceStartup + 0.25;
            Reselect();
            Repaint();
        }

        /// <summary>Dựng lại engine của câu đang xem, bỏ lựa chọn không còn tồn tại.</summary>
        void Reselect()
        {
            var p = Puzzle;
            _step = 0;
            _drag = Drag.None;
            if (p == null || _selE >= p.elements.Count) _selE = -1;
            if (p == null || _selH >= p.hoses.Count) _selH = -1;
            _engine = p != null && PRLevelEdit.Structure(p).Count == 0 ? new PRPuzzleEngine(p) : null;
        }

        PRPuzzleCheck CheckOf(int i) => i < _keys.Length && _checks.TryGetValue(_keys[i], out var c) ? c : null;

        void Update()
        {
            if (Level == null || EditorApplication.timeSinceStartup < _checkAt) return;
            // câu đang xem trước, mỗi nhịp một câu để cửa sổ không khựng
            int todo = CheckOf(_index) == null && _index < _keys.Length ? _index : -1;
            for (int i = 0; todo < 0 && i < _keys.Length; i++) if (CheckOf(i) == null) todo = i;
            if (todo < 0) return;
            if (_checks.Count > 300) _checks.Clear();
            _checks[_keys[todo]] = PRLevelEdit.Check(Slots()[todo].p, LiveBudget);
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
            if (ReadFile(_number) != _diskText &&
                !EditorUtility.DisplayDialog("Level Editor", PathOf(_number) + " đã đổi từ bên ngoài sau khi bạn mở.\nGhi đè bằng bản đang sửa?", "Ghi đè", "Huỷ")) return false;

            var old = new HashSet<string>();
            var saved = JsonUtility.FromJson<PRLevelData>(_savedText);
            if (saved != null) foreach (var b in saved.buildings) foreach (var f in b.floors) foreach (var p in f.puzzles) old.Add(PRJsonWriter.Write(p));

            var bad = new List<string>();
            Undo.RecordObject(_doc, "Lưu màn");
            foreach (var s in Slots())
            {
                if (old.Contains(PRJsonWriter.Write(s.p))) continue;   // câu không sửa: giữ nguyên lời giải trong file
                var c = PRLevelEdit.Finish(s.p, SaveBudget);
                if (!c.Ok) bad.Add(Title(s) + ": " + c.errors[0]);
            }
            PRLevelEdit.Renumber(Level);
            Changed();
            if (ask && bad.Count > 0 &&
                !EditorUtility.DisplayDialog("Level Editor", "Còn câu đố chưa chơi được:\n\n" + string.Join("\n", bad) + "\n\nVẫn lưu?", "Vẫn lưu", "Quay lại sửa")) return false;

            var text = PRJsonWriter.Write(Level);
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
            if (hasUnsavedChanges && !Save(true)) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(FLPaths.GamePlayScene, OpenSceneMode.Single);
            SessionState.SetString(PRGameController.EditorTestKey, _number + ":" + _index);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void HookPlayMode()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s != PlayModeStateChange.EnteredEditMode || SessionState.GetString(PRGameController.EditorTestKey, "") == "") return;
                SessionState.EraseString(PRGameController.EditorTestKey);
                if (HasOpenInstances<PRLevelEditorWindow>()) FocusWindowIfItsOpen<PRLevelEditorWindow>();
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
            float h = position.height - TopH;
            GUILayout.BeginArea(new Rect(0f, TopH, LeftW, h)); DrawPalette(); GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(position.width - RightW, TopH, RightW, h)); DrawRight(); GUILayout.EndArea();
            if (Level == null) return;
            DrawBoard(new Rect(LeftW, TopH, position.width - LeftW - RightW, h));
        }

        string Title(Slot s)
        {
            string t = Level.buildings.Count > 1 ? "Toà " + s.b.index + " · " : "";
            return t + (s.f.puzzles.Count > 1 ? "Lượt " + s.p.turn : "Tầng " + s.f.floor + "/" + s.f.floorCount);
        }

        void DrawTop()
        {
            var slots = Slots();
            GUILayout.BeginArea(new Rect(0f, 0f, position.width, TopH));
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int cur = Array.IndexOf(_numbers, _number);
                using (new EditorGUI.DisabledScope(cur <= 0))
                    if (GUILayout.Button("◀", EditorStyles.toolbarButton, GUILayout.Width(26))) TryOpen(_numbers[cur - 1]);
                int pick = EditorGUILayout.Popup(cur, _names, EditorStyles.toolbarPopup, GUILayout.Width(230));
                if (pick != cur && pick >= 0) TryOpen(_numbers[pick]);
                using (new EditorGUI.DisabledScope(cur < 0 || cur >= _numbers.Length - 1))
                    if (GUILayout.Button("▶", EditorStyles.toolbarButton, GUILayout.Width(26))) TryOpen(_numbers[cur + 1]);
                GUILayout.Space(8);
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                {
                    if (GUILayout.Button(hasUnsavedChanges ? "● Lưu" : "Đã lưu", EditorStyles.toolbarButton, GUILayout.Width(60))) Save(true);
                    if (GUILayout.Button("Bỏ thay đổi", EditorStyles.toolbarButton, GUILayout.Width(80)) &&
                        EditorUtility.DisplayDialog("Level Editor", "Nạp lại màn " + _number + " từ file, bỏ mọi thay đổi chưa lưu?", "Bỏ thay đổi", "Huỷ")) Open(_number);
                }
                GUILayout.Label(_hint, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("▶ CHƠI THỬ TỪ CÂU NÀY", EditorStyles.toolbarButton, GUILayout.Width(180))) { PlayTest(); GUIUtility.ExitGUI(); }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    var c = CheckOf(i);
                    string mark = c == null ? "… " : !c.Ok ? "✕ " : c.warnings.Count > 0 ? "▲ " : "✓ ";
                    if (GUILayout.Toggle(i == _index, mark + Title(slots[i]), EditorStyles.miniButton, GUILayout.Height(22)) && i != _index)
                    {
                        _index = i; _selE = _selH = -1;
                        Reselect();
                    }
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("+ Trống", EditorStyles.miniButton)) InsertPuzzle(PRLevelEdit.NewPuzzle(Level.gridSize));
                using (new EditorGUI.DisabledScope(Puzzle == null))
                    if (GUILayout.Button("+ Nhân bản", EditorStyles.miniButton)) InsertPuzzle(JsonUtility.FromJson<PRPuzzleData>(JsonUtility.ToJson(Puzzle)));
                using (new EditorGUI.DisabledScope(slots.Count < 2))
                    if (GUILayout.Button("Xoá câu", EditorStyles.miniButton))
                    {
                        var s = slots[_index];
                        _selE = _selH = -1;
                        Edit("Xoá câu đố", () => s.f.puzzles.Remove(s.p));
                    }
                if (GUILayout.Button("Màn", EditorStyles.miniButton)) { _selE = _selH = -1; }
            }
            GUILayout.EndArea();
        }

        void InsertPuzzle(PRPuzzleData p)
        {
            Edit("Thêm câu đố", () =>
            {
                var slots = Slots();
                if (slots.Count == 0)
                {
                    var nb = new PRBuildingData(); var nf = new PRFloorData();
                    nf.puzzles.Add(p); nb.floors.Add(nf); Level.buildings.Add(nb);
                    return;
                }
                var s = slots[_index];
                // màn 1–4: các lượt chung một tầng; từ màn 5: mỗi câu một tầng
                if (s.f.puzzles.Count > 1 || Level.gridSize <= 3) s.f.puzzles.Insert(s.f.puzzles.IndexOf(s.p) + 1, p);
                else
                {
                    var nf = new PRFloorData(); nf.puzzles.Add(p);
                    s.b.floors.Insert(s.b.floors.IndexOf(s.f) + 1, nf);
                }
                _index++;
                _selE = _selH = -1;
            });
        }

        // ------------------------------------------------------------------ mảnh

        struct Item { public string label, kind, arg; public bool rot; }

        static readonly Item[] Items =
        {
            new Item { label = "Khớp thẳng · xoay", kind = PRKinds.Joint, arg = "I", rot = true },
            new Item { label = "Khớp L · xoay", kind = PRKinds.Joint, arg = "L", rot = true },
            new Item { label = "Khớp T · xoay", kind = PRKinds.Joint, arg = "T", rot = true },
            new Item { label = "Khớp thẳng · cố định", kind = PRKinds.Joint, arg = "I" },
            new Item { label = "Khớp L · cố định", kind = PRKinds.Joint, arg = "L" },
            new Item { label = "Khớp T · cố định", kind = PRKinds.Joint, arg = "T" },
            new Item { label = "Đầu bịt", kind = PRKinds.Cap, arg = "" },
            new Item { label = "Bình gas", kind = PRKinds.TankMid, arg = PRIds.Gas },
            new Item { label = "Bình xăng", kind = PRKinds.TankMid, arg = PRIds.Xang },
            new Item { label = "Bình xà bông", kind = PRKinds.TankMid, arg = PRIds.Soap },
            new Item { label = "Khách giữa tầng", kind = PRKinds.CustomerMid, arg = "cust_plant" },
        };

        void DrawPalette()
        {
            GUILayout.Label("Mảnh", EditorStyles.boldLabel);
            if (GUILayout.Toggle(_tool < 0, "Chọn / kéo (Esc)", "Button")) _tool = -1;
            for (int i = 0; i < Items.Length; i++)
                if (GUILayout.Toggle(_tool == i, Items[i].label, "Button")) _tool = i;
                else if (_tool == i) _tool = -1;
            GUILayout.Space(8);
            GUILayout.Label("• Chọn mảnh rồi bấm ô trống để đặt.\n• Kéo từ miệng ống này sang miệng kia để nối ống.\n• Kéo mảnh để dời, thả lên mảnh khác để đổi chỗ.\n• Chuột phải hoặc R: xoay.\n• Delete: xoá.\n• Ctrl+Z / Ctrl+Y.",
                EditorStyles.wordWrappedMiniLabel);
        }

        // ------------------------------------------------------------------ thuộc tính

        static readonly string[] ShapeIds = { "I", "L", "T" }, ShapeNames = { "Thẳng", "L", "T" };
        static readonly string[] TankIds = { PRIds.Gas, PRIds.Xang, PRIds.Soap }, TankNames = { "Gas", "Xăng", "Xà bông" };
        static readonly string[] CornerIds = { "", PRIds.Gas, PRIds.Xang, PRIds.Soap }, CornerNames = { "Không có", "Gas", "Xăng", "Xà bông" };
        static readonly string[] ValveIds = { "", PRIds.ValveLocked, PRIds.ValveDecoy }, ValveNames = { "Không van", "Van khoá sẵn", "Bình mồi (van mở)" };

        static string Pick(string label, string cur, string[] ids, string[] names)
        {
            int i = EditorGUILayout.Popup(label, Array.IndexOf(ids, cur), names);
            return i >= 0 ? ids[i] : cur;
        }

        static string PickCustomer(string label, string cur, bool allowMix)
        {
            var l = new List<PRCustomerTable.Entry>();
            foreach (var c in PRCustomerTable.All) if (allowMix || c.recipe.Length == 1) l.Add(c);
            return Pick(label, cur, l.ConvertAll(c => c.id).ToArray(),
                l.ConvertAll(c => c.name + " (" + string.Join(" + ", Array.ConvertAll(c.recipe, PRLevelEdit.LiquidName)) + ")").ToArray());
        }

        void DrawRight()
        {
            _rightScroll = EditorGUILayout.BeginScrollView(_rightScroll);
            float lw = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 110f;
            var p = Puzzle;
            if (p != null && _selE >= 0) DrawElement(p, p.elements[_selE]);
            else if (p != null && _selH >= 0) DrawHose(p, p.hoses[_selH]);
            else
            {
                if (p != null) DrawPuzzle(p);
                DrawLevel();
            }
            GUILayout.Space(10);
            if (p != null) DrawCheck(p);
            EditorGUIUtility.labelWidth = lw;
            EditorGUILayout.EndScrollView();
        }

        static string NameOf(PRElementData e)
        {
            switch (e.kind)
            {
                case PRKinds.Joint: return "Khớp " + e.shape;
                case PRKinds.Cap: return "Đầu bịt";
                case PRKinds.Tub: return "Bồn nước";
                case PRKinds.TankCorner: return "Bình góc " + PRLevelEdit.LiquidName(e.liquid);
                case PRKinds.TankMid: return "Bình " + PRLevelEdit.LiquidName(e.liquid);
                default:
                    var c = Array.Find(PRCustomerTable.All, x => x.id == e.customerId);
                    return c != null ? c.name : e.customerId;
            }
        }

        static string Where(PRElementData e) => e.col >= 0 ? " (cột " + (e.col + 1) + ", hàng " + (e.row + 1) + ")" : "";

        void DrawElement(PRPuzzleData p, PRElementData e)
        {
            GUILayout.Label(NameOf(e) + Where(e), EditorStyles.boldLabel);
            switch (e.kind)
            {
                case PRKinds.Joint:
                {
                    EditorGUI.BeginChangeCheck();
                    string sh = Pick("Hình", e.shape, ShapeIds, ShapeNames);
                    bool rot = EditorGUILayout.Toggle("Xoay được", e.rotatable);
                    if (EditorGUI.EndChangeCheck()) Edit("Đổi khớp", () => PRLevelEdit.SetJoint(p, e.id, sh, rot));
                    break;
                }
                case PRKinds.Tub: DrawTub(p); break;
                case PRKinds.TankCorner: DrawCorner(p); break;
                case PRKinds.TankMid:
                {
                    string q = Pick("Chất", e.liquid, TankIds, TankNames);
                    if (q != e.liquid) Edit("Đổi chất", () => e.liquid = q);
                    break;
                }
                case PRKinds.Customer:
                case PRKinds.CustomerMid:
                {
                    string c = PickCustomer("Khách", e.customerId, e.kind == PRKinds.Customer);
                    if (c != e.customerId) Edit("Đổi khách", () => PRLevelEdit.SetCustomer(e, c));
                    if (e.kind == PRKinds.Customer)
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            if (GUILayout.Button("◀ Sang trái")) Edit("Đổi chỗ khách", () => PRLevelEdit.ShiftCustomer(p, e.id, -1));
                            if (GUILayout.Button("Sang phải ▶")) Edit("Đổi chỗ khách", () => PRLevelEdit.ShiftCustomer(p, e.id, 1));
                        }
                    break;
                }
            }
            if (PRLevelEdit.CanTurn(e) && GUILayout.Button("Xoay góc lúc vào tầng (R)")) Edit("Xoay", () => PRLevelEdit.Turn(p, e.id));
            if (GUILayout.Button("Xoá (Delete)")) DeleteSelected();
        }

        void DrawTub(PRPuzzleData p)
        {
            var tub = PRLevelEdit.First(p, PRKinds.Tub);
            int cur = tub == null ? 0 : tub.ports.Count;
            int taps = EditorGUILayout.Popup("Bồn nước", cur, new[] { "Không có", "1 vòi", "2 vòi" });
            if (taps != cur) Edit("Đổi bồn", () => { PRLevelEdit.SetTub(p, taps); _selE = -1; });
        }

        void DrawCorner(PRPuzzleData p)
        {
            var t = PRLevelEdit.First(p, PRKinds.TankCorner);
            string l0 = t != null ? t.liquid : "", v0 = t != null ? t.valve : "";
            string l = Pick("Bình góc phải", l0, CornerIds, CornerNames), v = v0;
            if (t != null) v = Pick("Van bình góc", v0, ValveIds, ValveNames);
            if (l != l0 || v != v0) Edit("Đổi bình góc", () => { PRLevelEdit.SetCorner(p, l, v); _selE = -1; });
        }

        void DrawHose(PRPuzzleData p, PRHoseData h)
        {
            GUILayout.Label("Ống " + (h.id + 1), EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Gốc", NameOf(p.elements[h.anchorElement]) + Where(p.elements[h.anchorElement]));
            EditorGUILayout.LabelField("Đích dự kiến", h.solvedPlugElement >= 0 ? NameOf(p.elements[h.solvedPlugElement]) + Where(p.elements[h.solvedPlugElement]) : "(không dùng)");
            float r = EditorGUILayout.Slider("Tầm kéo (ô)", h.reach, 0.3f, 3f);
            if (!Mathf.Approximately(r, h.reach)) Edit("Đổi tầm ống", () => h.reach = (float)Math.Round(r, 2));
            if (GUILayout.Button("Vừa khít tới đích")) Edit("Đổi tầm ống", () => h.reach = PRLevelEdit.FitReach(p, h, true));

            if (_engine != null)
            {
                var board = _engine.Board;
                var s0 = PRBoardState.Initial(p);
                var refs = new List<PRPortRef> { new PRPortRef(-1, -1) };
                var names = new List<string> { "Không cắm sẵn" };
                int cur = 0;
                for (int e = 0; e < p.elements.Count; e++)
                    for (int q = 0; q < board.PortCount(e); q++)
                    {
                        bool isCur = h.plugElement == e && h.plugPort == q;
                        if (!isCur && !board.CanPlug(h.id, e, q, s0)) continue;
                        if (isCur) cur = refs.Count;
                        refs.Add(new PRPortRef(e, q));
                        names.Add(NameOf(p.elements[e]) + Where(p.elements[e]) + " · miệng " + DirName(PRGeometry.PortDir(p.elements[e], q, p.elements[e].rot)) +
                                  (h.solvedPlugElement == e && h.solvedPlugPort == q ? " · đúng đích" : ""));
                    }
                int i = EditorGUILayout.Popup("Lúc vào tầng", cur, names.ToArray());
                if (i != cur) Edit("Cắm sẵn", () => PRLevelEdit.SetPreplug(p, h.id, refs[i].element, refs[i].port));
                if (h.wrongPreplug) EditorGUILayout.HelpBox("Ống cắm nhầm sẵn (bẫy).", MessageType.None);
            }
            if (GUILayout.Button("Xoá (Delete)")) DeleteSelected();
        }

        static string DirName(int d) => d == PRDir.E ? "phải" : d == PRDir.N ? "trên" : d == PRDir.W ? "trái" : "dưới";

        void DrawPuzzle(PRPuzzleData p)
        {
            GUILayout.Label("Câu đố " + p.id, EditorStyles.boldLabel);
            DrawTub(p);
            DrawCorner(p);
            using (new EditorGUI.DisabledScope(p.elements.FindAll(e => e.kind == PRKinds.Customer).Count >= PRLevelEdit.MaxTopCustomers))
                if (GUILayout.Button("+ Khách khung trên")) Edit("Thêm khách", () => _selE = PRLevelEdit.AddTopCustomer(p, "cust_fishtank").id);
            EditorGUI.BeginChangeCheck();
            string sit = EditorGUILayout.DelayedTextField("Tình huống", p.situation);
            string card = EditorGUILayout.DelayedTextField("Thẻ hướng dẫn", p.ftueText);
            if (EditorGUI.EndChangeCheck()) Edit("Đổi chữ", () => { p.situation = sit; p.ftueText = card; });
            GUILayout.Space(8);
        }

        void DrawLevel()
        {
            var l = Level;
            GUILayout.Label("Màn " + l.number, EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.DelayedTextField("Tên", l.name);
            string diff = EditorGUILayout.DelayedTextField("Độ khó", l.difficulty);
            float time = Mathf.Max(1f, EditorGUILayout.DelayedFloatField("Thời gian (giây)", l.timeSec));
            float s3 = EditorGUILayout.DelayedFloatField("3 sao khi còn ≥", l.star3TimeLeft);
            float s2 = EditorGUILayout.DelayedFloatField("2 sao khi còn ≥", l.star2TimeLeft);
            bool boss = EditorGUILayout.Toggle("Màn trùm", l.boss);
            if (EditorGUI.EndChangeCheck())
                Edit("Đổi thông tin màn", () =>
                {
                    // đổi thời gian thì hai mốc sao đi theo tỉ lệ GDD
                    if (!Mathf.Approximately(time, l.timeSec)) { s3 = PRLevelRules.DefaultStar3(time); s2 = PRLevelRules.DefaultStar2(time); }
                    l.name = name; l.difficulty = diff; l.timeSec = time; l.star3TimeLeft = s3; l.star2TimeLeft = s2; l.boss = boss;
                });
            EditorGUILayout.LabelField("Lưới", l.gridSize + " × " + l.gridSize);
        }

        void DrawCheck(PRPuzzleData p)
        {
            GUILayout.Label("Kiểm tra", EditorStyles.boldLabel);
            var c = CheckOf(_index);
            if (c == null) { EditorGUILayout.HelpBox("Đang kiểm tra…", MessageType.None); return; }
            foreach (var m in c.errors) EditorGUILayout.HelpBox(m, MessageType.Error);
            foreach (var m in c.warnings) EditorGUILayout.HelpBox(m, MessageType.Warning);
            if (!c.Ok || c.solve == null) return;
            var st = c.solve.steps;
            string gdd = p.gddSteps != null && p.gddSteps.total > 0 ? "\nGDD: " + p.gddSteps.total + " bước" : "";
            EditorGUILayout.HelpBox("Giải được: " + st.total + " bước (xoay " + st.rotate + ", cắm " + st.plug + ", rút " + st.unplug + ", van " + st.valve + ")" + gdd, MessageType.Info);
            int step = EditorGUILayout.IntSlider("Xem lời giải", _step, 0, c.solve.actions.Count);
            if (step != _step) ShowStep(p, c.solve.actions, step);
        }

        void ShowStep(PRPuzzleData p, List<PRActionData> actions, int step)
        {
            _step = step;
            _engine = new PRPuzzleEngine(p);
            for (int i = 0; i < step && i < actions.Count; i++) _engine.Apply(actions[i]);
            Repaint();
        }

        void DeleteSelected()
        {
            var p = Puzzle;
            if (p == null) return;
            int e = _selE, h = _selH;
            _selE = _selH = -1;
            if (e >= 0) Edit("Xoá mảnh", () => PRLevelEdit.Remove(p, e));
            else if (h >= 0) Edit("Xoá ống", () => PRLevelEdit.RemoveHose(p, h));
        }

        // ------------------------------------------------------------------ bàn chơi: toạ độ

        float _k = 100f; Vector2 _o;

        Vector2 G(float x, float y) => new Vector2(_o.x + x * _k, _o.y - y * _k);
        Vector2 ToBoard(Vector2 g) => new Vector2((g.x - _o.x) / _k, (_o.y - g.y) / _k);
        Rect Box(float cx, float cy, float w, float h) { var c = G(cx, cy); return new Rect(c.x - w * _k / 2f, c.y - h * _k / 2f, w * _k, h * _k); }

        Vector2 PortPos(int e, int port) { _engine.GetPortPosition(e, port, out float x, out float y); return new Vector2(x, y); }

        Rect HitBox(PRPuzzleData p, PRElementData e)
        {
            switch (e.kind)
            {
                case PRKinds.Tub: return Box(e.x, -0.63f, 0.6f, 0.7f);
                case PRKinds.TankCorner: return Box(e.x, -0.68f, 0.5f, 0.6f);
                case PRKinds.Customer:
                    float w = CustomerW(p);
                    return Box(e.x, p.gridSize + 0.6f + w * 0.375f, w, w * 0.75f);
                default: return Box(e.x, e.y, 0.9f, 0.9f);
            }
        }

        static float CustomerW(PRPuzzleData p) =>
            Mathf.Min(1.45f, 0.88f * p.gridSize / Mathf.Max(1, p.elements.FindAll(e => e.kind == PRKinds.Customer).Count));

        // ------------------------------------------------------------------ bàn chơi: vẽ

        void DrawBoard(Rect area)
        {
            GUI.BeginGroup(area);
            var local = new Rect(0f, 0f, area.width, area.height);
            EditorGUI.DrawRect(local, new Color(0.80f, 0.77f, 0.88f));
            var p = Puzzle;
            if (p == null || _engine == null)
            {
                GUI.Label(new Rect(20, 20, area.width - 40, 60), p == null ? "Màn chưa có câu đố nào. Bấm + Trống." : "Dữ liệu câu đố hỏng, xem phần Kiểm tra.");
                GUI.EndGroup();
                return;
            }
            int n = p.gridSize;
            _k = Mathf.Min(area.width / (n + 0.8f), area.height / (n + 3.1f));
            _o = new Vector2((area.width - n * _k) / 2f, area.height - 1.25f * _k);
            _mouse = Event.current.mousePosition;

            if (Event.current.type == EventType.Repaint) PaintBoard(p, local);
            HandleBoard(p, local);
            GUI.EndGroup();
        }

        void PaintBoard(PRPuzzleData p, Rect local)
        {
            int n = p.gridSize;
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    EditorGUI.DrawRect(Box(c + 0.5f, r + 0.5f, 0.97f, 0.97f), new Color(1f, 1f, 1f, 0.28f));
            EditorGUI.DrawRect(new Rect(0f, G(0f, -0.97f).y, local.width, 0.12f * _k), new Color(0.62f, 0.48f, 0.42f));
            if (_drag == Drag.Element || _tool >= 0)
            {
                var b = ToBoard(_mouse);
                int c = Mathf.FloorToInt(b.x), r = Mathf.FloorToInt(b.y);
                if (c >= 0 && r >= 0 && c < n && r < n) EditorGUI.DrawRect(Box(c + 0.5f, r + 0.5f, 0.97f, 0.97f), new Color(1f, 0.85f, 0.2f, 0.45f));
            }
            foreach (var e in p.elements) PaintElement(p, e);
            for (int h = 0; h < p.hoses.Count; h++) PaintHose(p, h);
            PaintPorts(p);
            foreach (var l in _engine.Flow.leaks)
            {
                var g = G(l.x, l.y);
                GUI.Label(new Rect(g.x + 4f, g.y - 24f, 20f, 22f), "!", LeakStyle);
            }
            if (_selE >= 0 && _selE < p.elements.Count) Outline(HitBox(p, p.elements[_selE]), new Color(1f, 0.55f, 0f));
            if (_drag == Drag.Hose)
            {
                Handles.color = new Color(1f, 0.4f, 0f);
                var a = PortPos(_dragE, _dragP);
                Handles.DrawAAPolyLine(5f, G(a.x, a.y), _mouse);
            }
            if (_step > 0) GUI.Label(new Rect(8f, 6f, 420f, 20f), "Đang xem lời giải, bước " + _step + ". Bấm vào bàn để quay lại sửa.", EditorStyles.boldLabel);
        }

        static GUIStyle s_leak, s_name;
        static GUIStyle LeakStyle => s_leak ?? (s_leak = new GUIStyle(EditorStyles.boldLabel) { fontSize = 18, normal = { textColor = Color.red } });
        static GUIStyle NameStyle => s_name ?? (s_name = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.15f, 0.1f, 0.3f) } });

        static void Outline(Rect r, Color c)
        {
            const float t = 2f;
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, t), c); EditorGUI.DrawRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, t, r.height), c); EditorGUI.DrawRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        Color LiquidColor(int mask)
        {
            Color sum = Color.clear; int k = 0;
            for (int i = 0; i < PRIds.Liquids.Length; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var d = _liquids ? _liquids.Find(PRIds.Liquids[i]) : null;
                sum += d ? d.color : Color.magenta; k++;
            }
            return k > 0 ? sum / k : Color.clear;
        }

        // Ảnh game: PPU 140, 2 unit = 1 ô → 280 px / ô. Xoay sẵn theo bội 90° nên không cần xoay ma trận GUI.
        const float PxPerCell = 280f;
        static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>();

        /// <summary>PNG trong Sprites/PlumberRush2D, xoay ccw × 90° ngược chiều kim đồng hồ. null nếu thiếu file.</summary>
        static Texture2D Tex(string rel, int ccw = 0)
        {
            string key = rel + "#" + ccw;
            if (s_tex.TryGetValue(key, out var t) && t) return t;
            string path = FLPaths.SpritesPR + "/" + rel;
            if (!File.Exists(path)) return null;
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.LoadImage(File.ReadAllBytes(path));
            for (int i = 0; i < ccw; i++)
            {
                int w = t.width, h = t.height;
                var a = t.GetPixels32(); var b = new Color32[a.Length];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b[x * h + (h - 1 - y)] = a[y * w + x];
                t.Reinitialize(h, w);
                t.SetPixels32(b);
            }
            t.wrapMode = TextureWrapMode.Clamp;
            t.Apply();
            s_tex[key] = t;
            return t;
        }

        /// <summary>Vẽ PNG với pivot (px, py chuẩn hoá, gốc dưới trái) đặt tại (x, y) của bàn, đúng cỡ trong game × scale.</summary>
        void Sprite(string rel, float px, float py, float x, float y, int ccw, Color tint, float scale = 1f)
        {
            ccw = PRDir.Mod4(ccw);
            var t = Tex(rel, ccw);
            if (!t) return;
            for (int i = 0; i < ccw; i++) { float o = px; px = 1f - py; py = o; }
            float w = t.width / PxPerCell * _k * scale, h = t.height / PxPerCell * _k * scale;
            var g = G(x, y);
            GUI.DrawTexture(new Rect(g.x - px * w, g.y - (1f - py) * h, w, h), t, ScaleMode.StretchToFill, true, 0f, tint, 0f, 0f);
        }

        void Fit(string rel, Rect r)
        {
            var t = Tex(rel);
            if (t) GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
        }

        /// <summary>Ống thẳng ngang / dọc từ a tới b, có nước nếu mask ≠ 0.</summary>
        void Pipe(float ax, float ay, float bx, float by, int mask)
        {
            bool vertical = Mathf.Abs(by - ay) > Mathf.Abs(bx - ax);
            var a = G(ax, ay); var b = G(bx, by);
            float th = 0.2f * _k;
            Rect R(float t) => vertical
                ? new Rect(a.x - t / 2f, Mathf.Min(a.y, b.y), t, Mathf.Abs(a.y - b.y))
                : new Rect(Mathf.Min(a.x, b.x), a.y - t / 2f, Mathf.Abs(a.x - b.x), t);
            var tex = Tex("Pipe/Basic/pipe_straight.png", vertical ? 1 : 0);
            if (tex) GUI.DrawTexture(R(th), tex, ScaleMode.StretchToFill, true);
            if (mask != 0) EditorGUI.DrawRect(R(th * 0.62f), LiquidColor(mask));
        }

        void PaintElement(PRPuzzleData p, PRElementData e)
        {
            int rot = _engine.State.rot[e.id], mask = _engine.Flow.elementLiquid[e.id];
            switch (e.kind)
            {
                case PRKinds.Joint:
                    if (e.shape == "L")
                    {
                        Sprite("_Generated/pipe_elbow_short.png", 0.7409f, 0.7546f, e.x, e.y, 2 - rot, Color.white);
                        if (mask != 0) Sprite("_Generated/pipe_elbow_short_fill.png", 0.7409f, 0.7546f, e.x, e.y, 2 - rot, LiquidColor(mask));
                    }
                    else if (e.shape == "T")
                    {
                        Sprite("_Generated/joint_tee_short.png", 0.5f, 0.7523f, e.x, e.y, -rot, Color.white);
                        if (mask != 0) Sprite("_Generated/joint_tee_short_fill.png", 0.5f, 0.7523f, e.x, e.y, -rot, LiquidColor(mask));
                    }
                    else
                    {
                        Vector2 a = PortPos(e.id, 0), b = PortPos(e.id, 1);
                        Pipe(a.x, a.y, b.x, b.y, mask);
                    }
                    break;
                case PRKinds.Cap:
                    var q = PortPos(e.id, 0);
                    Pipe(q.x, q.y, e.x, e.y, mask);
                    Sprite("Pipe/Basic/end_cap.png", 0.5f, 0.5f, e.x, e.y, -rot, Color.white);
                    break;
                case PRKinds.TankMid:
                    Pipe(e.x, e.y, e.x, e.y - PRGeometry.ArmLen, mask);
                    Fit("Source/tank_mid_" + e.liquid + ".png", Box(e.x, e.y + 0.13f, 0.6f, 0.6f));
                    break;
                case PRKinds.CustomerMid:
                    Pipe(e.x, e.y + PRGeometry.ArmLen, e.x, e.y, mask);
                    PaintCustomer(e, Box(e.x, e.y - 0.14f, 0.8f, 0.6f));
                    break;
                case PRKinds.Customer:
                    Pipe(e.x, p.gridSize + PRGeometry.CustomerInletY, e.x, p.gridSize + 0.62f, mask);
                    PaintCustomer(e, HitBox(p, e));
                    break;
                case PRKinds.Tub:
                    float ty = PRGeometry.BottomY + 0.25f, rx = e.x + PRGeometry.TubOutDx;
                    Pipe(e.x + 0.2f, ty, rx - 0.27f, ty, mask);
                    Sprite("_Generated/pipe_elbow_short.png", 0.7409f, 0.7546f, rx, ty, -1, Color.white);
                    if (mask != 0) Sprite("_Generated/pipe_elbow_short_fill.png", 0.7409f, 0.7546f, rx, ty, -1, LiquidColor(mask));
                    if (e.ports.Count > 1) Pipe(e.x, -0.5f, e.x, PRGeometry.BottomY + PRGeometry.TubTopDy, mask);
                    Fit("Source/tub_body.png", HitBox(p, e));
                    break;
                case PRKinds.TankCorner:
                    Pipe(e.x, -0.5f, e.x, PRGeometry.CornerPortY, mask);
                    Fit("Source/tank_corner_" + e.liquid + ".png", HitBox(p, e));
                    if (!string.IsNullOrEmpty(e.valve))
                        Fit(_engine.State.valveOpen[e.id] ? "Pipe/Mechanic/valve_open.png" : "Pipe/Mechanic/valve_closed.png", Box(e.valveX, e.valveY, 0.3f, 0.3f));
                    break;
            }
            for (int i = 0; i < e.ports.Count; i++)
            {
                var m = PortPos(e.id, i);
                Sprite("Pipe/Basic/pipe_mouth.png", 0.8f, 0.5f, m.x, m.y, _engine.GetPortDir(e.id, i), Color.white);
            }
            if (e.kind == PRKinds.Joint && e.rotatable) Fit("Pipe/Mechanic/rotate_knob.png", Box(e.x, e.y, 0.32f, 0.32f));
        }

        void PaintCustomer(PRElementData e, Rect r)
        {
            bool fed = _engine.Flow.fedCustomers.Contains(e.id);
            Fit("Customer/" + e.customerId + "/body.png", r);
            Fit("Customer/" + e.customerId + (fed ? "/face_happy.png" : "/face_waiting.png"), new Rect(r.center.x - r.width * 0.15f, r.center.y, r.width * 0.3f, r.height * 0.4f));
            // dải màu = các chất khách cần
            for (int i = 0; i < e.recipe.Count; i++)
                EditorGUI.DrawRect(new Rect(r.x + r.width * i / e.recipe.Count, r.yMax - 5f, r.width / e.recipe.Count, 5f), LiquidColor(PRIds.LiquidBit(e.recipe[i])));
            GUI.Label(new Rect(r.x, r.y - 15f, r.width, 15f), NameOf(e), NameStyle);
        }

        /// <summary>Đường cong của ống h ở trạng thái đang xem (đơn vị GUI).</summary>
        void HoseCurve(PRPuzzleData p, int h, out Vector2 a, out Vector2 b, out Vector2 ta, out Vector2 tb)
        {
            var hd = p.hoses[h];
            _engine.GetHoseAnchorPosition(h, out float ax, out float ay);
            _engine.GetHoseEyePosition(h, out float bx, out float by);
            int da = _engine.GetPortDir(hd.anchorElement, hd.anchorPort);
            float len = Mathf.Max(0.15f, Vector2.Distance(new Vector2(ax, ay), new Vector2(bx, by)) * 0.4f);
            a = G(ax, ay); b = G(bx, by);
            ta = G(ax + PRDir.Dx(da) * len, ay + PRDir.Dy(da) * len);
            int e = _engine.State.eyeElement[h];
            if (e < 0) { tb = b; return; }
            int db = _engine.GetPortDir(e, _engine.State.eyePort[h]);
            tb = G(bx + PRDir.Dx(db) * len, by + PRDir.Dy(db) * len);
        }

        void PaintHose(PRPuzzleData p, int h)
        {
            var hd = p.hoses[h];
            HoseCurve(p, h, out var a, out var b, out var ta, out var tb);
            bool plugged = _engine.State.eyeElement[h] >= 0;
            var skin = hd.preplugged ? new Color(0.55f, 0.36f, 0.86f) : new Color(0.25f, 0.68f, 0.32f);
            float w = 0.13f * _k;
            if (h == _selH) Handles.DrawBezier(a, b, ta, tb, new Color(1f, 0.55f, 0f), null, w + 7f);
            Handles.DrawBezier(a, b, ta, tb, skin, null, w);
            int mask = _engine.Flow.hoseLiquid[h];
            if (mask != 0) Handles.DrawBezier(a, b, ta, tb, LiquidColor(mask), null, w * 0.45f);
            if (plugged) return;
            Handles.color = skin;
            Handles.DrawSolidDisc(b, Vector3.forward, 0.08f * _k);
            if (hd.solvedPlugElement < 0) return;
            var t = PortPos(hd.solvedPlugElement, hd.solvedPlugPort);
            Handles.DrawDottedLine(b, G(t.x, t.y), 4f);
            if (h != _selH) return;
            _engine.GetHoseAnchorPosition(h, out float ax, out float ay);
            Handles.DrawWireDisc(G(ax, ay), Vector3.forward, hd.reach * _k);
        }

        void PaintPorts(PRPuzzleData p)
        {
            bool over = PortAt(p, _mouse, out int he, out int hp);
            for (int e = 0; e < p.elements.Count; e++)
                for (int q = 0; q < p.elements[e].ports.Count; q++)
                {
                    var b = PortPos(e, q); var g = G(b.x, b.y);
                    bool hot = over && he == e && hp == q;
                    Handles.color = hot ? new Color(1f, 0.4f, 0f) : new Color(0.1f, 0.1f, 0.25f, 0.55f);
                    Handles.DrawSolidDisc(g, Vector3.forward, hot ? 0.09f * _k : 0.035f * _k);
                }
        }

        // ------------------------------------------------------------------ bàn chơi: chuột + phím

        bool PortAt(PRPuzzleData p, Vector2 g, out int e, out int port)
        {
            e = port = -1;
            float best = 0.12f * _k;
            for (int i = 0; i < p.elements.Count; i++)
                for (int q = 0; q < p.elements[i].ports.Count; q++)
                {
                    var b = PortPos(i, q);
                    float d = Vector2.Distance(G(b.x, b.y), g);
                    if (d < best) { best = d; e = i; port = q; }
                }
            return e >= 0;
        }

        int ElementAt(PRPuzzleData p, Vector2 g)
        {
            for (int i = p.elements.Count - 1; i >= 0; i--) if (HitBox(p, p.elements[i]).Contains(g)) return i;
            return -1;
        }

        int HoseAt(PRPuzzleData p, Vector2 g)
        {
            int best = -1; float bd = 0.09f * _k;
            for (int h = 0; h < p.hoses.Count; h++)
            {
                HoseCurve(p, h, out var a, out var b, out var ta, out var tb);
                float d = HandleUtility.DistancePointBezier(g, a, b, ta, tb);
                if (d < bd) { bd = d; best = h; }
            }
            return best;
        }

        void HandleBoard(PRPuzzleData p, Rect local)
        {
            var ev = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (ev.GetTypeForControl(id))
            {
                case EventType.MouseMove: Repaint(); break;

                case EventType.MouseDown when local.Contains(ev.mousePosition):
                    GUIUtility.keyboardControl = 0;
                    _hint = "";
                    if (_step > 0) { Reselect(); ev.Use(); Repaint(); break; }
                    if (ev.button == 1)
                    {
                        int t = ElementAt(p, ev.mousePosition);
                        if (t >= 0) { Select(t, -1); if (PRLevelEdit.CanTurn(p.elements[t])) Edit("Xoay", () => PRLevelEdit.Turn(p, t)); }
                        ev.Use();
                        break;
                    }
                    if (ev.button != 0) break;
                    Press(p, ev.mousePosition);
                    if (_drag != Drag.None) GUIUtility.hotControl = id;
                    ev.Use();
                    Repaint();
                    break;

                case EventType.MouseDrag when GUIUtility.hotControl == id: ev.Use(); Repaint(); break;

                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    var d = _drag;
                    _drag = Drag.None;
                    Release(p, d, ev.mousePosition);
                    ev.Use();
                    Repaint();
                    break;

                case EventType.KeyDown when !EditorGUIUtility.editingTextField:
                    if (ev.keyCode == KeyCode.Escape) { _tool = -1; Select(-1, -1); }
                    else if (ev.keyCode == KeyCode.Delete || ev.keyCode == KeyCode.Backspace) DeleteSelected();
                    else if (ev.keyCode == KeyCode.R && !ev.control && _selE >= 0 && PRLevelEdit.CanTurn(p.elements[_selE])) Edit("Xoay", () => PRLevelEdit.Turn(p, _selE));
                    else break;
                    ev.Use();
                    Repaint();
                    break;
            }
        }

        void Select(int e, int h) { _selE = e; _selH = h; }

        void Press(PRPuzzleData p, Vector2 g)
        {
            // miệng ống trước, rồi ống, rồi mảnh, rồi ô trống
            if (PortAt(p, g, out _dragE, out _dragP)) { _drag = Drag.Hose; return; }
            var b = ToBoard(g);
            int c = Mathf.FloorToInt(b.x), r = Mathf.FloorToInt(b.y);
            if (_tool >= 0 && c >= 0 && r >= 0 && c < p.gridSize && r < p.gridSize && PRLevelEdit.At(p, c, r) == null)
            {
                var it = Items[_tool];
                Edit("Đặt " + it.label, () => PRLevelEdit.AddGrid(p, it.kind, it.arg, it.rot, c, r));
                Select(p.elements.Count - 1, -1);
                return;
            }
            int h = HoseAt(p, g);
            if (h >= 0) { Select(-1, h); return; }
            int e = ElementAt(p, g);
            Select(e, -1);
            if (e >= 0 && PRLevelEdit.IsGrid(p.elements[e].kind)) { _drag = Drag.Element; _dragE = e; }
        }

        void Release(PRPuzzleData p, Drag d, Vector2 g)
        {
            if (d == Drag.Element)
            {
                var b = ToBoard(g);
                int c = Mathf.FloorToInt(b.x), r = Mathf.FloorToInt(b.y);
                var e = p.elements[_dragE];
                if (c < 0 || r < 0 || c >= p.gridSize || r >= p.gridSize || (e.col == c && e.row == r)) return;
                int id = _dragE;
                Edit("Dời mảnh", () => PRLevelEdit.Move(p, id, c, r));
                return;
            }
            if (d != Drag.Hose) return;
            if (!PortAt(p, g, out int e2, out int p2)) return;
            if (e2 == _dragE && p2 == _dragP)
            {
                // chỉ bấm vào miệng: chọn ống gắn ở đó, không có thì chọn mảnh
                int h = PRLevelEdit.AnchoredAt(p, e2, p2);
                Select(h >= 0 ? -1 : e2, h);
                return;
            }
            string why = "";
            int made = -1, e1 = _dragE, p1 = _dragP;
            Edit("Nối ống", () => made = PRLevelEdit.Connect(p, e1, p1, e2, p2, out why));
            if (made >= 0) Select(-1, made); else _hint = why;
        }
    }
}
