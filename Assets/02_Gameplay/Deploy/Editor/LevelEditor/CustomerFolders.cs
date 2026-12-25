using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Khách lấy theo folder ảnh Sprites/Customer/level_N/N.M/cust_xxx (N.M = màn, vd 12.1; đặt thẳng trong level_N cũng nhận): có đủ picture_waiting.png, picture_happy.png và prefab
    /// Prefabs/Customers/level_N/cust_xxx.prefab thì tự thêm vào CustomerLibrary và ElementLibrary, prefab giữ nguyên như người dùng làm. Dời folder sang level khác thì khách đổi level theo.
    /// Prefab không có object khung = khách đứng ngoài khung (trên bệ), tỉ lệ tranh đo từ prefab. picture_wrong.png (nhận nhầm chất) có cũng được, không cũng được.
    /// Mất folder thì chỉ báo, gỡ hay không do người dùng bấm.
    /// </summary>
    public sealed class CustomerFolders : AssetPostprocessor
    {
        public const string Root = GamePaths.Sprites + "/Customer";
        const string Waiting = "/picture_waiting.png", Happy = "/picture_happy.png";

        static bool s_due;
        static readonly List<string> s_issues = new List<string>();
        static readonly List<string> s_lost = new List<string>();
        /// <summary>Đủ ảnh, còn thiếu prefab.</summary>
        static readonly List<(string id, int level)> s_bare = new List<(string, int)>();
        /// <summary>Prefab vừa tạo bằng nút, khung là khung tạm.</summary>
        static readonly HashSet<string> s_guessed = new HashSet<string>();

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var list in new[] { imported, deleted, moved, movedFrom })
                if (Array.Exists(list, p => p.StartsWith(Root + "/level_", StringComparison.Ordinal) || p.StartsWith(GamePaths.Prefabs + "/Customers/level_", StringComparison.Ordinal))) { Schedule(); return; }
        }

        /// <summary>Quét lại sau khi Unity nhập asset xong.</summary>
        public static void Schedule()
        {
            if (s_due) return;
            s_due = true;
            EditorApplication.delayCall += () => { s_due = false; Sync(); };
        }

        public static void Sync()
        {
            var lib = CustomerTable.Library;
            if (!lib || lib.entries.Length == 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
            s_issues.Clear(); s_lost.Clear(); s_bare.Clear();
            var seen = new Dictionary<string, int>();
            var fresh = new List<CustomerEntry>();
            bool changed = false;
            foreach (var levelDir in Directory.GetDirectories(Root, "level_*"))
            {
                if (!int.TryParse(Path.GetFileName(levelDir).Substring(6), out int level) || level < 1) { s_issues.Add(Path.GetFileName(levelDir) + ": tên folder phải là level_ + số."); continue; }
                foreach (var full in ArtDirs(level))
                {
                    string dir = full.Replace('\\', '/'), id = Path.GetFileName(dir), at = "level_" + level + "/" + id;
                    if (!Regex.IsMatch(id, "^cust_[a-z0-9_]+$")) { s_issues.Add(at + ": tên folder phải là cust_ + chữ thường không dấu, số hoặc _."); continue; }
                    if (seen.TryGetValue(id, out int other)) { s_issues.Add(at + ": trùng tên với khách ở level_" + other + "."); continue; }
                    seen[id] = level;
                    var e = Array.Find(lib.entries, x => x.id == id);
                    if (e != null && e.HasArt && File.Exists(PrefabOf(e)) && e.level == level) continue;
                    Sprite wait = Load(dir + Waiting), happy = Load(dir + Happy);
                    if (!wait || !happy) { s_issues.Add(at + ": thiếu " + (wait ? "" : "picture_waiting.png ") + (happy ? "" : "picture_happy.png")); continue; }
                    bool isNew = e == null;
                    if (isNew) e = new CustomerEntry { id = id, name = NameFrom(id), recipe = new[] { ElementIds.Water } };
                    string from = PrefabOf(e);
                    int was = e.level;
                    bool known = e.HasArt;
                    e.level = level;
                    string path = PrefabOf(e), error = "";
                    if (known && from != path && File.Exists(from) && !File.Exists(path))   // folder ảnh đổi level: prefab đi theo
                    {
                        MakeFolder(path);
                        error = AssetDatabase.MoveAsset(from, path);
                    }
                    if (error.Length == 0 && !File.Exists(path)) { s_bare.Add((id, level)); e.level = was; continue; }
                    if (error.Length == 0 && !known) error = Adopt(e, dir, wait) ?? "";
                    if (error.Length > 0) { s_issues.Add(at + ": " + error); e.level = was; continue; }
                    if (isNew) { fresh.Add(e); Debug.Log("[Khách] Thêm " + id + " vào level " + level + ". Đặt tên, chất cần: chọn khách trong Level Editor."); }
                    changed = true;
                }
            }
            foreach (var e in lib.entries) if (e.level > 0 && !seen.ContainsKey(e.id)) s_lost.Add(e.id);
            foreach (var g in AssetDatabase.FindAssets("t:Prefab cust_", new[] { GamePaths.Prefabs + "/Customers" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(g), id = Path.GetFileNameWithoutExtension(path), folder = Path.GetFileName(Path.GetDirectoryName(path));
                if (!folder.StartsWith("level_") || Array.Exists(lib.entries, x => x.id == id) || fresh.Exists(x => x.id == id)) continue;
                if (!seen.TryGetValue(id, out int at)) s_issues.Add(folder + "/" + id + ".prefab: thiếu folder ảnh Sprites/Customer/" + folder + "/" + id + ".");
                else if (folder != "level_" + at) s_issues.Add(id + ": prefab ở " + folder + " mà folder ảnh ở level_" + at + ".");
            }
            if (changed)
            {
                if (fresh.Count > 0) { var all = new List<CustomerEntry>(lib.entries); all.AddRange(fresh); lib.entries = all.ToArray(); }
                EditorUtility.SetDirty(lib);
                ElementRegister.Sync();
                foreach (var e in lib.entries) Describe(e);
                AssetDatabase.SaveAssets();
            }
            Refresh();
        }

        /// <summary>Các folder khách của một level: trong từng folder màn (12.1, 12.2...) và nằm thẳng trong level_N.</summary>
        static List<string> ArtDirs(int level)
        {
            var l = new List<string>();
            string root = Root + "/level_" + level;
            if (!Directory.Exists(root)) return l;
            foreach (var d in Directory.GetDirectories(root))
                if (Regex.IsMatch(Path.GetFileName(d), "^" + level + @"\.\d+$")) l.AddRange(Directory.GetDirectories(d));
                else l.Add(d);
            return l;
        }

        /// <summary>Folder ảnh của khách, nằm ở màn nào cũng tìm ra.</summary>
        public static string ArtDir(CustomerEntry e)
        {
            string dir = e.level > 0 ? ArtDirs(e.level).Find(d => Path.GetFileName(d) == e.id) : null;
            return dir != null ? dir.Replace('\\', '/') : Root + "/" + e.Folder + e.id;
        }

        public static string PrefabOf(CustomerEntry e) => GamePaths.Prefabs + "/Customers/" + e.Folder + e.id + ".prefab";

        static string NameFrom(string id)
        {
            string s = id.Substring(5).Replace('_', ' ').Trim();
            return s.Length == 0 ? id : char.ToUpper(s[0]) + s.Substring(1);
        }

        static void MakeFolder(string asset)
        {
            string dir = Path.GetDirectoryName(asset).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Path.GetDirectoryName(dir).Replace('\\', '/'), Path.GetFileName(dir));
        }

        /// <summary>Sprite ở đường dẫn này; PNG vừa thả vào thì cài kiểu nhập như tranh khách có sẵn.</summary>
        static Sprite Load(string path)
        {
            if (!File.Exists(path)) return null;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
            var like = Array.Find(CustomerTable.All, e => e.artFrame.Length > 0 && !e.frameGuessed && File.Exists(ArtDir(e) + Waiting));
            var model = like != null ? AssetImporter.GetAtPath(ArtDir(like) + Waiting) as TextureImporter : null;
            if (ti && model && (ti.textureType != model.textureType || ti.spriteImportMode != model.spriteImportMode || !Mathf.Approximately(ti.spritePixelsPerUnit, model.spritePixelsPerUnit)))
            {
                var set = new TextureImporterSettings();
                model.ReadTextureSettings(set);
                ti.SetTextureSettings(set);
                ti.SetPlatformTextureSettings(model.GetDefaultPlatformTextureSettings());
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Nhận prefab người dùng làm: đọc khung và dáng tranh, không sửa hình. null = được, khác null = lý do chưa nhận.</summary>
        static string Adopt(CustomerEntry e, string dir, Sprite wait)
        {
            string path = PrefabOf(e);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            string bad = ElementRegister.PrefabIssue(prefab);
            if (bad != null) return "prefab sai: " + bad;
            bool tall = wait.rect.height > wait.rect.width;
            var t = BoardView.PictureOf(prefab).Find(ElementPart.CustomerFrame);
            var sr = t ? t.GetComponent<SpriteRenderer>() : null;
            if (t && (!sr || !sr.sprite)) return "khung (RotationRoot/Picture/" + ElementPart.CustomerFrame + ") chưa gắn hình; khách không có khung thì xoá object này";
            if (sr && AssetDatabase.GetAssetPath(sr.sprite) == dir + "/frame.png") OwnFrame(e, dir, tall);
            var frame = sr ? FramePicker.Frames().Find(f => f == sr.sprite) : null;
            if (sr && !frame) return "khung trong prefab phải lấy từ " + FramePicker.Folder;
            foreach (var state in prefab.GetComponent<ElementView>().states)
            {
                if (state.state != ElementState.Waiting && state.state != ElementState.Happy) continue;
                string want = dir + (state.state == ElementState.Waiting ? Waiting : Happy);
                var pics = state.root.GetComponentsInChildren<SpriteRenderer>(true);
                if (!Array.Exists(pics, r => r.sprite && AssetDatabase.GetAssetPath(r.sprite) == want)) return "object " + state.root.name + " trong prefab chưa gắn " + want.Substring(Root.Length + 1);
            }
            var like = Array.Find(CustomerTable.All, x => x != e && x.artFrame.Length > 0 && x.aspect > 1f == tall);
            e.aspect = !frame ? ShapeOf(prefab) : like != null ? like.aspect : tall ? 1.324f : BoardGeometry.CustomerAspect;
            e.artFrame = frame ? frame.name : "";
            e.frameGuessed = s_guessed.Remove(e.id);
            if (prefab.GetComponent<ElementView>().elementId != e.id)
            {
                prefab.GetComponent<ElementView>().elementId = e.id;
                PrefabUtility.SavePrefabAsset(prefab);
            }
            return null;
        }

        /// <summary>Cao / ngang của tranh chờ và những gì đứng cùng nó (bệ), đo trong prefab.</summary>
        static float ShapeOf(GameObject prefab)
        {
            return BoardView.TryBounds(BoardView.PictureOf(prefab).gameObject, out var b) && b.size.x > 1e-4f ? (float)Math.Round(b.size.y / b.size.x, 4) : BoardGeometry.CustomerAspect;
        }

        /// <summary>Nút "Tạo prefab": chép prefab của một khách cùng dáng tranh (ngang / dọc), thay tranh và khung. null = xong.</summary>
        public static string MakePrefab(string id, int level)
        {
            var e = new CustomerEntry { id = id, level = level };
            string dir = ArtDir(e);
            if (File.Exists(PrefabOf(e))) return "đã có prefab";
            Sprite wait = Load(dir + Waiting), happy = Load(dir + Happy);
            bool tall = wait.rect.height > wait.rect.width;
            var like = Array.Find(CustomerTable.All, x => x.artFrame.Length > 0 && !x.frameGuessed && x.aspect > 1f == tall && File.Exists(PrefabOf(x)));
            if (like == null) return "không có khách tranh " + (tall ? "dọc" : "ngang") + " nào để chép prefab";
            string frame = OwnFrame(e, dir, tall);
            if (frame == null) s_guessed.Add(id);
            var root = PrefabUtility.LoadPrefabContents(PrefabOf(like));
            try
            {
                root.name = id;
                var view = root.GetComponent<ElementView>();
                view.elementId = id;
                Put(view, ElementState.Waiting, wait, id);
                Put(view, ElementState.Happy, happy, id);
                BoardView.ShowFrame(root, new ElementData { frame = frame ?? like.artFrame }, SceneBoard.Elements);
                MakeFolder(PrefabOf(e));
                PrefabUtility.SaveAsPrefabAsset(root, PrefabOf(e));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Sync();
            return null;
        }

        static void Put(ElementView view, ElementState state, Sprite s, string id)
        {
            var sr = view.states.Find(x => x.state == state).root.GetComponentInChildren<SpriteRenderer>(true);
            Vector2 was = sr.sprite.bounds.size, now = s.bounds.size;
            sr.sprite = s;
            sr.transform.localScale *= Mathf.Max(was.x / now.x, was.y / now.y);   // vừa kín lòng khung, giữ tỉ lệ ảnh
            if (Mathf.Abs(was.x / was.y / (now.x / now.y) - 1f) > 0.06f) Debug.LogWarning("[Khách] " + id + ": picture_" + ElementStates.IdOf(state) + ".png khác tỉ lệ tranh mẫu, có thể lòi ra khỏi khung.", s);
        }

        /// <summary>Folder có frame.png: dời vào folder khung chung (trùng hệt khung có sẵn thì dùng khung đó). null = không có.</summary>
        static string OwnFrame(CustomerEntry e, string dir, bool tall)
        {
            string path = dir + "/frame.png";
            if (!Load(path)) return null;
            var bytes = File.ReadAllBytes(path);
            foreach (var f in FramePicker.Frames())
                if (new ReadOnlySpan<byte>(File.ReadAllBytes(AssetDatabase.GetAssetPath(f))).SequenceEqual(bytes)) return f.name;
            string name = (tall ? "frame_tall_" : "frame_wide_") + e.id.Substring(5);
            string error = AssetDatabase.MoveAsset(path, FramePicker.Folder + "/" + name + ".png");
            if (error.Length > 0) { s_issues.Add(e.id + ": " + error); return null; }
            FramePicker.Frames();
            return name;
        }

        /// <summary>Chép tên và chất cần sang ElementDefinition.</summary>
        static void Describe(CustomerEntry e)
        {
            var def = SceneBoard.Elements.Find(e.id);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabOf(e));
            if (!def || def.prefab2D == prefab && def.displayName == e.name && def.category == ElementCategory.Customers && string.Join(" ", def.liquids) == string.Join(" ", e.recipe)) return;
            if (prefab) def.prefab2D = prefab;   // khách hình tạm vừa có prefab thật
            def.displayName = e.name; def.category = ElementCategory.Customers; def.liquids = (string[])e.recipe.Clone();
            def.states = new[] { "waiting", "happy" };
            EditorUtility.SetDirty(def);
        }

        static void Refresh()
        {
            LevelPart.DropCustomers();
            foreach (var w in Resources.FindObjectsOfTypeAll<LevelEditorWindow>()) w.Repaint();
        }

        /// <summary>Vẽ lại các khách này đang đặt trong tab Scene.</summary>
        static void Redraw(string id)
        {
            foreach (var o in Placed(id)) o.size = 0f;
            SceneView.RepaintAll();
        }

        static List<LevelPiece> Placed(string id)
        {
            var l = new List<LevelPiece>();
            if (LevelWorld.Current) foreach (var o in LevelWorld.Current.Root.GetComponentsInChildren<LevelPiece>(true)) if (o.data.customerId == id) l.Add(o);
            return l;
        }

        // ------------------------------------------------------------------ giao diện

        /// <summary>Folder sai tên, thiếu ảnh, mất folder.</summary>
        public static void DrawIssues()
        {
            if (s_issues.Count > 0) EditorGUILayout.HelpBox("Folder khách chưa nhận được:\n" + string.Join("\n", s_issues), MessageType.Warning);
            foreach (var (id, level) in s_bare)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(id + " (level " + level + "): đủ ảnh, còn thiếu prefab Customers/level_" + level + "/" + id + ".prefab.", MessageType.Info);
                    if (!GUILayout.Button("Tạo prefab", GUILayout.Width(80f))) continue;
                    string error = MakePrefab(id, level);
                    if (error != null) Debug.LogError("[Khách] " + id + ": " + error);
                    GUIUtility.ExitGUI();
                }
            foreach (var id in s_lost)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(id + ": không còn folder ảnh.", MessageType.Warning);
                    if (GUILayout.Button("Gỡ khách", GUILayout.Width(70f))) { Remove(id, true); GUIUtility.ExitGUI(); }
                }
        }

        /// <summary>Bỏ khách khỏi danh sách, prefab vào Thùng rác. Khách còn dùng trong level nào thì không gỡ.</summary>
        public static bool Remove(string id, bool ask)
        {
            var lib = CustomerTable.Library;
            var e = Array.Find(lib.entries, x => x.id == id);
            if (e == null) return false;
            var used = new List<string>();
            foreach (var f in Directory.GetFiles(GamePaths.LevelsDir, "Level_*.txt")) if (File.ReadAllText(f).Contains("\"" + id + "\"")) used.Add(Path.GetFileNameWithoutExtension(f));
            if (Placed(id).Count > 0) used.Add("câu đang mở");
            if (used.Count > 0)
            {
                if (ask) EditorUtility.DisplayDialog("Level Editor", id + " đang dùng ở " + string.Join(", ", used) + ". Đổi sang khách khác rồi hãy gỡ.", "Đóng");
                return false;
            }
            if (ask && !EditorUtility.DisplayDialog("Level Editor", "Gỡ khách " + e.name + " (" + id + ")? Prefab sẽ vào Thùng rác.", "Gỡ", "Huỷ")) return false;
            var def = SceneBoard.Elements.Find(id);
            SceneBoard.Elements.elements.Remove(def);
            EditorUtility.SetDirty(SceneBoard.Elements);
            lib.entries = Array.FindAll(lib.entries, x => x != e);
            EditorUtility.SetDirty(lib);
            if (def) AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(def));
            AssetDatabase.MoveAssetToTrash(PrefabOf(e));
            AssetDatabase.SaveAssets();
            Sync();
            return true;
        }

        /// <summary>Tên và chất thường cần của khách, áp cho mọi level.</summary>
        public static void DrawEntry(ElementData d)
        {
            var e = Array.Find(CustomerTable.All, x => x.id == d.customerId);
            if (e == null) return;
            GUILayout.Label("Khách " + e.id + " (áp cho mọi level)", EditorStyles.miniBoldLabel);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.DelayedTextField("Tên khách", e.name);
            var need = (LiquidType)EditorGUILayout.EnumPopup("Chất thường cần", LiquidTable.TypeOf(e.recipe[0]));
            var mix = (LiquidType)EditorGUILayout.EnumPopup("Pha thêm", e.recipe.Length > 1 ? LiquidTable.TypeOf(e.recipe[1]) : LiquidType.None);
            bool edited = EditorGUI.EndChangeCheck();
            if (e.level > 0 && CustomerAnimSetup.Draw(e)) Redraw(e.id);
            if (!edited) return;
            if (name.Trim().Length > 0) e.name = name.Trim();
            if (need != LiquidType.None) e.recipe = mix == LiquidType.None || mix == need ? new[] { LiquidTable.IdOf(need) } : new[] { LiquidTable.IdOf(need), LiquidTable.IdOf(mix) };
            Saved(e);
        }

        /// <summary>Ghi nhận khung này là khung gốc bên art, prefab đổi theo.</summary>
        public static void SetArtFrame(string id, string frame)
        {
            var e = Array.Find(CustomerTable.All, x => x.id == id);
            if (e == null || !SceneBoard.Elements.Frame(frame)) return;
            if (e.artFrame != frame)
            {
                var root = PrefabUtility.LoadPrefabContents(PrefabOf(e));
                BoardView.ShowFrame(root, new ElementData { frame = frame }, SceneBoard.Elements);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabOf(e));
                PrefabUtility.UnloadPrefabContents(root);
            }
            e.artFrame = frame; e.frameGuessed = false;
            foreach (var o in Placed(id)) if (o.data.frame == frame) o.data.frame = "";
            Saved(e);
        }

        static void Saved(CustomerEntry e)
        {
            EditorUtility.SetDirty(CustomerTable.Library);
            Describe(e);
            AssetDatabase.SaveAssets();
            Redraw(e.id);
            Refresh();
        }
    }
}
