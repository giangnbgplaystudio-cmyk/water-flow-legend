using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Inspector of a level asset: "open in Level Editor" + summary; raw data read-only (edit through the editor so Undo / view stay in sync).</summary>
    [CustomEditor(typeof(FLLevelData))]
    public class FLLevelDataInspector : Editor
    {
        bool _raw;

        public override void OnInspectorGUI()
        {
            var level = (FLLevelData)target;
            if (GUILayout.Button("Mở trong Level Editor", GUILayout.Height(30))) FLLevelEditorWindow.OpenLevel(level, 0);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Level", FLLevelEditorUtil.LevelLabel(level), EditorStyles.boldLabel);
            for (int i = 0; i < level.segments.Count; i++)
            {
                var s = level.segments[i];
                if (s == null) continue;
                using (new GUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{i + 1}. {s.name}", $"{s.pieces.Count} mảnh, {s.hoseOrder.Count} ống mềm");
                    if (GUILayout.Button("Mở", GUILayout.Width(40))) FLLevelEditorWindow.OpenLevel(level, i);
                }
            }
            if (!string.IsNullOrEmpty(level.designerNotes)) EditorGUILayout.HelpBox(level.designerNotes, MessageType.None);
            EditorGUILayout.Space();
            _raw = EditorGUILayout.Foldout(_raw, "Dữ liệu thô (chỉ xem)", true);
            if (_raw)
                using (new EditorGUI.DisabledScope(true))
                    DrawDefaultInspector();
        }

        [OnOpenAsset]
        public static bool OnOpenAsset(int instanceID, int line)
        {
            var level = EditorUtility.EntityIdToObject(instanceID) as FLLevelData;
            if (!level) return false;
            FLLevelEditorWindow.OpenLevel(level, 0);
            return true;
        }
    }
}
