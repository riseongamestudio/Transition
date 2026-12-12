using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Editor {
    // Copy Reference and Shallow Copy can share any ancestor, collection or node.
    // The owner is the serialization boundary; keep its internal reference topology.
    internal static class TransitionGraphEditing {
        internal static Action<Object, PropertyTree> treeCreated;
        internal static System.Collections.Generic.HashSet<Object> Separate(IEnumerable<Object> selection, PropertyTree active = null) {
            var owners = selection.Where(owner => owner).Distinct().ToArray();
            var graphs = new Dictionary<Object, (string Path, object Value)[]>();
            var references = new Dictionary<Object, HashSet<object>>();
            foreach (var owner in owners) {
                using var serialized = new SerializedObject(owner);
                using var tree = PropertyTree.Create(serialized);
                treeCreated?.Invoke(owner, tree);
                tree.RecordUndoForChanges = false;
                var roots = new List<(string Path, object Value)>();
                var values = new HashSet<object>(Sirenix.Utilities.ReferenceEqualityComparer<object>.Default);
                var seen = new HashSet<long>();
                using var iterator = serialized.GetIterator();
                var enter = true;
                while (iterator.Next(enter)) {
                    enter = true;
                    if (iterator.propertyType is not (SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference)) continue;
                    if (iterator.propertyType is SerializedPropertyType.ManagedReference && !seen.Add(iterator.managedReferenceId)) { enter = false; continue; }
                    var value = tree.GetPropertyAtUnityPath(iterator.propertyPath)?.ValueEntry?.WeakSmartValue;
                    if (iterator.depth is 0) roots.Add((iterator.propertyPath, value));
                    if (value is not null && value is not (string or Object) && !value.GetType().IsValueType) values.Add(value);
                }
                graphs[owner] = roots.ToArray(); references[owner] = values;
            }
            var candidates = new Dictionary<System.Reflection.Assembly, bool>();
            var shared = new HashSet<Object>();
            foreach (var owner in owners) foreach (var other in owners.Where(other => other != owner))
                if (references[owner].Overlaps(references[other])) { shared.Add(owner); shared.Add(other); }
            foreach (var other in Resources.FindObjectsOfTypeAll<MonoBehaviour>().Cast<Object>()
                .Concat(Resources.FindObjectsOfTypeAll<ScriptableObject>()).Distinct()) {
                if (shared.Count == owners.Length) break;
                if (!other || owners.Contains(other)) continue;
                var assembly = other.GetType().Assembly;
                if (!candidates.TryGetValue(assembly, out var inspectGeneric)) {
                    // Typed serialized pack containers require a reference to the pack.
                    // Opaque SDK owners are still checked through Unity managed-reference identities.
                    inspectGeneric = assembly == typeof(Transition).Assembly || OperationRegistry.Reaches(assembly, typeof(Transition).Assembly);
                    candidates.Add(assembly, inspectGeneric);
                }
                if (!inspectGeneric) {
                    foreach (var id in UnityEngine.Serialization.ManagedReferenceUtility.GetManagedReferenceIds(other)) {
                        var value = UnityEngine.Serialization.ManagedReferenceUtility.GetManagedReference(other, id);
                        if (value is null) continue;
                        foreach (var owner in owners) if (references[owner].Contains(value)) shared.Add(owner);
                    }
                    continue;
                }
                using var serialized = new SerializedObject(other);
                PropertyTree outside = null;
                try {
                    using var iterator = serialized.GetIterator();
                    var seen = new HashSet<long>();
                    var enter = true;
                    while (iterator.Next(enter)) {
                        enter = true;
                        object value = null;
                        if (iterator.propertyType is SerializedPropertyType.ManagedReference) {
                            if (!seen.Add(iterator.managedReferenceId)) { enter = false; continue; }
                            value = iterator.managedReferenceValue;
                        } else if (iterator.propertyType is SerializedPropertyType.Generic && inspectGeneric) {
                            // A boxedValue read is a serializer copy, not the original managed
                            // instance, and may invoke callbacks. Odin exposes the actual value.
                            // Do not emit temporary Odin inspectors for unrelated Editor SDK state.
                            if (outside is null) { outside = PropertyTree.Create(serialized); treeCreated?.Invoke(other, outside); }
                            outside.RecordUndoForChanges = false;
                            value = outside.GetPropertyAtUnityPath(iterator.propertyPath)?.ValueEntry?.WeakSmartValue;
                        } else continue;
                        if (value is null || value is string or Object || value.GetType().IsValueType) continue;
                        foreach (var owner in owners) if (references[owner].Contains(value)) shared.Add(owner);
                    }
                } finally { outside?.Dispose(); }
            }

            foreach (var owner in owners.Where(shared.Contains)) {
                var roots = graphs[owner];
                using var serialized = new SerializedObject(owner);
                using var temporary = active is null ? PropertyTree.Create(serialized) : null;
                var tree = active ?? temporary;
                if (temporary is not null) treeCreated?.Invoke(owner, temporary);
                var ownerIndex = Array.IndexOf(tree.WeakTargets.ToArray(), owner);
                var copies = (object[])Sirenix.Serialization.SerializationUtility.CreateCopy(roots.Select(root => root.Value).ToArray());
                for (var index = 0; index < roots.Length; index++) {
                    var property = tree.GetPropertyAtUnityPath(roots[index].Path);
                    if (property?.ValueEntry is null) continue;
                    property.ValueEntry.WeakValues[ownerIndex] = copies[index];
                    property.ValueEntry.WeakValues.ForceMarkDirty();
                    property.ValueEntry.ApplyChanges();
                }
                tree.UpdateTree();
                tree.ApplyChanges();
            }
            return shared;
        }

        internal static void Prepare(InspectorProperty property, string label) {
            var owners = property.Tree.WeakTargets.OfType<Object>().Where(owner => owner).Distinct().ToArray();
            Undo.RegisterCompleteObjectUndo(owners, label);
            Separate(owners, property.Tree);
            property.Tree.UpdateTree();
        }

    }
}