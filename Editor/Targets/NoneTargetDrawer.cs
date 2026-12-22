using System;
using Object = UnityEngine.Object;
using RiseOn.Core.Editor.SearchWindow;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a None target, added by selecting the None row rather than canceling the picker, as Odin draws an empty reference field, whose click picks it the same way: a GameObject beside the field, then the type to target it as.<br/>
    /// Odin's own picker for it cannot build a <see cref="TransitionTarget{T}"/>.
    /// </summary>
    [DrawerPriority(0, 0, 2001)]
    internal sealed class NoneTargetDrawer : OdinValueDrawer<ITransitionTarget>, IDisposable {
        internal readonly TransitionInput input = new();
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


        }
        internal static void ShowPicker(NoneTargetDrawer @this, Rect field) {
            var edit = @this.input.Capture(@this.Property);
            PickerOpening.Open(field, "Target", TargetTypeUtils.ListHierarchyChoices(@this.Property.Tree.WeakTargets[0] as Object), ((Object Holder, Type Type) choice) => {
                edit(() => {
                    var mapped = TransitionFieldDrawing.MapSelection(@this.Property, choice.Holder, choice.Type);
                    if (mapped is null) return;
                    TransitionAssetEditing.AssignValues(@this.Property, "Assign Transition Target", index => TargetTypeUtils.Create(choice.Type, mapped[index]));
                });
                InternalEditorUtility.RepaintAllViews();
            });
        }
    }
}