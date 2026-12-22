using System;
using System.Linq;
using RiseOn.Serialization;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    internal sealed class TransitionPriorityDrawer : OdinValueDrawer<TransitionPriority>, IDisposable {
        internal readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();
        internal static bool ShowFoldoutArrow(int sharedCount) => sharedCount > 0;
        private readonly SectionRows rows = new();
        private int selected = -1;
        private int expandedWarning = -1;

        protected override void Initialize() {
            foreach (var item in Property.Children[nameof(TransitionPriority.items)].Children) item.State.Expanded = false;
        }

        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            var priority = ValueEntry.SmartValue;
            if (priority is null) return;
            var locked = TransitionAssetEditing.IsReadOnly(Property);
            var wasEnabled = GUI.enabled;
            var properties = Property.Children[nameof(TransitionPriority.items)].Children;
            Action<int, int> move = (from, to) => Move(this, from, to);
            Action<int> remove = index => Remove(this, index);
            var count = Math.Min(properties.Count, Priorities(this).Min(value => value.items.Count));
            if (Priorities(this).Select(value => value.items.Count).Distinct().Skip(1).Any()) HelpBoxUtility.Draw("Selected lists have different counts. Shared rows edit every list; + appends to each list.", MessageType.Info);
            if (Property.Parent?.ValueEntry.WeakSmartValue is ITransitionField) {
                Property.Context.GetGlobal<Action<Rect>>("Transition.Add", (Action<Rect>)null).Value = _ => AddItem(this);
                rows.Draw(count, index => DrawItem(this, priority, locked, wasEnabled, index), "Nothing animates. Press + to add a rule.", move, remove, marksFirstRow: true, isSelected: i => i == selected, select: (i, _) => selected = i);
                return;
            }

            try {
                GUI.enabled = locked ? TransitionAssetEditor.BrowsingEnabled(Property) : wasEnabled;
                using (var section = Section.Foldout(Property, label?.text ?? "Priority list", buttons: locked ? 0 : 1, padded: false, showArrow: ShowFoldoutArrow(count))) {
                    GUI.enabled = wasEnabled;
                    if (!locked && section.Button(0, SdfIconType.Plus, "Add priority item")) AddItem(this);
                    if (section.Open) rows.Draw(count, index => DrawItem(this, priority, locked, wasEnabled, index), "Nothing animates. Press + to add a rule.", locked ? null : move, locked ? null : remove, marksFirstRow: true, isSelected: i => i == selected, select: (i, _) => selected = i);
                }
            } finally { GUI.enabled = wasEnabled; }








            static Type Accepted(InspectorProperty property) {
                for (var parent = property; parent is not null; parent = parent.Parent) {
                    var value = parent.ValueEntry?.WeakSmartValue;
                    if (value is TransitionAsset asset) return asset.TargetType;
                    var type = value?.GetType();
                    if (type?.IsGenericType is true && type.GetGenericTypeDefinition() == typeof(SuppliedTransition<>)) return type.GetGenericArguments()[0];
                }
                return property.Tree.WeakTargets.OfType<TransitionAsset>().FirstOrDefault()?.TargetType;
            }

            static void DrawItem(TransitionPriorityDrawer drawer, TransitionPriority priority, bool locked, bool wasEnabled, int index) {
                var item = priority.items[index];
                if (item is null) { HelpBoxUtility.Draw("Missing priority item.", MessageType.Error); return; }
                var property = drawer.Property.Children[nameof(TransitionPriority.items)].Children[index];
                var warning = TransitionAssetEditing.ItemWarning(priority, index, Accepted(drawer.Property));
                var row = InspectorRects.Whole(SectionRows.MarkFirstRow(EditorGUILayout.GetControlRect()));
                if (warning is not null) {
                    var icon = new Rect(row.xMax - Section.ButtonWidth, row.y, Section.ButtonWidth, row.height);
                    if (Section.IconButton(InspectorRects.Draw(icon), SdfIconType.ExclamationTriangle, warning)) drawer.expandedWarning = drawer.expandedWarning == index ? -1 : index;
                    row.xMax = icon.xMin - 2;
                }
                if (drawer.expandedWarning == index && warning is not null) HelpBoxUtility.Draw(warning, MessageType.Warning);
                var add = item.source is TransitionItemSource.Inline ? property.Children[nameof(TransitionPriorityItem.transition)]?.Context.GetGlobal<Action<Rect>>("Transition.Add", (Action<Rect>)null).Value : null;
                if (!locked && property.State.Expanded && add is not null) {
                    var button = new Rect(row.xMax - Section.ButtonWidth, row.y, Section.ButtonWidth, row.height);
                    var hit = InspectorRects.Draw(button);
                    if (Section.IconButton(hit, SdfIconType.Plus, "Add a property or a branch")) add(hit);
                    row.xMax = button.xMin - 2;
                }
                var source = new Rect(row.x, row.y, 66, row.height);
                var mixed = EditorGUI.showMixedValue;
                EditorGUI.showMixedValue = Priorities(drawer).Select(value => value.items[index]?.source).Distinct().Skip(1).Any();
                ChoiceFieldUtility.Enum(InspectorRects.Draw(source), item.source, picked => ChangeItem(drawer, index, "Change Priority Source", value => value.source = (TransitionItemSource)picked));
                EditorGUI.showMixedValue = mixed;
                row.xMin = source.xMax + 4;
                if (Priorities(drawer).Select(value => value.items[index]?.source).Distinct().Skip(1).Any()) { GUI.Label(InspectorRects.Draw(row), "—", EditorStyles.label); return; }
                if (item.source is TransitionItemSource.Asset) {
                    EditorGUI.showMixedValue = Priorities(drawer).Select(value => value.items[index]?.asset).Distinct().Skip(1).Any();
                    TransitionAssetPicker.ObjectField(row, item.asset, typeof(TransitionSingle), value => ChangeItem(drawer, index, "Assign Priority Single", item => item.asset = value as TransitionSingle),
                        rect => TransitionAssetPicker.Open(rect, Accepted(drawer.Property), true, value => ChangeItem(drawer, index, "Assign Priority Single", item => item.asset = value as TransitionSingle), true),
                        value => value is TransitionSingle single && TransitionAssetPicker.Compatible(single, Accepted(drawer.Property), true, true) ? single : null,
                        item.TargetType?.FullName, Missing(property.Children[nameof(TransitionPriorityItem.asset)]), item.TargetType?.Name);
                    EditorGUI.showMixedValue = mixed;
                } else {
                    try {
                        GUI.enabled = locked ? TransitionAssetEditor.BrowsingEnabled(property) : wasEnabled;
                        var title = "Inline · " + (item.TargetType?.Name ?? "None");
                        var previous = property.State.Expanded;
                        var alt = Event.current.alt;
                        property.State.Expanded = EditorGUI.Foldout(InspectorRects.Draw(row), previous, title, true, EditorStyles.foldout);
                        if (alt && previous != property.State.Expanded) Section.SetExpandedRecursively(property, property.State.Expanded);
                    } finally { GUI.enabled = wasEnabled; }
                    if (property.State.Expanded) {
                        var previousIndent = EditorGUI.indentLevel;
                        try {
                            EditorGUI.indentLevel = previousIndent + 1;
                            var typeRow = EditorGUILayout.GetControlRect();
                            var field = InspectorRects.Draw(EditorGUI.PrefixLabel(typeRow, new GUIContent("Target type")));
                            var mixedType = Priorities(drawer).Select(value => value.items[index]?.TargetType).Distinct().Skip(1).Any();
                            if (EditorGUI.DropdownButton(field, new GUIContent(mixedType ? "—" : item.TargetType?.Name ?? "None", item.targetType.ToString()), FocusType.Keyboard, EditorStyles.popup)) {
                                OpenInlineType(drawer, index, field, item.TargetType);
                            }
                        } finally { EditorGUI.indentLevel = previousIndent; }
                        property.Children[nameof(TransitionPriorityItem.transition)]?.Draw(new GUIContent("Transition"));
                    }
                }
            }

            static void Move(TransitionPriorityDrawer drawer, int from, int to) => Change(drawer, "Move Priority Item", value => { if (from is < 0 || to is < 0 || from >= value.items.Count || to >= value.items.Count) return; var item = value.items[from]; value.items.RemoveAt(from); value.items.Insert(to, item); drawer.selected = to; });

            static void Remove(TransitionPriorityDrawer drawer, int index) => Change(drawer, "Remove Priority Item", value => { if (index is < 0 || index >= value.items.Count) return; value.items.RemoveAt(index); drawer.selected = Mathf.Min(drawer.selected, value.items.Count - 1); });
        }

        private static void ChangeItem(TransitionPriorityDrawer drawer, int index, string label, Action<TransitionPriorityItem> action) {
            var owners = Priorities(drawer).ToArray();
            var expected = owners.Select(value => index is >= 0 && index < value.items.Count ? value.items[index] : null).ToArray();
            Change(drawer, label, value => {
                var owner = Array.IndexOf(owners, value);
                if (owner < 0 || index < 0 || index >= value.items.Count || !ReferenceEquals(value.items[index], expected[owner])) return;
                action(value.items[index] ??= new TransitionPriorityItem());
            });
        }

        internal static void OpenInlineType(TransitionPriorityDrawer drawer, int index, Rect field, Type current) {
            var revision = drawer.input.Revision;
            var owners = Priorities(drawer).ToArray();
            var expected = owners.Select(value => index is >= 0 && index < value.items.Count ? value.items[index] : null).ToArray();
            TransitionAssetPicker.Type(field, current, type => {
                if (!drawer.input.CanEdit(drawer.Property, revision) || !Priorities(drawer).SequenceEqual(owners) || owners.Where((value, i) => index < 0 || index >= value.items.Count || !ReferenceEquals(value.items[index], expected[i])).Any()) return;
                var lost = Priorities(drawer).Where(value => index < value.items.Count).Sum(value => { TransitionAssetEditing.Retarget(value.items[index]?.transition, type, out var count); return count; });
                if (!TransitionAssetEditing.ConfirmTypeChange(Priorities(drawer).Where(value => index < value.items.Count).Select(value => value.items[index]?.TargetType), type, lost, unresolvedNames: Priorities(drawer).Where(value => index < value.items.Count).Select(value => value.items[index]?.targetType.ToString()))) return;
                ChangeItem(drawer, index, "Change Inline Type", value => { value.transition = TransitionAssetEditing.Retarget(value.transition, type, out _); value.targetType = new SerType(type); });
            });
        }

        internal static bool Missing(InspectorProperty property) {
            if (property is null || property.Tree.WeakTargets[0] is not UnityEngine.Object owner) return false;
            using var serialized = new SerializedObject(owner);
            var path = InspectorUtilities.ConvertToUnityPropertyPath(property.Path);
            var reference = serialized.FindProperty(path);
            if (reference is null || reference.propertyType is not SerializedPropertyType.ObjectReference || reference.objectReferenceValue) return false;
            return UnityEngine.EntityId.ToULong(reference.objectReferenceEntityIdValue) != 0UL;
        }

        private static System.Collections.Generic.IEnumerable<TransitionPriority> Priorities(TransitionPriorityDrawer drawer) => Enumerable.Range(0, drawer.ValueEntry.ValueCount).Select(index => drawer.ValueEntry.Values[index]).Where(value => value is not null).Distinct();

        internal static void AddItem(TransitionPriorityDrawer drawer) {
            var selection = drawer.selected;
            Change(drawer, "Add Priority Item", priority => {
                var kind = priority.items.Count is 0 ? TransitionItemSource.Asset : priority.items[Mathf.Clamp(selection is < 0 ? priority.items.Count - 1 : selection, 0, priority.items.Count - 1)].source;
                priority.items.Add(new TransitionPriorityItem { source = kind });
                drawer.selected = priority.items.Count - 1;
            });
        }
        internal static void Change(TransitionPriorityDrawer drawer, string label, Action<TransitionPriority> action) {
            var group = Undo.GetCurrentGroup();
            drawer.input.Run(drawer.Property, () => {
                TransitionAssetEditing.Edit(drawer.Property.Tree.WeakTargets.OfType<UnityEngine.Object>(), label, () => {
                    drawer.Property.Tree.UpdateTree();
                    foreach (var value in Priorities(drawer).ToArray()) action(value);
                }, drawer.Property.Tree);
                drawer.ValueEntry.Values.ForceMarkDirty();
                drawer.Property.Tree.UpdateTree();
                Undo.CollapseUndoOperations(group);

            });
        }
    }
}