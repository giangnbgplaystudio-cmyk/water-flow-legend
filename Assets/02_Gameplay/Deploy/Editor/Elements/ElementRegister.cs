using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Khớp ElementLibrary với các bảng (PipeShapes, TankShapes + LiquidTable, CustomerTable): prefab trùng tên id trong Res/Prefabs được tự
    /// đăng ký, mục mất prefab được gỡ. Không tạo, sửa hay xoá prefab.
    /// </summary>
    public static class ElementRegister
    {
        [MenuItem("Water Flow/Sync Elements (after editing tables)", false, 301)]
        public static void Menu() => Debug.Log(Sync());

        /// <summary>Id prefab mà các bảng cần.</summary>
        public static List<string> Wanted()
        {
            var l = new List<string>();
            void Add(string id) { if (id.Length > 0 && !l.Contains(id)) l.Add(id); }
            foreach (var s in PipeShapes.All) { Add(s.fixedPrefab); Add(s.turnPrefab); }
            foreach (var s in TankShapes.All) foreach (var q in LiquidTable.Ids) if (s.Holds(q)) Add(s.PrefabOf(q));
            foreach (var c in CustomerTable.All) Add(c.id);
            return l;
        }

        public static List<string> CustomerIds()
        {
            var l = new List<string> { ElementIds.CustomerMid };
            foreach (var c in CustomerTable.All) l.Add(c.id);
            return l;
        }

        /// <summary>Prefab khách phải chia đôi dưới RotationRoot: Picture (mọi thứ của tranh) và Pipe (ống + miệng). null = đúng.</summary>
        public static string CustomerIssue(string id)
        {
            var lib = AssetDatabase.LoadAssetAtPath<ElementLibrary>(GamePaths.Data + "/ElementLibrary.asset");
            var def = lib.Find(id);
            if (def == null || !def.prefab2D) return "chưa có prefab";
            string bad = PrefabIssue(def.prefab2D);
            if (bad != null) return bad;
            var pic = BoardView.PictureOf(def.prefab2D);
            var row = System.Array.Find(CustomerTable.All, c => c.id == id);
            if (row != null)
            {
                string folder = GamePaths.Prefabs + "/Customers/" + row.Folder + id + ".prefab";
                if (AssetDatabase.GetAssetPath(def.prefab2D) != folder) return "prefab phải nằm ở " + folder;
                if (row.artFrame.Length > 0)
                {
                    var frame = pic.Find(ElementPart.CustomerFrame);
                    var sr = frame ? frame.GetComponent<SpriteRenderer>() : null;
                    if (!sr || !sr.sprite || sr.sprite.name != row.artFrame) return "khung trong prefab phải là khung gốc " + row.artFrame + " (đổi khung thì chọn trong Level Editor)";
                    if (!lib.Frame(row.artFrame)) return "khung " + row.artFrame + " không có trong ElementLibrary.customerFrames";
                }
            }
            return null;
        }

        /// <summary>Cách chia object trong prefab khách. null = đúng.</summary>
        public static string PrefabIssue(GameObject prefab)
        {
            var root = prefab.transform;
            Transform pic = root.Find("RotationRoot/" + ElementPart.Picture), pipe = root.Find("RotationRoot/" + ElementPart.Pipe);
            if (!pic || !pipe) return "thiếu object RotationRoot/" + (pic ? ElementPart.Pipe : ElementPart.Picture);
            bool arm = false, mouth = false;
            foreach (var r in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                bool isPipe = BoardView.IsPipePart(r);
                if (!r.transform.IsChildOf(isPipe ? pipe : pic)) return r.name + " phải nằm trong " + (isPipe ? ElementPart.Pipe : ElementPart.Picture);
                arm |= ElementPart.Is(r.name, ElementPart.Straight); mouth |= ElementPart.Is(r.name, ElementPart.Mouth);
            }
            if (!arm || !mouth) return "Pipe thiếu " + (arm ? ElementPart.Mouth : ElementPart.Straight);
            var view = root.GetComponent<ElementView>();
            foreach (var s in new[] { ElementState.Waiting, ElementState.Happy })
            {
                var e = view ? view.states.Find(x => x.state == s) : null;
                if (e == null || !e.root || !e.root.transform.IsChildOf(pic)) return "ElementView thiếu state " + s + " (object trong Picture)";
            }
            var anim = prefab.GetComponent<CustomerAnim>();
            return anim ? anim.Issue() : null;
        }

        public static string Sync()
        {
            var lib = AssetDatabase.LoadAssetAtPath<ElementLibrary>(GamePaths.Data + "/ElementLibrary.asset");
            var files = new Dictionary<string, string>();
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { GamePaths.Prefabs }))
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                files[Path.GetFileNameWithoutExtension(path)] = path;
            }
            var sb = new StringBuilder();
            FramePicker.Frames();
            int gone = lib.elements.RemoveAll(e => !e || !e.prefab2D), added = 0;
            foreach (var id in Wanted())
            {
                if (lib.elements.Exists(e => e.id == id)) continue;
                if (!files.TryGetValue(id, out var path)) { sb.AppendLine("  THIẾU prefab " + id + ".prefab trong " + GamePaths.Prefabs); continue; }
                string defPath = GamePaths.Data + "/Elements/element_" + id + ".asset";
                var def = AssetDatabase.LoadAssetAtPath<ElementDefinition>(defPath);
                if (!def) { def = ScriptableObject.CreateInstance<ElementDefinition>(); AssetDatabase.CreateAsset(def, defPath); }
                def.id = id; def.displayName = id;
                def.prefab2D = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                EditorUtility.SetDirty(def);
                lib.elements.Add(def); added++;
                sb.AppendLine("  thêm " + id);
            }
            var liquids = AssetDatabase.LoadAssetAtPath<LiquidLibrary>(GamePaths.Data + "/LiquidLibrary.asset");
            foreach (var q in LiquidTable.Ids) if (!liquids.Find(q)) sb.AppendLine("  THIẾU chất " + q + " trong LiquidLibrary");
            foreach (var id in CustomerIds()) { var issue = CustomerIssue(id); if (issue != null) sb.AppendLine("  KHÁCH " + id + ": " + issue); }
            if (gone + added > 0) { EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets(); }
            return "[Elements] Sync: thêm " + added + ", gỡ " + gone + ".\n" + sb;
        }
    }
}
