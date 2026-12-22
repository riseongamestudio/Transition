using System;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {
    internal sealed class AssignedTransitionDrawer : OdinValueDrawer<AssignedTransition>, IDisposable {
        internal readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();
        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            TransitionFieldDrawing.Draw(Property, label, null, true, input);
        }
    }

    internal sealed class SuppliedTransitionDrawer<T> : OdinValueDrawer<SuppliedTransition<T>>, IDisposable where T : class {
        internal readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();
        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            TransitionFieldDrawing.Draw(Property, label, typeof(T), false, input);
        }
    }

    internal static class TransitionFieldDrawing {
        internal static void Draw(InspectorProperty property, GUIContent label, Type supplied, bool assigned, TransitionInput input) {
            var eventType = Event.current.type;
            var source = property.Children[nameof(AssignedTransition.source)];
            var customProperty = property.Children[nameof(AssignedTransition.custom)];
            var isCustom = (TransitionSource)source.ValueEntry.WeakSmartValue is TransitionSource.Custom;
            var add = isCustom ? customProperty.Context.GetGlobal<Action<Rect>>("Transition.Add", (Action<Rect>)null).Value : null;
            using (var section = Section.Foldout(property, label?.text ?? property.NiceName, buttons: add is null ? 0 : 1, padded: false, barValue: true)) {
                if (add is not null && section.Button(0, SdfIconType.Plus, assigned ? "Add target" : "Add priority item")) add(section.ButtonRect(0));
                var mixedSource = EditorGUI.showMixedValue;
                EditorGUI.showMixedValue = ValuesDiffer(source);
                ChoiceFieldUtility.Enum(section.BarValue, (TransitionSource)source.ValueEntry.WeakSmartValue, SourcePicked(property, input));
                EditorGUI.showMixedValue = mixedSource;
                if (section.Open) {
                if ((TransitionSource)source.ValueEntry.WeakSmartValue is TransitionSource.Asset) {
                    var previousIndent = EditorGUI.indentLevel;
                    try {
                        EditorGUI.indentLevel = previousIndent + 1;
                        var assetProperty = property.Children[nameof(AssignedTransition.asset)];
                        var current = assetProperty.ValueEntry.WeakSmartValue as TransitionAsset;
                        var row = EditorGUILayout.GetControlRect();
                        // An explicit control ID paints the prefix before the object field suppresses its native title.
                        var field = EditorGUI.PrefixLabel(row, GUIUtility.GetControlID(FocusType.Passive), new GUIContent("Asset"));
                        var mixed = EditorGUI.showMixedValue;
                        EditorGUI.showMixedValue = assetProperty.ValueEntry.ValueState is PropertyValueState.PrimitiveValueConflict || ValuesDiffer(assetProperty);
                        TransitionAssetPicker.ObjectField(field, current, assigned ? typeof(TransitionSingle) : typeof(TransitionAsset), value => input.Run(property, () => AssignAsset(property, value as TransitionAsset, assigned)),
                            rect => OpenAsset(property, supplied, assigned, rect, input),
                            value => value is TransitionAsset asset && TransitionAssetPicker.Compatible(asset, supplied, assigned) ? asset : null,
                            current?.TargetType?.FullName, TransitionPriorityDrawer.Missing(assetProperty));
                        EditorGUI.showMixedValue = mixed;
                        if (assigned) DrawTarget(property, current as TransitionSingle, input);
                    } finally { EditorGUI.indentLevel = previousIndent; }
                } else {
                    var custom = property.Children[nameof(AssignedTransition.custom)];
                    var empty = assigned ? ((AssignedTransition)property.ValueEntry.WeakSmartValue).Custom.Targets.Count is 0 : ((TransitionPriority)custom.ValueEntry.WeakSmartValue).Items.Count is 0;
                    if (empty) HelpBoxUtility.Draw("Nothing animates.", MessageType.Info);
                    custom.Draw(new GUIContent("Custom"));
                }
                }
            }
            if (assigned && isCustom) customProperty.Context.GetGlobal<Action<EventType, Rect>>("Transition.Drop", (Action<EventType, Rect>)null).Value?.Invoke(eventType, GUILayoutUtility.GetLastRect());

            static void DrawTarget(InspectorProperty property, TransitionSingle asset, TransitionInput input) {
                var target = property.Children[nameof(AssignedTransition.target)];
                var owner = property.Tree.WeakTargets[0] as Object;
                var row = EditorGUILayout.GetControlRect();
                var field = EditorGUI.PrefixLabel(row, GUIUtility.GetControlID(FocusType.Passive), new GUIContent("Target"));
                var mixed = EditorGUI.showMixedValue;
                EditorGUI.showMixedValue = ValuesDiffer(target);
                TransitionAssetPicker.ObjectField(field, target.ValueEntry.WeakSmartValue as Object, typeof(Object), value => input.Run(property, () => SetTarget(property, value)), rect => {
                    OpenTarget(property, asset, rect, input);
                }, value => {
                    return MapSelection(property, value, null, Event.current.type is not EventType.DragUpdated) is not null ? value : null;
                }, asset?.TargetType?.FullName, TransitionPriorityDrawer.Missing(target));
                EditorGUI.showMixedValue = mixed;
            }

            static bool ValuesDiffer(InspectorProperty property) => Enumerable.Range(0, property.ValueEntry.ValueCount).Select(i => property.ValueEntry.WeakValues[i]).Distinct().Skip(1).Any();
        }

        internal static Action<Enum> SourcePicked(InspectorProperty property, TransitionInput input) {
            var edit = input.Capture(property);
            return picked => edit(() => SetSource(property, (TransitionSource)picked));
        }

        internal static void OpenAsset(InspectorProperty property, Type supplied, bool assigned, Rect rect, TransitionInput input) {
            var edit = input.Capture(property);
            var revision = input.Revision;
            TransitionAssetPicker.Open(rect, supplied, assigned, value => edit(() => AssignAsset(property, value, assigned)), canPick: () => input.CanEdit(property, revision));
        }

        internal static void OpenTarget(InspectorProperty property, TransitionSingle asset, Rect rect, TransitionInput input) {
            var edit = input.Capture(property);
            var owner = property.Tree.WeakTargets[0] as Object;
            var choices = TransitionAssetPicker.Targets(owner, asset?.TargetType).Select(choice => choice.IsNone || property.Tree.WeakTargets.OfType<Object>().All(other => MapTarget(owner, other, choice.Value)) ? choice : new SearchChoice<Object>(choice.Path, choice.Value, "No matching object under every selected owner", choice.Icon)).ToArray();
            if (choices.Length is 1) choices = choices.Append(new SearchChoice<Object>($"No object under {owner?.name ?? "owner"} is {asset?.TargetType?.Name ?? "the selected type"}", null, "No matching target")).ToArray();
            PickerOpening.Open(rect, "Target", choices, value => edit(() => SetTarget(property, value)));
        }

        internal static void SetSource(InspectorProperty property, TransitionSource source) {
            TransitionAssetEditing.Edit(property.Tree.WeakTargets.OfType<Object>(), "Change Transition Source", () => {
                using var serialized = new SerializedObject(property.Tree.WeakTargets.OfType<Object>().ToArray());
                serialized.FindProperty(InspectorUtilities.ConvertToUnityPropertyPath(property.Path) + "." + nameof(AssignedTransition.source)).enumValueIndex = (int)source;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }, property.Tree);
            property.Tree.UpdateTree();
        }

        internal static void AssignAsset(InspectorProperty property, TransitionAsset asset, bool assigned) {
            var owners = SerializationOwners(property);
            if (owners is null) return;
            var automatic = new Object[owners.Length];
            if (assigned && asset) {
                for (var i = 0; i < owners.Length; i++) {
                    if (((AssignedTransition)property.ValueEntry.WeakValues[i]).Target) continue;
                    var mapped = Preflight(new[] { owners[i] }, owners[i], _ => asset.TargetType, allowMissing: true, insideOwner: true);
                    if (mapped is null) return;
                    automatic[i] = mapped[0];
                }
                if (automatic.Any(value => value) && Enumerable.Range(0, automatic.Length).Any(i => !((AssignedTransition)property.ValueEntry.WeakValues[i]).Target && !automatic[i])) {
                    Debug.LogWarning("Cannot assign transition target: no exact hierarchy and component counterpart under every selected owner. Selection was not changed.");
                    return;
                }
            }
            TransitionAssetEditing.Edit(owners, "Assign Transition Asset", () => {
                property.Tree.UpdateTree();
                for (var i = 0; i < property.ValueEntry.ValueCount; i++) {
                    if (assigned) {
                        var field = (AssignedTransition)property.ValueEntry.WeakValues[i];
                        field.Asset = asset as TransitionSingle;
                        if (automatic[i]) field.Target = automatic[i];
                    } else {
                        using var serialized = new SerializedObject(owners[i]);
                        serialized.FindProperty(InspectorUtilities.ConvertToUnityPropertyPath(property.Path) + "." + nameof(AssignedTransition.asset)).objectReferenceValue = asset;
                        serialized.ApplyModifiedProperties();
                    }
                }
            }, property.Tree);
            property.ValueEntry.WeakValues.ForceMarkDirty();
            property.Tree.UpdateTree();
        }

        internal static Object MapTarget(Object sourceOwner, Object owner, Object value) {
            if (!value) return null;
            if (sourceOwner == owner) return value;
            var root = TransitionOwner.GameObject(sourceOwner);
            var other = TransitionOwner.GameObject(owner);
            var selected = TransitionOwner.GameObject(value);
            if (!root || !other || !selected) return value == sourceOwner && owner && value.GetType() == owner.GetType() ? owner : null;
            if (!TransitionOwner.Contains(sourceOwner, value)) return null;
            var route = new System.Collections.Generic.Stack<Transform>();
            for (var step = selected.transform; step != root.transform; step = step.parent) {
                if (!step) return null;
                route.Push(step);
            }
            var target = other.transform;
            while (route.TryPop(out var step)) {
                var sibling = step.GetSiblingIndex();
                if (sibling >= target.childCount) return null;
                target = target.GetChild(sibling);
                if (target.name != step.name) return null;
            }
            if (value is GameObject) return target.gameObject;
            var components = selected.GetComponents(value.GetType()).Where(component => component && component.GetType() == value.GetType()).ToArray();
            var index = Array.IndexOf(components, value);
            var matches = target.GetComponents(value.GetType()).Where(component => component && component.GetType() == value.GetType()).ToArray();
            return index is >= 0 && index < matches.Length ? matches[index] : null;
        }

        internal static Object[] MapSelection(InspectorProperty property, Object value, Type type, bool report = true) {
            var owners = SerializationOwners(property, report);
            if (owners is null) return null;
            return Preflight(owners, value, index => type ?? (property.ValueEntry.WeakValues[index] as AssignedTransition)?.Asset?.TargetType, report, mismatch: type is null && property.ValueEntry.WeakSmartValue is AssignedTransition ? "the mapped object does not match every selected field's asset type" : null, requireType: index => property.ValueEntry.WeakValues[index] is AssignedTransition field && field.Asset, insideOwner: property.ValueEntry.WeakSmartValue is AssignedTransition);
        }

        internal static bool TryDrop(out Object value, bool report) {
            var sources = DragAndDrop.objectReferences;
            value = sources.Length is 1 ? sources[0] : null;
            if (value) return true;
            if (report) Debug.LogWarning("Cannot assign transition object: drop exactly one live object on an assignment field. Selection was not changed.");
            return false;
        }

        internal static Object[] SerializationOwners(InspectorProperty property, bool report = true) {
            var owners = property.Tree.WeakTargets.Select(value => value as Object).ToArray();
            if (owners.Length == property.ValueEntry.ValueCount && owners.All(owner => owner)) return owners;
            if (report) Debug.LogWarning("Cannot assign transition target: every selected value needs a Unity serialization owner for mapping and Undo. Selection was not changed.");
            return null;
        }

        // Raw candidates are mapped before resolution. An explicit component keeps
        // its ordinal; a holder must have exactly one match under every owner.
        internal static Object[] Preflight(Object[] owners, Object value, Func<int, Type> expected, bool report = true, bool allowMissing = false, string mismatch = null, Func<int, bool> requireType = null, bool insideOwner = false) {
            if (!ReferenceEquals(value, null) && !value) return Refuse(report, "the chosen target object no longer exists");
            var types = Enumerable.Range(0, owners.Length).Select(expected).ToArray();
            var explicitComponent = value is Component && (types[0] is null || types[0].IsInstanceOfType(value));
            var mapped = new Object[owners.Length];
            for (var i = 0; i < owners.Length; i++) {
                var raw = owners[0] ? MapTarget(owners[0], owners[i], value) : value;
                if (value && !raw) return Refuse(report, "no exact hierarchy and component counterpart under every selected owner");
                var type = types[i];
                if (raw && insideOwner && !TransitionOwner.Contains(owners[i], raw)) return Refuse(report, "the target is outside its selected owner");
                if (raw && explicitComponent && type is not null && !type.IsInstanceOfType(raw)) return Refuse(report, mismatch ?? $"the explicit component is not {type.Name} under every selected owner");
                if (raw && type is null && requireType?.Invoke(i) is true) return Refuse(report, "the selected field's asset target type cannot be resolved");
                if (!raw || type is null) { mapped[i] = raw; continue; }
                var matches = Matches(raw, type);
                if (matches.Length is > 1) return Refuse(report, "multiple matching components. Choose a component explicitly");
                if (matches.Length is 0) {
                    if (allowMissing) continue;
                    return Refuse(report, mismatch ?? $"no matching {type.Name} counterpart under every selected owner");
                }
                mapped[i] = matches[0];
            }
            return mapped;

            static Object[] Matches(Object dropped, Type type) {
                if (!dropped || type is null) return Array.Empty<Object>();
                if (type.IsInstanceOfType(dropped)) return new[] { dropped };
                return TransitionOwner.GameObject(dropped) is { } go ? go.GetComponents<Component>().Where(component => component && type.IsInstanceOfType(component)).Cast<Object>().ToArray() : Array.Empty<Object>();
            }

            static Object[] Refuse(bool report, string reason) {
                if (report) Debug.LogWarning($"Cannot assign transition target: {reason}. Selection was not changed.");
                return null;
            }
        }

        internal static void SetTarget(InspectorProperty property, Object value) {
            var mapped = MapSelection(property, value, null);
            if (mapped is null) return;
            TransitionAssetEditing.Edit(property.Tree.WeakTargets.OfType<Object>(), "Assign Transition Target", () => {
                property.Tree.UpdateTree();
                for (var i = 0; i < property.ValueEntry.ValueCount; i++) ((AssignedTransition)property.ValueEntry.WeakValues[i]).Target = mapped[i];
            }, property.Tree);
            property.Tree.UpdateTree();

        }
    }
}