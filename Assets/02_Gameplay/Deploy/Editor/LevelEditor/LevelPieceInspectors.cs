using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    /// <summary>Thuộc tính của mảnh đang chọn trong tab Scene.</summary>
    [CustomEditor(typeof(LevelPiece))]
    class LevelPieceInspector : Editor
    {
        static readonly string[] ShapeIds = { "I", "L", "T" }, ShapeNames = { "Thẳng", "L", "T" };
        static readonly string[] TankIds = { ElementIds.Gas, ElementIds.Xang, ElementIds.Soap }, TankNames = { "Gas", "Xăng", "Xà bông" };
        static readonly string[] ValveIds = { "", ElementIds.ValveLocked, ElementIds.ValveDecoy }, ValveNames = { "Không van", "Van khoá sẵn", "Bình mồi (van mở)" };

        static string Pick(string label, string cur, string[] ids, string[] names)
        {
            int i = EditorGUILayout.Popup(label, Array.IndexOf(ids, cur), names);
            return i >= 0 ? ids[i] : cur;
        }

        static string PickCustomer(string cur, bool allowMix)
        {
            var l = new List<CustomerTable.Entry>();
            foreach (var c in CustomerTable.All) if (allowMix || c.recipe.Length == 1) l.Add(c);
            return Pick("Khách", cur, l.ConvertAll(c => c.id).ToArray(),
                l.ConvertAll(c => c.name + " (" + string.Join(" + ", Array.ConvertAll(c.recipe, LevelEdit.LiquidName)) + ")").ToArray());
        }

        public override void OnInspectorGUI()
        {
            var o = (LevelPiece)target;
            var d = o.data;
            GUILayout.Label(LevelEdit.NameOf(d), EditorStyles.boldLabel);
            switch (d.kind)
            {
                case ElementKinds.Joint:
                {
                    string sh = Pick("Hình", d.shape, ShapeIds, ShapeNames);
                    bool rot = EditorGUILayout.Toggle("Người chơi xoay được", d.rotatable);
                    if (sh != d.shape || rot != d.rotatable) Edit(o, () => LevelEdit.SetJoint(d, sh, rot));
                    break;
                }
                case ElementKinds.Tub:
                {
                    int taps = EditorGUILayout.IntPopup("Số vòi", d.ports.Count, new[] { "1 vòi", "2 vòi" }, new[] { 1, 2 });
                    if (taps != d.ports.Count) Edit(o, () => LevelEdit.SetTub(d, taps));
                    break;
                }
                case ElementKinds.TankCorner:
                case ElementKinds.TankMid:
                {
                    string q = Pick("Chất", d.liquid, TankIds, TankNames);
                    if (q != d.liquid) Edit(o, () => d.liquid = q);
                    if (d.kind != ElementKinds.TankCorner) break;
                    string v = Pick("Van", d.valve, ValveIds, ValveNames);
                    if (v != d.valve) Edit(o, () => LevelEdit.SetValve(d, v));
                    break;
                }
                case ElementKinds.Customer:
                case ElementKinds.CustomerMid:
                {
                    string c = PickCustomer(d.customerId, d.kind == ElementKinds.Customer);
                    if (c != d.customerId) Edit(o, () => LevelEdit.SetCustomer(d, c));
                    if (d.kind == ElementKinds.Customer) EditorGUILayout.HelpBox("Khách khung trên tự xếp đều. Kéo ngang để đổi thứ tự.", MessageType.None);
                    break;
                }
            }
            if (LevelEdit.CanTurn(d) && LevelStage.Current && GUILayout.Button("Xoay 90°")) LevelStage.Current.TurnSelected();
        }

        static void Edit(LevelPiece o, Action a) { Undo.RecordObject(o, "Sửa mảnh"); a(); EditorUtility.SetDirty(o); }
    }

    /// <summary>Thuộc tính của vòi đang chọn trong tab Scene.</summary>
    [CustomEditor(typeof(LevelHose))]
    class LevelHoseInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var h = (LevelHose)target;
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
            float r = auto ? 0f : EditorGUILayout.Slider("Tầm kéo (ô)", h.reach > 0f ? h.reach : 1.2f, 0.7f, 3f);
            if (!Mathf.Approximately(r, h.reach)) { Undo.RecordObject(h, "Đổi tầm kéo"); h.reach = (float)Math.Round(r, 2); }
            EditorGUILayout.HelpBox("Kéo hai chấm ở đầu vòi vào miệng ống.\nVòi mờ = lúc vào tầng còn rời, người chơi phải cắm.\nMuốn làm bẫy: bật cắm sẵn rồi cắm vào miệng sai.", MessageType.None);
        }

        static string NameOf(LevelHose.End e) => e.Attached ? LevelEdit.NameOf(e.piece.data) : "(chưa gắn)";
    }
}
