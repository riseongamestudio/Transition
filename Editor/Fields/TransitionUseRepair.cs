using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Serializables;
using RiseOn.Utils.Editor.SearchWindow;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Editor {
    // Explicit repair only. Standard Odin/Unity writes are never intercepted.
    internal static class TransitionUseRepair {
        private sealed class Holder {
            internal Object owner, value;
            internal string path;
            internal Type type;
            internal AssignedTransition field;
            internal object container, identity;
        }

        internal static void Repair(Object[] owners, string path, Action<Object, Type, Action<Object>> picker = null) {
            var captured = owners.Where(owner => owner).Distinct().SelectMany(owner => Read(owner, path, brokenOnly: true)).ToArray();
            var values = new Dictionary<Holder, Object>();
            var unresolved = new List<Holder[]>();
            foreach (var slot in captured.GroupBy(holder => holder.path, StringComparer.Ordinal)) {
                var group = slot.ToArray();
                foreach (var holder in group) {
                    var sources = SourceOwners(holder, path).Take(2).ToArray();
                    var counterpart = sources.Length is 1 ? TransitionFieldDrawing.MapTarget(sources[0], holder.owner, holder.value) : null;
                    if (counterpart && holder.type.IsInstanceOfType(counterpart) && TransitionOwner.Contains(holder.owner, counterpart)) values.Add(holder, counterpart);
                }
                if (group.Any(holder => !values.ContainsKey(holder))) unresolved.Add(group);
            }
            if (captured.Length is not 0) Choose(0);

            void Choose(int index) {
                if (!StillCurrent()) return;
                if (index == unresolved.Count) {
                    TransitionAssetEditing.Edit(captured.Select(holder => holder.owner), "Repair Transition Targets", () => {
                        foreach (var changes in captured.GroupBy(holder => holder.owner)) {
                            using var serialized = new SerializedObject(changes.Key);
                            foreach (var holder in changes) {
                                using var property = serialized.FindProperty(holder.path);
                                property.objectReferenceValue = values[holder];
                            }
                            serialized.ApplyModifiedPropertiesWithoutUndo();
                        }
                    });
                    return;
                }

                var group = unresolved[index].OrderBy(holder => values.ContainsKey(holder)).ToArray();
                var selected = group[0];
                var selection = group.Select(holder => holder.owner).ToArray();
                var consumed = false;
                (picker ?? Open)(selected.owner, selected.type, value => {
                    if (consumed) return;
                    consumed = true;
                    if (!StillCurrent()) return;
                    var mapped = Map(value, true);
                    if (mapped is null) return;
                    for (var i = 0; i < group.Length; i++) values[group[i]] = mapped[i];
                    Choose(index + 1);
                });

                Object[] Map(Object value, bool report) => TransitionFieldDrawing.Preflight(selection, value, i => group[i].type, report: report, insideOwner: true, requireType: _ => true);

                void Open(Object context, Type expected, Action<Object> pick) {
                    var choices = TransitionAssetPicker.Targets(context, expected).Select(choice => choice.IsNone || Map(choice.Value, false) is not null
                        ? choice : new SearchChoice<Object>(choice.Path, choice.Value, "No matching target under every affected owner", choice.Icon)).ToList();
                    if (choices.All(choice => choice.IsNone || !string.IsNullOrEmpty(choice.DisabledReason))) choices.Add(new SearchChoice<Object>($"No matching {expected.Name} under {context.name} and its counterparts", null, "No matching target"));
                    var under = Event.current is null ? new Rect(0, 0, 340, 20) : GUILayoutUtility.GetLastRect();
                    ChoiceSearchWindow.Open(under, "Target", choices, pick, search: true);
                }
            }

            bool StillCurrent() {
                foreach (var group in captured.GroupBy(holder => holder.owner)) {
                    var current = Read(group.Key, path, brokenOnly: true).ToDictionary(holder => holder.path, StringComparer.Ordinal);
                    if (group.All(holder => current.TryGetValue(holder.path, out var live) && ReferenceEquals(holder.field, live.field)
                        && ReferenceEquals(holder.container, live.container) && ReferenceEquals(holder.identity, live.identity)
                        && holder.value == live.value && holder.type == live.type)) continue;
                    Debug.LogWarning("Cannot repair transition targets: a broken use changed after repair opened. Selection was not changed.");
                    return false;
                }
                return true;
            }

            static IEnumerable<Object> SourceOwners(Holder holder, string path) {
                var target = TransitionOwner.GameObject(holder.value);
                if (!target) {
                    if (holder.value && Read(holder.value, path, brokenOnly: false).Any(source => source.value == holder.value)) yield return holder.value;
                    yield break;
                }
                // Look up the actual reference's hierarchy, including a source owner of a different type.
                foreach (var candidate in target.GetComponentsInParent<MonoBehaviour>(true)) {
                    if (candidate && candidate != holder.owner && Read(candidate, path, brokenOnly: false).Any(source => source.path == holder.path && source.value == holder.value))
                        yield return candidate;
                }
            }

            static IEnumerable<Holder> Read(Object owner, string path, bool brokenOnly) {
                if (!owner || brokenOnly && !TransitionUses.Fields(owner).Any(use => use.Path == path && use.Field is AssignedTransition reported
                    && reported.Validate(owner, out var outside) is not null && outside)) yield break;
                using var serialized = new SerializedObject(owner);
                using var field = serialized.FindProperty(path);
                if (field is null || field.type is not nameof(AssignedTransition) && (field.propertyType is not SerializedPropertyType.ManagedReference || field.managedReferenceValue is not AssignedTransition)) yield break;
                using var tree = PropertyTree.Create(serialized);
                if (tree.GetPropertyAtUnityPath(path)?.ValueEntry?.WeakSmartValue is not AssignedTransition assigned) yield break;
                if (assigned.Source is TransitionSource.Asset) {
                    using var property = field.FindPropertyRelative(nameof(AssignedTransition.target));
                    if (Create(property, assigned.Asset, assigned, assigned.Asset?.TargetType) is { } holder) yield return holder;
                    yield break;
                }

                // Validation of Assigned.Custom checks its own target list. Nodes can contain their own
                // independent fields, so never walk a target's descendants to discover another holder.
                using var custom = field.FindPropertyRelative(nameof(AssignedTransition.custom));
                using var targets = custom?.FindPropertyRelative(nameof(Transition.targets));
                using var items = targets?.FindPropertyRelative(nameof(ListSerRef<ITransitionTarget>.items));
                if (items is null) yield break;
                var seen = new HashSet<object>(ReferenceEqualityComparer<object>.Default);
                for (var i = 0; i < items.arraySize; i++) {
                    using var item = items.GetArrayElementAtIndex(i);
                    using var entry = item.FindPropertyRelative(nameof(SerRef<ITransitionTarget>.value));
                    if (entry?.managedReferenceValue is not ITransitionTarget target || target is not IUntypedTarget || !seen.Add(target)) continue;
                    using var container = entry.FindPropertyRelative(nameof(TransitionTarget<Object>.target));
                    using var property = container?.FindPropertyRelative(nameof(SerObject<Object>.value));
                    if (Create(property, assigned.Custom, target, target.TargetType) is { } holder) yield return holder;
                }

                Holder Create(SerializedProperty property, object container, object identity, Type type) {
                    if (property?.objectReferenceValue is not { } value || !value || type?.IsInstanceOfType(value) is not true
                        || brokenOnly && TransitionOwner.Contains(owner, value)) return null;
                    return new Holder { owner = owner, path = property.propertyPath, value = value, type = type, field = assigned, container = container, identity = identity };
                }
            }
        }
    }
}