using System;
using System.Reflection;
using System.Linq;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a modifier or source field as Odin draws any <c>[SerializeReference]</c> field, with Odin's own field and foldout, but titled with the block's short name, such as <c>Multiplication</c>, by its type registry name: the target and value types are left out, as the field already fixes them, and the full type shows as the tooltip.<br/>
    /// A click on the field opens <see cref="GenericTypePicker"/> with the field's rules in place of Odin's selector.<br/>
    /// A block holding a single field drawn on one line, such as <c>Constant</c>, takes one row: the value column split in two halves, the block's field on the left, as any block field, and its one field on the right.
    /// </summary>
    [DrawerPriority(0, 0, 3000.5)]
    internal sealed class TransitionBlockAttributeDrawer : OdinAttributeDrawer<TransitionBlockAttribute>, IDisposable {
        private readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();
        protected override bool CanDrawAttributeProperty(InspectorProperty property) {
            return property.ValueEntry is not null && property.ValueEntry.BaseValueType.IsInterface;
        }

        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            var single = FindSingleLineField(this);
            if (single is not null) {
                DrawInline(this, label, single);
                return;
            }

            var row = EditorGUILayout.GetControlRect();
            var field = SirenixEditorGUI.PrefixRect(row, label, out var prefix);
            var id = GUIUtility.GetControlID(FocusType.Keyboard, row);
            var value = Property.ValueEntry.WeakSmartValue;
            var hasChildren = value is not null && Property.Children.Count is > 0;

            var serialized = Property.Tree.UnitySerializedObject?.FindProperty(Property.UnityPropertyPath);
            if (serialized is not null) EditorGUI.BeginProperty(row, GUIContent.none, serialized);

            GUIHelper.PushIndentLevel(0);
            if (hasChildren) {
                var wasExpanded = Property.State.Expanded;
                var alt = Event.current.alt;
                Property.State.Expanded = label is not null
                    ? SirenixEditorGUI.Foldout(ref prefix, id, label, Property.State.Expanded, true)
                    : SirenixEditorGUI.Foldout(ref field, id, GUIContent.none, Property.State.Expanded, false);
                if (alt && wasExpanded != Property.State.Expanded) Section.SetExpandedRecursively(Property, Property.State.Expanded);
            } else if (label is not null) {
                GUI.Label(prefix, label);
            }

            ReferenceFieldUtils.Draw(Property, field, id, GetName(value), (under) => Pick(this, under));
            GUIHelper.PopIndentLevel();

            if (serialized is not null) EditorGUI.EndProperty();

            if (SirenixEditorGUI.BeginFadeGroup(this, hasChildren && Property.State.Expanded)) {
                GUIHelper.PushIndentLevel(EditorGUI.indentLevel + 1);
                foreach (var child in Property.Children) child.Draw();
                GUIHelper.PopIndentLevel();
            }

            SirenixEditorGUI.EndFadeGroup();

            // The block's one field when it is its only one and Unity draws it on one line; null otherwise, the block drawn as any reference field.
            static InspectorProperty FindSingleLineField(TransitionBlockAttributeDrawer @this) {
                if (@this.Property.ValueEntry.WeakSmartValue is null || @this.Property.Children.Count is not 1) return null;

                var field = @this.Property.Children[0];
                var type = field.ValueEntry?.TypeOfValue;
                if (type is null) return null;

                return RectFieldUtility.CanDraw(type) ? field : null;
            }

            // The label, then the value column in two halves: the block, then its one field.
            // Drawn in rects worked out here rather than by the layout, as the Ease row is, so the halves line up to the pixel from row to row.
            static void DrawInline(TransitionBlockAttributeDrawer @this, GUIContent label, InspectorProperty field) {
                var row = EditorGUILayout.GetControlRect();
                var value = SirenixEditorGUI.PrefixRect(row, label, out var prefix);
                if (label is not null) GUI.Label(prefix, label);

                RectFieldUtility.Split(InspectorRects.Whole(value), out var left, out var right);
                left = InspectorRects.Draw(left);
                right = InspectorRects.Draw(right);
                var id = GUIUtility.GetControlID(FocusType.Keyboard, left);
                GUIHelper.PushIndentLevel(0);
                ReferenceFieldUtils.Draw(@this.Property, left, id, GetName(@this.Property.ValueEntry.WeakSmartValue), (under) => Pick(@this, under));
                RectFieldUtility.Draw(field, right);
                GUIHelper.PopIndentLevel();
            }

            // The block's registry name, or its class name without the generic arguments.
            static string GetName(object value) {
                if (value is null) return "None";

                var type = value.GetType();
                var name = type.GetCustomAttribute<TypeRegistryItemAttribute>()?.Name;
                if (!string.IsNullOrEmpty(name)) return name;

                return type.IsGenericType ? type.Name[..type.Name.IndexOf('`')] : type.Name;
            }

            // The picker uses the field's title.
            static void Pick(TransitionBlockAttributeDrawer @this, Rect under) {
                var revision = @this.input.Revision;
                var previous = Enumerable.Range(0, @this.Property.ValueEntry.ValueCount).Select(index => @this.Property.ValueEntry.WeakValues[index]).ToArray();
                PickerOpening.GenericType(under, @this.Property.ValueEntry.BaseValueType, @this.Attribute, type => {
                    if (!@this.input.CanEdit(@this.Property, revision)) return;
                    @this.Property.Update(true);
                    if (@this.input.CanEdit(@this.Property, revision) && previous.Length == @this.Property.ValueEntry.ValueCount && previous.Where((value, index) => !ReferenceEquals(value, @this.Property.ValueEntry.WeakValues[index])).Any() is false) Assign(@this, type);
                }, @this.Property.NiceName);
            }

            // The value changes on the Inspector's next repaint, which is made to happen now.
            static void Assign(TransitionBlockAttributeDrawer @this, Type type) {
                if (!@this.input.CanEdit(@this.Property)) return;
                var previous = Enumerable.Range(0, @this.Property.ValueEntry.ValueCount).Select(index => @this.Property.ValueEntry.WeakValues[index]).ToArray();
                var revision = @this.input.Revision;
                @this.input.Run(@this.Property, () => {
                    @this.Property.Update(true);
                    if (!@this.input.CanEdit(@this.Property, revision)) return;
                    if (previous.Length != @this.Property.ValueEntry.ValueCount || previous.Where((value, index) => !ReferenceEquals(value, @this.Property.ValueEntry.WeakValues[index])).Any()) return;
                    var next = type is null ? null : Activator.CreateInstance(type);
                    var old = Enumerable.Range(0, @this.Property.ValueEntry.ValueCount).Select(index => @this.Property.ValueEntry.WeakValues[index]).ToArray();
                    var lost = old.Count(value => value is not null && value.GetType() != next?.GetType());
                    if (!TransitionAssetEditing.ConfirmTypeChange(old.Select(value => value?.GetType()), next?.GetType(), lost, loss: "values")) return;
                    var mapped = TransitionAssignment.PreflightValues(@this.Property, next);
                    if (mapped is null) return;
                    TransitionAssetEditing.AssignValues(@this.Property, "Change Transition Value", index => mapped[index]);
                });
                InternalEditorUtility.RepaintAllViews();
            }
        }

    }
}