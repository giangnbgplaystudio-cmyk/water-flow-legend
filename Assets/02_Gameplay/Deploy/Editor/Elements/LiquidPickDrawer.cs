using UnityEditor;
using UnityEngine;

namespace WaterFlow.EditorTools
{
    [CustomPropertyDrawer(typeof(LiquidPickAttribute))]
    sealed class LiquidPickDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect r, SerializedProperty p, GUIContent label)
        {
            var now = p.objectReferenceValue as LiquidDefinition;
            label = EditorGUI.BeginProperty(r, label, p);
            EditorGUI.showMixedValue = p.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            var pick = (LiquidType)EditorGUI.EnumPopup(r, label, now ? LiquidTable.TypeOf(now.id) : LiquidType.None);
            if (EditorGUI.EndChangeCheck())
            {
                var lib = AssetDatabase.LoadAssetAtPath<LiquidLibrary>(GamePaths.Data + "/LiquidLibrary.asset");
                p.objectReferenceValue = pick == LiquidType.None ? null : lib.Find(LiquidTable.IdOf(pick));
            }
            EditorGUI.showMixedValue = false;
            EditorGUI.EndProperty();
        }
    }
}
