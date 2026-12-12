using System;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using RiseOn.Utils.Editor;
using RiseOn.Utils.Editor.SearchWindow;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Editor {
    /// <summary>
    /// Odin's object field for an object targeted as <c>T</c>, a target's or an unbound target's preview object: it takes a <c>T</c> or what holds one, a GameObject or a component with a <c>T</c> component beside it, as <c>T</c> may be an interface, and names <c>T</c> in place of the object's own type, which Odin names.
    /// </summary>
    internal static class TargetFieldUtils {
        // The room Odin's object field keeps for its button opening the object in an inspector of its own, the pencil.
        private const float OpenButtonWidth = 20f;
        private static readonly GUIStyle TitleStyle = new GUIStyle(SirenixGUIStyles.Label) { clipping = TextClipping.Ellipsis };

        /// <summary>
        /// Draws the field holding <paramref name="current"/>; true when a pick changed it, with one validated holder per owner, null entries for None.<br/>
        /// A pick holding no <typeparamref name="T"/> changes nothing.
        /// </summary>
        /// <param name="prefix">Put before the object's name, such as <c>Preview </c> for a field that only previews.</param>
        public static bool Draw<T>(Rect rect, Object current, out Object[] picked, Action<Object[]> onPicked, string prefix = null, InspectorProperty property = null) where T : class {
            var whole = InspectorRects.Whole(rect);
            rect = InspectorRects.Draw(rect);
            picked = null;
            var evt = Event.current;
            // Control identity must survive Layout's dummy rect and the later input rect.
            var controlName = $"RiseOn.TargetObjectField.{GUIUtility.GetControlID(FocusType.Passive)}";
            var focused = GUI.GetNameOfFocusedControl() == controlName;
            var pickerRight = current ? rect.xMax - OpenButtonWidth : rect.xMax;
            var button = new Rect(pickerRight - 19f, rect.y, 19f, rect.height);
            if (GUI.enabled && property is not null && (focused && IsPickerActivation(evt)
                || evt.type is EventType.MouseDown && evt.button is 0 && button.Contains(evt.mousePosition))) {
                evt.Use();
                var owner = property.Tree.WeakTargets.OfType<Object>().FirstOrDefault();
                var choices = TransitionAssetPicker.Targets(owner, typeof(T));
                ChoiceSearchWindow.Open(rect, typeof(T).Name, choices, value => {
                    var accepted = Resolve(value, true);
                    if (accepted is not null) onPicked(accepted);
                }, selected: current, search: true);
                return false;
            }
            if (GUI.enabled && evt.type is EventType.DragUpdated or EventType.DragPerform && rect.Contains(evt.mousePosition)) {
                var mapped = TransitionFieldDrawing.TryDrop(out var raw, evt.type is EventType.DragPerform) ? Resolve(raw, evt.type is EventType.DragPerform) : null;
                DragAndDrop.visualMode = mapped is not null ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                if (evt.type is EventType.DragPerform && mapped is not null) {
                    DragAndDrop.AcceptDrag();
                    picked = mapped;
                    evt.Use();
                    return true;
                }
                evt.Use();
            }

            Object[] Resolve(Object raw, bool report) => property is null
                ? TransitionFieldDrawing.Preflight(new Object[] { null }, raw, _ => typeof(T), report: report)
                : TransitionFieldDrawing.MapSelection(property, raw, typeof(T), report);

            var isRetitled = Event.current.type is EventType.Repaint && !EditorGUI.showMixedValue;
            var contentColor = GUI.contentColor;
            if (isRetitled) GUI.contentColor = Color.clear;

            EditorGUI.BeginChangeCheck();
            GUI.SetNextControlName(controlName);
            var field = SirenixEditorFields.UnityObjectField(rect, current, typeof(Object), true);
            GUI.contentColor = contentColor;
            if (isRetitled) DrawTitle(whole, current, prefix);

            picked = null;
            if (!EditorGUI.EndChangeCheck()) return false;

            var accepted = Resolve(field, true);
            if (accepted is null) return false;
            picked = accepted;
            return true;

            static bool IsPickerActivation(Event evt) =>
                evt.type is EventType.KeyDown && evt.keyCode is KeyCode.Space or KeyCode.Return or KeyCode.KeypadEnter;

            // The object's icon and name, then T's name, where and as Odin draws its object field's text.
            static void DrawTitle(Rect field, Object current, string prefix) {
                var text = $"{prefix}{(current != null ? current.name : "None")} ({(typeof(T).IsGenericType ? typeof(T).GetNiceName() : ObjectNames.NicifyVariableName(typeof(T).Name))})";
                var icon = current != null ? EditorGUIUtility.ObjectContent(current, current.GetType()).image : null;

                var title = field;
                title.width -= field.height + OpenButtonWidth;
                title = title.Padding(0f, 2f);
                if (icon == null) title.x += 2f;
                title = title.AddXMin(2f);

                var iconSize = EditorGUIUtility.GetIconSize();
                EditorGUIUtility.SetIconSize(new Vector2(12f, 12f));
                // One clipped label owns both the visible ellipsis and the complete tooltip.
                GUI.Label(InspectorRects.Draw(title), new GUIContent(text, icon, text), TitleStyle);
                EditorGUIUtility.SetIconSize(iconSize);
            }
        }
    }
}