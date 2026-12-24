using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Chọn khung tranh cho khách. Khung gốc theo ảnh bên art (CustomerEntry.artFrame) luôn đứng đầu, có nhãn xanh "GỐC (art)".</summary>
    static class FramePicker
    {
        public const string Folder = GamePaths.Sprites + "/Customer/Frame";
        static readonly Color Picked = new Color(1f, 0.8f, 0.1f), Art = new Color(0.15f, 0.6f, 0.3f), Guess = new Color(0.75f, 0.45f, 0.1f);
        static GUIStyle s_tag;

        /// <summary>Khớp ElementLibrary.customerFrames với các PNG trong Sprites/Customer/Frame.</summary>
        public static List<Sprite> Frames()
        {
            var lib = SceneBoard.Elements;
            var found = new List<Sprite>();
            foreach (var f in Directory.GetFiles(Folder, "*.png"))
            {
                var s = AssetDatabase.LoadAssetAtPath<Sprite>(f.Replace('\\', '/'));
                if (s) found.Add(s);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            bool same = found.Count == lib.customerFrames.Count;
            for (int i = 0; same && i < found.Count; i++) same = found[i] == lib.customerFrames[i];
            if (same) return found;
            lib.customerFrames = found;
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssetIfDirty(lib);
            return found;
        }

        static bool Tall(Sprite s) => s.rect.height > s.rect.width;

        /// <summary>Tranh ngang dùng khung ngang, tranh dọc dùng khung dọc. Khách hình tạm không có khung để đổi.</summary>
        public static bool Fits(ElementData d, string frame)
        {
            var s = SceneBoard.Elements.Frame(frame);
            return s && CustomerTable.ArtFrameOf(d.customerId).Length > 0 && Tall(s) == CustomerTable.AspectOf(d.customerId) > 1f;
        }

        /// <summary>Tên khung vừa bấm, null = không bấm.</summary>
        public static string Draw(ElementData d, float width)
        {
            string art = CustomerTable.ArtFrameOf(d.customerId);
            if (art.Length == 0) return null;
            string now = string.IsNullOrEmpty(d.frame) ? art : d.frame, hit = null;
            bool guess = Array.Find(CustomerTable.All, c => c.id == d.customerId).frameGuessed;
            string artTag = guess ? "TẠM" : "GỐC (art)";
            GUILayout.Label("Khung: " + now + (guess ? " (chưa chốt khung gốc bên art)" : now == art ? " (đúng ảnh art)" : " (đã đổi, gốc là " + art + ")"), EditorStyles.miniBoldLabel);

            var l = SceneBoard.Elements.customerFrames.FindAll(s => s && Fits(d, s.name));
            l.Sort((a, b) => a.name == art ? -1 : b.name == art ? 1 : string.CompareOrdinal(a.name, b.name));
            const float W = 84f, H = 84f;
            int cols = Mathf.Max(1, (int)(width / W));
            var area = GUILayoutUtility.GetRect(cols * W, (l.Count + cols - 1) / cols * H, GUILayout.ExpandWidth(false));
            if (s_tag == null) s_tag = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            for (int i = 0; i < l.Count; i++)
            {
                var r = new Rect(area.x + i % cols * W, area.y + i / cols * H, W - 4f, H - 4f);
                if (GUI.Button(r, new GUIContent("", l[i].name))) hit = l[i].name;
                if (l[i].name == now) { EditorGUI.DrawRect(r, Picked); EditorGUI.DrawRect(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), new Color(0.3f, 0.3f, 0.3f)); }
                GUI.DrawTexture(new Rect(r.x + 6f, r.y + 5f, r.width - 12f, r.height - 26f), l[i].texture, ScaleMode.ScaleToFit, true);
                if (l[i].name != art) continue;
                var tag = new Rect(r.x + 3f, r.yMax - 18f, r.width - 6f, 15f);
                EditorGUI.DrawRect(tag, guess ? Guess : Art);
                GUI.Label(tag, artTag, s_tag);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(now == art))
                    if (GUILayout.Button("Về khung gốc", EditorStyles.miniButton, GUILayout.Width(100f))) hit = art;
                using (new EditorGUI.DisabledScope(now == art && !guess))
                    if (GUILayout.Button(new GUIContent("Đặt làm gốc", "Khung đang dùng đúng là khung bên art đưa cho khách này"), EditorStyles.miniButton, GUILayout.Width(90f)))
                    { CustomerFolders.SetArtFrame(d.customerId, now); GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("Tìm khung mới", "Sau khi thả PNG vào " + Folder), EditorStyles.miniButton, GUILayout.Width(100f))) { Frames(); GUIUtility.ExitGUI(); }
            }
            return hit;
        }
    }
}
