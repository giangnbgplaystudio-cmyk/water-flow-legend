using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Inspector of a level asset: "Mở trong Level Editor" + summary per tầng; raw data read-only behind
    /// "Hiện dữ liệu kỹ thuật" (edit through the editor so Undo / view stay in sync).</summary>
    [CustomEditor(typeof(FLLevelData))]
    public class FLLevelDataInspector : Editor
    {
        bool _raw;

        public override void OnInspectorGUI()
        {
            var level = (FLLevelData)target;
            bool legacy = EditorUtility.IsPersistent(level);   // an old .asset level: the Level Editor edits Resources/Levels/Level_n.txt
            if (legacy)
            {
                EditorGUILayout.HelpBox("File .asset cũ (chỉ để tham khảo / kiểm tra validator). Level Editor đọc và lưu level ở " +
                                        FLLevelStore.LevelsDir + "/Level_n.txt.", MessageType.Info);
                if (GUILayout.Button("Chép level này thành file .txt mới (thêm vào cuối)", GUILayout.Height(30)))
                {
                    var copy = FLLevelTextMigration.ExportOne(level);
                    if (copy) FLLevelEditorWindow.OpenLevel(copy, 0);
                }
            }
            else if (GUILayout.Button("Mở trong Level Editor", GUILayout.Height(30))) FLLevelEditorWindow.OpenLevel(level, 0);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(FLGlossary.Level, FLFriendlyNames.Level(level), EditorStyles.boldLabel);
            if (FLLevelEditSession.IsTemplate(level))
                EditorGUILayout.LabelField(" ", FLEditorColors.GlyphLock + " " + FLGlossary.LevelMau, EditorStyles.miniLabel);
            for (int i = 0; i < level.segments.Count; i++)
            {
                var s = level.segments[i];
                if (s == null) continue;
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{FLFriendlyNames.Tang(i)} · {s.name}", $"{s.pieces.Count} mảnh, {s.hoseOrder.Count} ống mềm");
                    if (GUILayout.Button("Mở", GUILayout.Width(40))) FLLevelEditorWindow.OpenLevel(level, i);
                }
            }
            if (!string.IsNullOrEmpty(level.designerNotes)) EditorGUILayout.HelpBox(level.designerNotes, MessageType.None);
            EditorGUILayout.Space();
            _raw = EditorGUILayout.Foldout(_raw, FLGlossary.HienDuLieuKyThuat + " (chỉ xem)", true);
            if (_raw)
                using (new EditorGUI.DisabledScope(true))
                    DrawDefaultInspector();
        }

        [OnOpenAsset]
        public static bool OnOpenAsset(int instanceID, int line)
        {
            var level = EditorUtility.EntityIdToObject(instanceID) as FLLevelData;
            if (!level || EditorUtility.IsPersistent(level)) return false;   // old .asset: inspector only (see OnInspectorGUI)
            FLLevelEditorWindow.OpenLevel(level, 0);
            return true;
        }
    }
}
