using System;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a None node of a list of nodes of <typeparamref name="T"/>, added by selecting the None row rather than canceling the picker, as Odin draws an empty reference field, whose click picks the node the same way.
    /// </summary>
    [DrawerPriority(0, 0, 2001)]
    internal sealed class NoneNodeDrawer<T> : OdinValueDrawer<ITransitionNode<T>>, IDisposable where T : class {
        private readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();

        protected override bool CanDrawValueProperty(InspectorProperty property) {
            return property.ValueEntry.WeakSmartValue is null;
        }

        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            var row = SectionRows.MarkFirstRow(EditorGUILayout.GetControlRect());
            var field = SirenixEditorGUI.PrefixRect(row, label, out var prefix);
            var id = GUIUtility.GetControlID(FocusType.Keyboard, row);
            var serialized = Property.Tree.UnitySerializedObject?.FindProperty(Property.UnityPropertyPath);
            if (serialized is not null) EditorGUI.BeginProperty(row, GUIContent.none, serialized);

            if (label is not null) GUI.Label(prefix, label);
            ReferenceFieldUtils.Draw(Property, field, id, "None", (field) => ShowPicker(this, field));

            if (serialized is not null) EditorGUI.EndProperty();

            static void ShowPicker(NoneNodeDrawer<T> @this, Rect field) {
                var edit = @this.input.Capture(@this.Property);
                NodeUtils.ShowAdd(field, typeof(T), true, make => edit( () => {
                    TransitionAssetEditing.AssignValues(@this.Property, "Change Transition Value", _ => make());
                }));
            }
        }

    }
}