using System;
using System.Collections.Generic;
using System.IO;
using Spine.Unity;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Gắn file Spine trong folder ảnh của khách vào prefab, và ô chọn anim idle / pre-win / win / lose trong Level Editor.</summary>
    public static class CustomerAnimSetup
    {
        /// <summary>File Spine trong folder ảnh của khách (kể cả folder con). null = không có.</summary>
        public static SkeletonDataAsset Find(CustomerEntry e)
        {
            string dir = CustomerFolders.ArtDir(e);
            if (!AssetDatabase.IsValidFolder(dir)) return null;
            var found = AssetDatabase.FindAssets("t:SkeletonDataAsset", new[] { dir });
            return found.Length > 0 ? AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(AssetDatabase.GUIDToAssetPath(found[0])) : null;
        }

        /// <summary>Thêm object Picture/anim vào prefab, vừa đúng chỗ của tranh chờ (phần vẽ lố ra ngoài bị che), ẩn hai tranh tĩnh, đoán tên anim. null = xong, khác null = lý do không được.</summary>
        public static string Attach(CustomerEntry e)
        {
            var asset = Find(e);
            if (!asset) return "folder ảnh không có file Spine";
            var data = asset.GetSkeletonData(true);
            if (data == null) return "file Spine không đọc được";
            FixAlpha(asset);
            string path = CustomerFolders.PrefabOf(e);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view = root.GetComponent<ElementView>();
                var pic = BoardView.PictureOf(root);
                var wait = view.states.Find(x => x.state == ElementState.Waiting).root.GetComponentInChildren<SpriteRenderer>(true);
                if (!wait || !wait.sprite) return "prefab chưa có picture_waiting";
                var old = pic.Find("anim");
                if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
                var go = new GameObject("anim") { layer = pic.gameObject.layer };
                go.transform.SetParent(pic, false);
                var sk = SkeletonAnimation.AddToGameObject(go, asset);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sortingLayerID = wait.sortingLayerID; mr.sortingOrder = wait.sortingOrder;

                // cỡ gốc của file Spine phủ kín đúng chỗ tranh chờ
                sk.Skeleton.SetToSetupPose(); sk.Skeleton.UpdateWorldTransform();
                float[] buffer = null;
                sk.Skeleton.GetBounds(out float x, out float y, out float w, out float h, ref buffer);
                if (w < 1e-3f || h < 1e-3f) return "file Spine rỗng";
                Backdrop(sk.Skeleton, ref x, ref y, ref w, ref h);
                var at = pic.worldToLocalMatrix * wait.transform.localToWorldMatrix;
                Vector3 centre = at.MultiplyPoint3x4(wait.sprite.bounds.center), size = at.MultiplyVector(wait.sprite.bounds.size);
                float s = Mathf.Max(Mathf.Abs(size.x) / w, Mathf.Abs(size.y) / h);
                go.transform.localScale = new Vector3(s, s, 1f);
                go.transform.localPosition = new Vector3(centre.x - (x + w * 0.5f) * s, centre.y - (y + h * 0.5f) * s, 0f);

                // khói, thớt... vẽ lố khỏi nền: chỉ thấy phần trong tranh. Khách không khung thì để nguyên, che theo dáng tranh chờ là mất hình
                var hole = pic.Find("anim_mask");
                if (hole) UnityEngine.Object.DestroyImmediate(hole.gameObject);
                if (pic.Find(ElementPart.CustomerFrame))
                {
                    var mask = new GameObject("anim_mask") { layer = go.layer }.AddComponent<SpriteMask>();
                    mask.transform.SetParent(wait.transform.parent, false);
                    mask.transform.SetLocalPositionAndRotation(wait.transform.localPosition, wait.transform.localRotation);
                    mask.transform.localScale = wait.transform.localScale;
                    mask.transform.SetParent(pic, true);
                    mask.sprite = wait.sprite;
                    sk.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                }

                // tranh tĩnh vẫn nằm trong prefab, chỉ tắt hình
                foreach (var st in view.states) foreach (var r in st.root.GetComponentsInChildren<SpriteRenderer>(true)) r.enabled = false;

                var anim = root.GetComponent<CustomerAnim>();
                if (!anim)
                {
                    anim = root.AddComponent<CustomerAnim>();
                    var names = Names(data);
                    anim.idle = Guess(names, "idle", "wait"); anim.preWin = Guess(names, "pre-win", "prewin", "pre_win"); anim.win = Guess(names, "win", "happy"); anim.lose = Guess(names, "lose", "fail");
                    if (anim.idle.Length == 0) anim.idle = names[0];
                }
                anim.skeleton = sk;
                Preview(anim);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return null;
        }

        /// <summary>Nền của tranh = mảnh hình lớn nhất. Nó phủ từ nửa hình trở lên thì khung bám theo nó, không theo khói, thớt vẽ lố ra ngoài.</summary>
        static void Backdrop(Spine.Skeleton sk, ref float x, ref float y, ref float w, ref float h)
        {
            var v = new float[8];
            float best = 0.5f * w * h;
            float bx = x, by = y, bw = w, bh = h;
            foreach (var slot in sk.Slots)
            {
                if (!(slot.Attachment is Spine.RegionAttachment r) || !slot.Bone.Active) continue;
                r.ComputeWorldVertices(slot.Bone, v, 0);
                float x0 = Mathf.Min(v[0], v[2], v[4], v[6]), x1 = Mathf.Max(v[0], v[2], v[4], v[6]), y0 = Mathf.Min(v[1], v[3], v[5], v[7]), y1 = Mathf.Max(v[1], v[3], v[5], v[7]);
                if ((x1 - x0) * (y1 - y0) <= best) continue;
                best = (x1 - x0) * (y1 - y0);
                bx = x0; by = y0; bw = x1 - x0; bh = y1 - y0;
            }
            x = bx; y = by; w = bw; h = bh;
        }

        /// <summary>Prefab mở ra thấy ngay anim idle.</summary>
        static void Preview(CustomerAnim anim)
        {
            anim.skeleton.loop = anim.idleLoop;
            anim.skeleton.AnimationName = anim.idle;
        }

        static List<string> Names(Spine.SkeletonData data)
        {
            var l = new List<string>();
            foreach (var a in data.Animations) l.Add(a.Name);
            return l;
        }

        static string Guess(List<string> names, params string[] words)
        {
            foreach (var w in words) { var n = names.Find(x => string.Equals(x, w, StringComparison.OrdinalIgnoreCase)); if (n != null) return n; }
            foreach (var w in words) { var n = names.Find(x => x.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0); if (n != null) return n; }
            return "";
        }

        /// <summary>PNG xuất từ Spine có loại đã nhân sẵn alpha (premultiply), có loại chưa; material đặt nhầm loại thì hình bị viền trắng hoặc viền đen.
        /// Lúc import Spine chỉ đoán theo cài đặt máy, nên ở đây xem chính ảnh rồi đặt lại.</summary>
        static void FixAlpha(SkeletonDataAsset asset)
        {
            var mats = new List<Material>();
            foreach (var atlas in asset.atlasAssets) mats.AddRange(atlas.Materials);
            foreach (var blend in new[] { asset.blendModeMaterials.additiveMaterials, asset.blendModeMaterials.multiplyMaterials, asset.blendModeMaterials.screenMaterials })
                foreach (var b in blend) mats.Add(b.material);
            foreach (var m in mats)
            {
                if (!m || !m.mainTexture || !m.HasProperty("_StraightAlphaInput")) continue;
                string path = AssetDatabase.GetAssetPath(m.mainTexture);
                bool straight = IsStraight(path);
                MaterialChecks.EnablePMAAtMaterial(m, !straight);
                EditorUtility.SetDirty(m);
                if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.alphaIsTransparency != straight) { ti.alphaIsTransparency = straight; ti.SaveAndReimport(); }
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Có điểm ảnh nửa trong suốt nào sáng hơn alpha của nó thì ảnh chưa nhân alpha.</summary>
        static bool IsStraight(string png)
        {
            if (!File.Exists(png)) return false;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(File.ReadAllBytes(png));
            int half = 0, over = 0;
            foreach (var c in t.GetPixels32())
            {
                if (c.a == 0 || c.a > 250) continue;
                half++;
                if (Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > c.a + 3) over++;
            }
            UnityEngine.Object.DestroyImmediate(t);
            return over > half / 20;
        }

        // ------------------------------------------------------------------ giao diện

        /// <summary>Phần Anim trong ô khách của Level Editor. true = prefab vừa đổi.</summary>
        public static bool Draw(CustomerEntry e)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CustomerFolders.PrefabOf(e));
            var anim = prefab ? prefab.GetComponent<CustomerAnim>() : null;
            if (!anim || !anim.skeleton)
            {
                if (!prefab || !Has(e)) return false;
                EditorGUILayout.HelpBox("Folder ảnh có file Spine, prefab chưa dùng.", MessageType.Info);
                if (!GUILayout.Button("Gắn anim Spine")) return false;
                string error = Attach(e);
                if (error != null) Debug.LogError("[Khách] " + e.id + ": " + error);
                return error == null;
            }
            var data = anim.skeleton.skeletonDataAsset ? anim.skeleton.skeletonDataAsset.GetSkeletonData(true) : null;
            if (data == null) { EditorGUILayout.HelpBox("File Spine trong prefab không đọc được.", MessageType.Warning); return false; }
            var names = Names(data);
            EditorGUI.BeginChangeCheck();
            var (idle, idleLoop) = Pick("Anim idle", names, anim.idle, anim.idleLoop);
            var (pre, _) = Pick("Anim pre-win", names, anim.preWin, false);
            var (win, winLoop) = Pick("Anim win", names, anim.win, anim.winLoop);
            var (lose, loseLoop) = Pick("Anim lose", names, anim.lose, anim.loseLoop);
            if (!EditorGUI.EndChangeCheck()) return false;
            string path = AssetDatabase.GetAssetPath(prefab);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var a = root.GetComponent<CustomerAnim>();
                a.idle = idle; a.idleLoop = idleLoop; a.preWin = pre; a.win = win; a.winLoop = winLoop; a.lose = lose; a.loseLoop = loseLoop;
                Preview(a);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return true;
        }

        static readonly Dictionary<string, (double at, bool has)> s_has = new Dictionary<string, (double, bool)>();

        /// <summary>Tìm file mỗi 2 giây, không tìm mỗi lần vẽ.</summary>
        static bool Has(CustomerEntry e)
        {
            if (s_has.TryGetValue(e.id, out var v) && EditorApplication.timeSinceStartup - v.at < 2.0) return v.has;
            bool has = Find(e);
            s_has[e.id] = (EditorApplication.timeSinceStartup, has);
            return has;
        }

        static (string, bool) Pick(string label, List<string> names, string now, bool loop)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var shown = new List<string> { "(không có)" };
                shown.AddRange(names);
                int i = names.IndexOf(now) + 1;
                bool lost = i == 0 && !string.IsNullOrEmpty(now);
                if (lost) { i = shown.Count; shown.Add(now + " (mất trong file Spine)"); }
                int to = EditorGUILayout.Popup(label, i, shown.ToArray());
                loop = GUILayout.Toggle(loop, "Lặp", GUILayout.Width(45f));
                return (to == 0 ? "" : to <= names.Count ? names[to - 1] : now, loop);
            }
        }
    }
}
