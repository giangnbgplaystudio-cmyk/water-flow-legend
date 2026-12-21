using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Palette tab: icon grid of FLPieceLibrary by category. Click = placing tool, drag = drop into the Scene view.</summary>
    public class FLPalettePanel
    {
        const float Cell = 76f, IconSize = 64f;

        static readonly Dictionary<FLPieceCategory, string> CategoryNames = new Dictionary<FLPieceCategory, string>
        {
            { FLPieceCategory.StraightPipe, "Ống thẳng" }, { FLPieceCategory.AnglePipe, "Ống cong" }, { FLPieceCategory.TPipe, "Ống chữ T" },
            { FLPieceCategory.Converter, "Ống đặc biệt" }, { FLPieceCategory.Source, "Nguồn nước" }, { FLPieceCategory.Hose, "Ống mềm" },
            { FLPieceCategory.Room, "Phòng" }, { FLPieceCategory.Shower, "Vòi sen" }, { FLPieceCategory.Floor, "Sàn" },
            { FLPieceCategory.Backdrop, "Nền" }, { FLPieceCategory.Character, "Nhân vật" }, { FLPieceCategory.Marker, "Điểm đánh dấu" },
        };

        static readonly string[] Unsupported =
        {
            "Van (valve)", "Ống xoay", "Ống bị tắc", "Ống chữ thập", "Ống 45°", "Ống 3x3", "Ống chồng / vượt", "Đầu nối trang trí (skin)",
        };

        readonly Dictionary<FLPieceCategory, bool> _fold = new Dictionary<FLPieceCategory, bool>();
        string _search = "";
        Vector2 _scroll;
        FLPieceDefinition _pressed;
        Vector2 _pressPos;
        bool _unsupportedFold;

        public void OnGUI(FLLevelEditorWindow w, float width)
        {
            var lib = FLLevelEditSession.Library;
            if (!lib)
            {
                EditorGUILayout.HelpBox("Chưa có thư viện mảnh (Res/Pieces/FLPieceLibrary.asset).\nChạy Công cụ > 1. Tạo / cập nhật thư viện mảnh.", MessageType.Warning);
                if (GUILayout.Button("Tạo thư viện mảnh", GUILayout.Height(26)))
                    FLLevelEditorUtil.Defer(() =>
                    {
                        if (!EditorApplication.ExecuteMenuItem("FlowLegend/Level Editor/1. Generate Piece Library"))
                            FLLevelEditorUtil.Notify("Thư viện mảnh: " + FLLevelEditorUtil.NotReady);
                        FLLevelEditSession.ReloadLibrary();
                    });
                return;
            }

            using (new GUILayout.HorizontalScope())
            {
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                FLLevelEditTool.PickBackdrop = GUILayout.Toggle(FLLevelEditTool.PickBackdrop,
                    new GUIContent("Cho chọn nền", "Bật: bấm chọn được nền, sàn, phòng tắm trong Scene"), EditorStyles.miniButton, GUILayout.Width(90));
            }
            if (!FLLevelEditSession.IsOpen)
                EditorGUILayout.HelpBox("Mở một đoạn trong scene chỉnh sửa để đặt mảnh.", MessageType.Info);
            else if (FLLevelEditTool.Placing)
                EditorGUILayout.HelpBox($"Đang đặt: {Label(FLLevelEditTool.Placing)}. Bấm vào Scene để đặt (Shift: đặt tiếp), R xoay, Esc huỷ.", MessageType.None);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            int cols = Mathf.Max(1, Mathf.FloorToInt((width - 24f) / Cell));
            foreach (FLPieceCategory cat in Enum.GetValues(typeof(FLPieceCategory)))
            {
                var defs = new List<FLPieceDefinition>();
                foreach (var d in lib.pieces)
                    if (d && d.category == cat && d.showInPalette && Matches(d)) defs.Add(d);
                if (defs.Count == 0) continue;
                if (!_fold.TryGetValue(cat, out bool open)) open = true;
                open = EditorGUILayout.Foldout(open, $"{CategoryNames[cat]} ({defs.Count})", true, EditorStyles.foldoutHeader);
                _fold[cat] = open;
                if (!open) continue;
                for (int i = 0; i < defs.Count; i += cols)
                {
                    var row = GUILayoutUtility.GetRect(width - 24f, Cell + 14f);
                    for (int c = 0; c < cols && i + c < defs.Count; c++)
                        DrawCell(new Rect(row.x + c * Cell, row.y, Cell - 4f, Cell + 12f), defs[i + c]);
                }
            }

            GUILayout.Space(6);
            _unsupportedFold = EditorGUILayout.Foldout(_unsupportedFold, "Chưa hỗ trợ", true, EditorStyles.foldoutHeader);
            if (_unsupportedFold)
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.HelpBox("Các loại này chưa có logic trong game (runtime) hoặc chưa xuất mesh, nên chưa đặt được.\n" +
                        "Đầu nối (connector) không phải mảnh riêng: nó nằm sẵn ở mỗi đầu ống (chấm xanh = đầu nối ống mềm).\n" +
                        "Đồ trang trí: level 1 gốc chỉ có nền, sàn, phòng tắm. Muốn thêm loại mảnh mới xem Docs/LevelEditor_HuongDan.md.", MessageType.None);
                    foreach (var u in Unsupported) EditorGUILayout.LabelField("• " + u);
                }
            EditorGUILayout.EndScrollView();
        }

        bool Matches(FLPieceDefinition d)
        {
            if (string.IsNullOrEmpty(_search)) return true;
            string s = _search.ToLowerInvariant();
            return (d.displayName ?? "").ToLowerInvariant().Contains(s) || (d.id ?? "").ToLowerInvariant().Contains(s);
        }

        static string Label(FLPieceDefinition d) => string.IsNullOrEmpty(d.displayName) ? d.id : d.displayName;

        void DrawCell(Rect r, FLPieceDefinition def)
        {
            var e = Event.current;
            bool active = FLLevelEditTool.Placing == def;
            bool hover = r.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, active ? new Color(0.2f, 0.5f, 0.9f, 0.45f) : hover ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.12f));
                var iconRect = new Rect(r.x + (r.width - IconSize) * 0.5f, r.y + 2f, IconSize, IconSize);
                Texture tex = Icon(def);
                if (tex) GUI.DrawTexture(iconRect, tex, ScaleMode.ScaleToFit, true);
                else GUI.Label(iconRect, def.id, EditorStyles.centeredGreyMiniLabel);
                var lr = new Rect(r.x, r.y + IconSize + 2f, r.width, r.height - IconSize - 2f);
                GUI.Label(lr, Label(def), new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, wordWrap = true, clipping = TextClipping.Clip });
            }
            GUI.Label(r, new GUIContent("", $"{Label(def)}\n{def.id}\nBấm: đặt bằng chuột. Kéo thả vào Scene."), GUIStyle.none);

            switch (e.type)
            {
                case EventType.MouseDown when hover && e.button == 0:
                    _pressed = def; _pressPos = e.mousePosition;
                    e.Use();
                    break;
                case EventType.MouseDrag when _pressed == def && (e.mousePosition - _pressPos).magnitude > 6f:
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.SetGenericData("FLPieceDefinition", def);
                    DragAndDrop.objectReferences = new Object[] { def };
                    DragAndDrop.StartDrag(Label(def));
                    _pressed = null;
                    e.Use();
                    break;
                case EventType.MouseUp when _pressed == def:
                    _pressed = null;
                    if (hover) FLLevelEditTool.BeginPlacing(def);
                    e.Use();
                    break;
            }
        }

        static Texture Icon(FLPieceDefinition def)
        {
            // one icon for both modes: the 2D build bakes its sprites from these same 3D renderers (FLSpriteBaker)
            if (def.icon) return def.icon;
            if (def.prefab3D) return AssetPreview.GetAssetPreview(def.prefab3D) ?? AssetPreview.GetMiniThumbnail(def.prefab3D);
            return null;
        }
    }
}
