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
                if (LevelEdit.CanTurn(d) && LevelStage.Current && GUILayout.Button("Xoay 90°", EditorStyles.miniButton, GUILayout.Width(70f))) LevelStage.Current.TurnSelected();
                GUILayout.FlexibleSpace();
            }
            var to = LevelPart.Grid(width, LevelPart.ChoicesFor(d), d);
            if (to != null) { LevelStage.Change(pieces, to); GUIUtility.ExitGUI(); }
            if (d.kind == ElementKinds.Customer) GUILayout.Label("Khách khung trên tự xếp đều. Kéo ngang để đổi thứ tự.", EditorStyles.wordWrappedMiniLabel);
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
