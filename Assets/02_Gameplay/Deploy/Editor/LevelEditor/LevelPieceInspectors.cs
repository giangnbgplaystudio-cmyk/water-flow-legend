using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Thuộc tính của mảnh đang chọn trong tab Scene: bấm hình để đổi loại.</summary>
    [CustomEditor(typeof(LevelPiece)), CanEditMultipleObjects]
    class LevelPieceInspector : Editor
    {
        public override void OnInspectorGUI() =>
            Draw(new List<LevelPiece>(Array.ConvertAll(targets, t => (LevelPiece)t)), EditorGUIUtility.currentViewWidth - 40f);

        /// <summary>Dùng chung cho Inspector và cửa sổ Level Editor.</summary>
        public static void Draw(List<LevelPiece> pieces, float width)
        {
            var d = pieces[0].data;
            string need = d.recipe.Count > 0 ? ", cần " + string.Join(" + ", d.recipe.ConvertAll(LevelEdit.LiquidName)) : "";
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(LevelEdit.NameOf(d) + need + (pieces.Count > 1 ? " (+" + (pieces.Count - 1) + " mảnh)" : ""), EditorStyles.boldLabel, GUILayout.MinWidth(40f));
                if (LevelEdit.CanTurn(d) && LevelWorld.Current && GUILayout.Button("Xoay 90°", EditorStyles.miniButton, GUILayout.Width(70f))) LevelWorld.Current.TurnSelected();
                GUILayout.FlexibleSpace();
            }
            if (ElementKinds.IsFree(d)) DrawCustomer(pieces, width);
            else if (pieces.Count == 1) DrawCollars(pieces[0]);
            LevelPart to = null;
            if (ElementKinds.IsCustomer(d.kind))
                foreach (var (title, parts) in LevelPart.CustomersByLevel())
                {
                    GUILayout.Label("Đổi khách: " + title, EditorStyles.miniBoldLabel);
                    to = LevelPart.Grid(width, parts, d) ?? to;
                }
            else to = LevelPart.Grid(width, LevelPart.ChoicesFor(d), d);
            if (to != null) { LevelWorld.Change(pieces, to); GUIUtility.ExitGUI(); }
        }

        static readonly string[] SideNames = { "phải", "trên", "trái", "dưới" };

        /// <summary>Vị trí từng khấc (miệng ống) của mảnh: kéo ra xa hay vào gần dọc theo ống, khi khấc quá sát khấc khác hay sát nút xoay / van.
        /// Chỉ khấc nằm cuối một đoạn ống thẳng mới dời được; khấc ở đầu khúc cong, chữ T, chữ thập thì đứng yên.</summary>
        static void DrawCollars(LevelPiece o)
        {
            var d = o.data;
            if (o.slidable == null || d.ports.Count == 0 || !Array.Exists(o.slidable, x => x)) return;
            GUILayout.Label("Vị trí khấc (ô, 0 = như hình gốc)", EditorStyles.miniBoldLabel);
            for (int p = 0; p < d.ports.Count && p < o.slidable.Length; p++)
            {
                if (!o.slidable[p]) continue;
                var q = d.ports[p];
                int side = Dir.Rotate(q.dir, o.Rot);
                float arm = q.dx * Dir.Dx(q.dir) + q.dy * Dir.Dy(q.dir) - q.slide;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    float v = EditorGUILayout.Slider(new GUIContent("Khấc " + SideNames[side], "Dời khấc này dọc theo ống: số dương ra xa tâm mảnh, số âm vào gần. Vòi gắn ở khấc đi theo."),
                        q.slide, Mathf.Min(0f, LevelEdit.ShortestArm - arm), LevelEdit.LongestSlide);
                    bool reset = GUILayout.Button("Gốc", EditorStyles.miniButton, GUILayout.Width(44f));
                    if (EditorGUI.EndChangeCheck() || reset)
                    {
                        int port = p;
                        Undo.RecordObject(o, "Dời khấc");
                        LevelEdit.SlidePort(d, port, reset ? 0f : v);
                        SceneView.RepaintAll();
                    }
                }
            }
        }

        static readonly string[] Sides = { "Dưới", "Trên", "Trái", "Phải" }, SidesDragged = { "Dưới", "Trên", "Trái", "Phải", "Tự kéo" };
        static readonly int[] SideDirs = { Dir.S, Dir.N, Dir.W, Dir.E };

        /// <summary>Chất khách cần, phía có miệng ống, cỡ tranh. Áp cho mọi khách đang chọn.</summary>
        static void DrawCustomer(List<LevelPiece> pieces, float width)
        {
            var o = pieces[0];
            pieces = pieces.FindAll(x => ElementKinds.IsFree(x.data));
            void Set(string undo, Action<ElementData> change)
            {
                Undo.RecordObjects(pieces.ToArray(), undo);
                foreach (var x in pieces) change(x.data);   // không SetDirty: mảnh là DontSave, SetDirty chỉ làm scene báo chưa lưu
                SceneView.RepaintAll();
            }
            EditorGUI.BeginChangeCheck();
            var need = (LiquidType)EditorGUILayout.EnumPopup("Nhận chất (đủ là xong)", o.Need);
            var mix = (LiquidType)EditorGUILayout.EnumPopup("Pha thêm chất", o.NeedMix);
            if (EditorGUI.EndChangeCheck()) Set("Đổi chất khách cần", x => LevelEdit.SetNeed(x, need, mix));

            EditorGUI.BeginChangeCheck();
            bool preset = LevelEdit.MouthIsPreset(o.data);
            int side = EditorGUILayout.Popup("Miệng ống", preset ? Array.IndexOf(SideDirs, o.data.ports[0].dir) : Sides.Length, preset ? Sides : SidesDragged);
            if (EditorGUI.EndChangeCheck() && side < Sides.Length) Set("Đổi phía miệng ống", x => LevelEdit.SetCustomerShape(x, x.width, SideDirs[side]));
            GUILayout.Label("Muốn đặt chỗ khác: kéo ô vuông vàng cạnh miệng ống trong tab Scene.", EditorStyles.wordWrappedMiniLabel);

            EditorGUI.BeginChangeCheck();
            float scale = EditorGUILayout.Slider("Scale tranh", o.PictureScale, LevelEdit.MinScale, LevelEdit.MaxScale);
            if (EditorGUI.EndChangeCheck()) Set("Đổi scale tranh", x => LevelEdit.SetPictureScale(x, scale));

            using (new EditorGUI.DisabledScope(o.data.ports[0].dir != Dir.N))
            {
                EditorGUI.BeginChangeCheck();
                bool shower = EditorGUILayout.Toggle(new GUIContent("Vòi thò vào tranh", "Ống đi xuống qua mép trên, đầu vòi nằm trong tranh. Cần miệng ống ở phía Trên."), o.data.HasShower);
                if (EditorGUI.EndChangeCheck()) Set("Vòi thò vào tranh", x => x.inlet = shower ? ElementData.Shower : "");
            }

            EditorGUI.BeginChangeCheck();
            bool own = EditorGUILayout.Toggle(new GUIContent("Tranh có sẵn vòi", "Tranh đã vẽ ống nước bên trong: ống của màn chỉ nối tới mép tranh, không có đầu phun."), o.data.HasOwnTap);
            if (EditorGUI.EndChangeCheck()) Set("Tranh có sẵn vòi", x => x.inlet = own ? ElementData.InPicture : "");

            string spout = DrawSpouts(o.data, width);
            if (spout != null) Set("Đổi đầu vòi", x => x.spout = spout);

            string frame = FramePicker.Draw(o.data, width);
            if (frame != null) Set("Đổi khung tranh", x => { if (FramePicker.Fits(x, frame)) LevelEdit.SetFrame(x, frame); });
            CustomerFolders.DrawEntry(o.data);
        }

        /// <summary>Đầu vòi phun chỗ khách nhận nước. Trả về tên vừa bấm ("" = tự động), null = không bấm.</summary>
        static string DrawSpouts(ElementData d, float width)
        {
            var lib = SceneBoard.Elements;
            var now = lib.SpoutOf(d);
            string hit = null;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Đầu vòi: " + (d.spout.Length > 0 ? d.spout : "tự động theo chất"), EditorStyles.miniBoldLabel);
                using (new EditorGUI.DisabledScope(d.spout.Length == 0))
                    if (GUILayout.Button("Tự động", EditorStyles.miniButton, GUILayout.Width(70f))) hit = "";
            }
            const float W = 50f;
            int cols = Mathf.Max(1, (int)(width / W));
            var area = GUILayoutUtility.GetRect(cols * W, (lib.spouts.Count + cols - 1) / cols * W, GUILayout.ExpandWidth(false));
            for (int i = 0; i < lib.spouts.Count; i++)
            {
                var s = lib.spouts[i];
                if (!s) continue;
                var r = new Rect(area.x + i % cols * W, area.y + i / cols * W, W - 4f, W - 4f);
                if (GUI.Button(r, new GUIContent("", s.name))) hit = s.name;
                if (s == now) { EditorGUI.DrawRect(r, new Color(1f, 0.8f, 0.1f)); EditorGUI.DrawRect(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), new Color(0.3f, 0.3f, 0.3f)); }
                GUI.DrawTexture(new Rect(r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f), s.texture, ScaleMode.ScaleToFit, true);
            }
            return hit;
        }
    }

    /// <summary>Thuộc tính của vòi đang chọn trong tab Scene.</summary>
    [CustomEditor(typeof(LevelHose))]
    class LevelHoseInspector : Editor
    {
        public override void OnInspectorGUI() => Draw((LevelHose)target, EditorGUIUtility.currentViewWidth - 40f);

        /// <summary>Dùng chung cho Inspector và cửa sổ Level Editor.</summary>
        public static void Draw(LevelHose h, float width)
        {
            GUILayout.Label("Vòi", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Đầu gốc", NameOf(h.anchor));
            EditorGUILayout.LabelField("Đầu cắm", NameOf(h.plug));
            bool pre = EditorGUILayout.Toggle("Cắm sẵn lúc vào tầng", h.preplugged);
            if (pre != h.preplugged)
            {
                Undo.RecordObject(h, "Cắm sẵn");
                h.preplugged = pre;
                if (!pre && h.solved.Attached) h.plug = h.solved;
            }
            DrawLength(h);
            DrawColor(h, width);
            EditorGUILayout.HelpBox("Kéo hai chấm ở đầu vòi vào miệng ống.\nThân vòi mờ = lúc vào tầng còn rời, người chơi phải cắm.\nMuốn làm bẫy: bật cắm sẵn rồi cắm vào miệng sai.", MessageType.None);
        }

        // dài nhất dưới 0.5 ô thì vòi kéo sang ngang không cong được
        const float Shortest = 0.3f, ShortestMax = 0.5f, Longest = 6f;

        /// <summary>Độ dài ngắn nhất / dài nhất (ô), mỗi số đặt tay hoặc để tự động. Áp cho mọi vòi đang chọn.</summary>
        static void DrawLength(LevelHose h)
        {
            float min = Length("Ngắn nhất (ô)", "Vòi còn rời nằm nghỉ dài chừng này, kéo cũng không ngắn hơn.", h.minLength, BoardGeometry.EyeRestLen, Shortest);
            if (min != h.minLength) Set(h, "Đổi độ dài ngắn nhất", o => { o.minLength = min; if (o.maxLength > 0f) o.maxLength = Mathf.Max(o.maxLength, min); });
            float max = Length("Dài nhất (ô)", "Kéo ra tới đây là hết, chỉ cắm được vào miệng trong tầm này.", h.maxLength, h.Reach, ShortestMax);
            if (max != h.maxLength) Set(h, "Đổi độ dài dài nhất", o => { o.maxLength = max; if (max > 0f) o.minLength = Mathf.Min(o.minLength, max); });
        }

        static float Length(string label, string tip, float now, float auto, float lowest)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool own = now > 0f;
                float v;
                using (new EditorGUI.DisabledScope(!own)) v = EditorGUILayout.Slider(new GUIContent(label, tip), own ? now : auto, lowest, Longest);
                bool wasOwn = own;
                own = !GUILayout.Toggle(!own, new GUIContent("Tự động", tip), GUILayout.Width(72f));
                return !own ? 0f : wasOwn && Mathf.Approximately(v, now) ? now : (float)Math.Round(v, 2);
            }
        }

        static void Set(LevelHose h, string undo, Action<LevelHose> change)
        {
            var all = new HashSet<LevelHose>(Selection.GetFiltered<LevelHose>(SelectionMode.Editable)) { h };
            var list = new List<LevelHose>(all);
            Undo.RecordObjects(list.ToArray(), undo);
            list.ForEach(change);
            SceneView.RepaintAll();
        }

        /// <summary>Màu vòi: cả màn một màu, chọn ở vòi nào cũng đổi hết. Ống cứng: chỉ các vòi đang chọn.</summary>
        static void DrawColor(LevelHose h, float width)
        {
            string color = h.color == "" ? SceneBoard.Elements.ColorOf("").id : h.color;
            var hit = LevelPart.Grid(width, LevelPart.Hoses, x => x.arg == color);
            if (hit == null || hit.arg == color) return;
            color = hit.arg;
            Set(h, "Đổi màu vòi", o => { o.color = color; o.preplugged |= color == HoseData.Pipe; });
            if (color != HoseData.Pipe) SceneBoard.OneHoseColor(h.transform.root, color, "Đổi màu vòi");
        }

        static string NameOf(LevelHose.End e) => e.Attached ? LevelEdit.NameOf(e.piece.data) : "(chưa gắn)";
    }
}
