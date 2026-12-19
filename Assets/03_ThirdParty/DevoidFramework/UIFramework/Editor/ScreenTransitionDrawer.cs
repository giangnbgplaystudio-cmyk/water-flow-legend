using UnityEditor;
using UnityEngine;

namespace deVoid.UIFramework.Editor
{
    /// <summary>
    /// Draws a <see cref="ScreenTransition"/> as a source dropdown followed by only the
    /// reference field that matches the selected source.
    /// </summary>
    [CustomPropertyDrawer(typeof(ScreenTransition))]
    public class ScreenTransitionDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            SerializedProperty sourceProp = property.FindPropertyRelative("source");
            SerializedProperty componentProp = property.FindPropertyRelative("component");
            SerializedProperty scriptableProp = property.FindPropertyRelative("scriptable");

            float line = EditorGUIUtility.singleLineHeight;
            float spacing = EditorGUIUtility.standardVerticalSpacing;

            // Row 1: source dropdown
            Rect sourceRect = new Rect(position.x, position.y, position.width, line);
            EditorGUI.PropertyField(sourceRect, sourceProp, label);

            var source = (ScreenTransition.SourceType)sourceProp.enumValueIndex;
            if (source == ScreenTransition.SourceType.None)
            {
                EditorGUI.EndProperty();
                return;
            }

            // Row 2: matching reference field, indented
            Rect refRect = new Rect(position.x, position.y + line + spacing, position.width, line);
            EditorGUI.indentLevel++;
            switch (source)
            {
                case ScreenTransition.SourceType.Component:
                    EditorGUI.PropertyField(refRect, componentProp, new GUIContent("Component"));
                    break;
                case ScreenTransition.SourceType.Scriptable:
                    EditorGUI.PropertyField(refRect, scriptableProp, new GUIContent("Asset"));
                    break;
            }
            EditorGUI.indentLevel--;

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float line = EditorGUIUtility.singleLineHeight;
            float spacing = EditorGUIUtility.standardVerticalSpacing;

            SerializedProperty sourceProp = property.FindPropertyRelative("source");
            var source = (ScreenTransition.SourceType)sourceProp.enumValueIndex;

            // Dropdown only when None, dropdown + ref field otherwise
            return source == ScreenTransition.SourceType.None ? line : line * 2 + spacing;
        }
    }
}
