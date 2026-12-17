using System;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    // Scoped Transition field: GenericTypePicker is opened only on input. Do not
    // call Odin's PolymorphicObjectField here: even a supplied title consults its
    // global TypeRegistry while repainting. The Odin drag protocol is retained.
    internal static class ReferenceFieldUtils {
        public static void Draw(InspectorProperty property, Rect field, int id, string title, Action<Rect> pick) {
            var entry = property.ValueEntry;
            var value = entry.WeakSmartValue;
            var current = Event.current;
            var editable = GUI.enabled && entry.IsEditable && !TransitionAssetEditing.IsReadOnly(property);
            using var disabled = new EditorGUI.DisabledScope(!editable);
            if (editable && current.type == EventType.MouseDown && current.button == 0 && field.Contains(current.mousePosition)) {
                GUIUtility.keyboardControl = id;
                pick(field);
                current.Use();
            }
            if (editable && current.type == EventType.KeyDown && GUIUtility.keyboardControl == id &&
                (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter || current.keyCode == KeyCode.Space)) {
                pick(field);
                current.Use();
            }

            // Same allowMove/allowSwap/allowSceneObjects arguments as Odin's
            // current polymorphic reference field. Keep its accepted-drop ID.
            var dropped = editable
                ? DragAndDropUtilities.DragAndDropZone(field, value, entry.BaseValueType, true, true, false)
                : value;
            var dragId = DragAndDropUtilities.PrevDragAndDropId;
            var explicitAssignment = false;
            if (editable && current.type == EventType.KeyDown && GUIUtility.keyboardControl == id &&
                (current.control || current.command) && !current.shift && !current.alt) {
                if (current.keyCode == KeyCode.C && value != null) {
                    Clipboard.Copy(value, value is UnityEngine.Object ? CopyModes.CopyReference : CopyModes.DeepCopy);
                    current.Use();
                } else if (current.keyCode == KeyCode.V && Clipboard.CanPaste(entry.BaseValueType)) {
                    dropped = Clipboard.Paste();
                    explicitAssignment = true;
                    current.Use();
                }
            }
            if (editable && current.type == EventType.KeyDown && GUIUtility.keyboardControl == id &&
                (current.keyCode == KeyCode.Backspace || (current.keyCode == KeyCode.Delete && !current.shift))) {
                dropped = null;
                explicitAssignment = true;
                current.Use();
            }
            if (NeedsAssignment(property, dropped, explicitAssignment)) {
                var pending = new PendingDrop(property, dropped);
                property.Tree.DelayActionUntilRepaint(() => pending.Apply(property));
                GUIHelper.RequestRepaint();
            }

            if (current.type != EventType.Repaint) return;
            var mixed = entry.ValueState == PropertyValueState.ReferenceValueConflict;
            var tooltip = value?.GetType().GetNiceName() ?? string.Empty;
            var content = new GUIContent(mixed ? "— Conflict" : " " + title, tooltip);
            var hovered = field.Contains(current.mousePosition);
            var accepted = editable && DragAndDropUtilities.IsDragging && DragAndDropUtilities.HoveringAcceptedDropZone == dragId;
            var previousMixed = EditorGUI.showMixedValue;
            try {
                EditorGUI.showMixedValue = mixed;
                EditorStyles.objectField.Draw(field, GUIContent.none, hovered, false, accepted, GUIUtility.keyboardControl == id);
                var button = field; button.xMin = Mathf.Max(field.xMin, field.xMax - field.height);
                EditorStyles.popup.Draw(button, GUIContent.none, hovered, false, false, false);
                var caption = field; caption.xMax = button.xMin;
                GUI.Label(caption, content, EditorStyles.label);
            } finally { EditorGUI.showMixedValue = previousMixed; }
        }

        // Explicit keyboard/paste intent must compare every owner, while repainting a
        // mixed selection must not turn the first owner's value into an assignment.
        internal static bool NeedsAssignment(InspectorProperty property, object dropped, bool explicitAssignment) {
            var entry = property.ValueEntry;
            if (!ReferenceEquals(dropped, entry.WeakSmartValue)) return true;
            if (!explicitAssignment) return false;
            for (var index = 0; index < entry.ValueCount; index++)
                if (!ReferenceEquals(entry.WeakValues[index], dropped)) return true;
            return false;
        }

        // Kept separate from IMGUI for regression tests. A delayed drop must not
        // land in a different selection/field or overwrite an intervening edit.
        // Odin disposes registered property components when its property/tree
        // setup is released. The pending operation holds that exact lifetime,
        // so a retained InspectorProperty cannot revive an old callback.
        private sealed class DropLifetime : PropertyComponent, IDisposable {
            internal bool Alive { get; private set; } = true;
            internal DropLifetime(InspectorProperty property) : base(property) { }
            public void Dispose() => Alive = false;
        }
        private sealed class DropLifetimeProvider : ComponentProvider {
            public override PropertyComponent CreateComponent(InspectorProperty property) => new DropLifetime(property);
        }

        internal sealed class PendingDrop {
            private readonly PropertyTree tree;
            private readonly string path;
            private readonly object[] targets;
            private readonly object[] previous;
            private readonly object dropped;
            private readonly DropLifetime lifetime;
            private bool consumed;

            internal PendingDrop(InspectorProperty property, object dropped) {
                property.Update(true);
                tree = property.Tree; path = property.Path;
                if (!tree.ComponentProviders.OfType<DropLifetimeProvider>().Any()) tree.ComponentProviders.Add(new DropLifetimeProvider());
                lifetime = property.GetComponent<DropLifetime>();
                targets = tree.WeakTargets.Cast<object>().ToArray();
                previous = Enumerable.Range(0, property.ValueEntry.ValueCount).Select(i => property.ValueEntry.WeakValues[i]).ToArray();
                this.dropped = dropped;
            }

            internal bool Apply(InspectorProperty property, Func<string, string, bool> confirm = null) {
                if (!IsCurrent(property)) return false;
                var lost = previous.Count(value => value != null && value.GetType() != dropped?.GetType());
                if (!TransitionAssetEditing.ConfirmTypeChange(previous.Select(value => value?.GetType()), dropped?.GetType(), lost, confirm, loss: "values")) return false;
                if (!IsCurrent(property)) return false;
                var mapped = TransitionAssignment.PreflightValues(property, dropped);
                if (mapped == null || !IsCurrent(property)) return false;
                consumed = true;
                TransitionAssetEditing.AssignValues(property, "Assign Transition Value", index => mapped[index]);
                return true;

                bool IsCurrent(InspectorProperty property) {
                    if (consumed || !lifetime.Alive || property == null || !ReferenceEquals(tree, property.Tree) || property.Path != path ||
                        property.ValueEntry == null || !property.ValueEntry.IsEditable || TransitionAssetEditing.IsReadOnly(property) ||
                        targets.Length != tree.WeakTargets.Count || previous.Length != property.ValueEntry.ValueCount) return false;
                    for (var i = 0; i < targets.Length; i++) {
                        if (!ReferenceEquals(targets[i], tree.WeakTargets[i])) return false;
                        if (targets[i] is UnityEngine.Object owner && !owner) return false;
                    }
                    property.Update(true);
                    for (var i = 0; i < previous.Length; i++) if (!ReferenceEquals(previous[i], property.ValueEntry.WeakValues[i])) return false;
                    return lifetime.Alive && (dropped == null || property.ValueEntry.BaseValueType.IsInstanceOfType(dropped));
                }
            }
        }
    }
}