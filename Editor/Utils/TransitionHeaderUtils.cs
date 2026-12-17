using RiseOn.Core.Editor;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    internal static class TransitionHeaderUtils {
        private const float FoldoutWidth = 16f;
        private const float Gap = 4f;

        internal static void Draw(InspectorProperty property, Rect row, GUIContent member, GUIContent type, GUIStyle typeStyle) {
            row = InspectorRects.Whole(row);
            var available = Mathf.Max(0f, row.width - FoldoutWidth);
            var memberBudget = Mathf.Min(EditorStyles.label.CalcSize(member).x, available * .6f);
            var typeWidth = Mathf.Min(typeStyle.CalcSize(type).x, Mathf.Max(0f, available - memberBudget - Gap));
            var typeRect = new Rect(row.xMax - typeWidth, row.y, typeWidth, row.height);
            var memberRect = new Rect(Mathf.Min(row.xMax, row.x + FoldoutWidth), row.y, Mathf.Max(0f, available - typeWidth - Gap), row.height);
            var foldout = InspectorRects.Draw(new Rect(row.x, row.y, Mathf.Max(0f, memberRect.xMax - row.x), row.height));
            row = InspectorRects.Draw(row);
            memberRect = InspectorRects.Draw(memberRect);
            typeRect = InspectorRects.Draw(typeRect);
            var previous = property.State.Expanded;
            var alt = Event.current.alt;
            var enabled = GUI.enabled;
            try {
                if (TransitionAssetEditing.IsReadOnly(property)) GUI.enabled = TransitionAssetEditor.BrowsingEnabled(property);
                property.State.Expanded = SirenixEditorGUI.Foldout(ref foldout, GUIUtility.GetControlID(FocusType.Passive, row), GUIContent.none, previous, true);
            } finally { GUI.enabled = enabled; }
            if (alt && previous != property.State.Expanded) Section.SetExpandedRecursively(property, property.State.Expanded);

            GUI.Label(memberRect, Clip(member, EditorStyles.label, memberRect.width), EditorStyles.label);
            GUI.Label(typeRect, Clip(type, typeStyle, typeRect.width), typeStyle);

            static GUIContent Clip(GUIContent content, GUIStyle style, float width) {
                var text = content.text;
                if (style.CalcSize(content).x <= width) return new GUIContent(text, string.IsNullOrEmpty(content.tooltip) ? text : content.tooltip);
                if (style.CalcSize(new GUIContent("…")).x > width) return new GUIContent(string.Empty, string.IsNullOrEmpty(content.tooltip) ? text : content.tooltip);

                var low = 0;
                var high = text.Length;
                while (low < high) {
                    var middle = (low + high + 1) / 2;
                    if (style.CalcSize(new GUIContent(text.Substring(0, middle) + "…")).x <= width) low = middle;
                    else high = middle - 1;
                }

                return new GUIContent(text.Substring(0, low) + "…", string.IsNullOrEmpty(content.tooltip) ? text : content.tooltip);
            }
        }
    }
}