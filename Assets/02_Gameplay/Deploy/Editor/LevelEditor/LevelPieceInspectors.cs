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
            if (ElementKinds.IsFree(d)) DrawCustomer(pieces);
            var to = LevelPart.Grid(width, LevelPart.ChoicesFor(d), d);
            if (to != null) { LevelWorld.Change(pieces, to); GUIUtility.ExitGUI(); }
        }

        static readonly string[] Sides = { "Dưới", "Trên", "Trái", "Phải" }, SidesDragged = { "Dưới", "Trên", "Trái", "Phải", "Tự kéo" };
        static readonly int[] SideDirs = { Dir.S, Dir.N, Dir.W, Dir.E };

        /// <summary>Chất khách cần, phía có miệng ống, cỡ tranh. Áp cho mọi khách đang chọn.</summary>
        static void DrawCustomer(List<LevelPiece> pieces)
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
        }
    }

    /// <summary>Thuộc tính của vòi đang chọn trong tab Scene.</summary>
    [CustomEditor(typeof(LevelHose))]
    class LevelHoseInspector : Editor
    {
        public override void OnInspectorGUI() => Draw((LevelHose)target);

        /// <summary>Dùng chung cho Inspector và cửa sổ Level Editor.</summary>
        public static void Draw(LevelHose h)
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
            bool auto = EditorGUILayout.Toggle("Tầm kéo vừa tới đích", h.reach <= 0f);
            float r = auto ? 0f : EditorGUILayout.Slider("Tầm kéo (ô)", h.reach > 0f ? h.reach : 1.2f, LevelRules.MinHoseReach, 3f);
            if (!Mathf.Approximately(r, h.reach)) { Undo.RecordObject(h, "Đổi tầm kéo"); h.reach = (float)Math.Round(r, 2); }
            EditorGUILayout.HelpBox("Kéo hai chấm ở đầu vòi vào miệng ống.\nVòi mờ = lúc vào tầng còn rời, người chơi phải cắm.\nMuốn làm bẫy: bật cắm sẵn rồi cắm vào miệng sai.", MessageType.None);
        }

        static string NameOf(LevelHose.End e) => e.Attached ? LevelEdit.NameOf(e.piece.data) : "(chưa gắn)";
    }
}
