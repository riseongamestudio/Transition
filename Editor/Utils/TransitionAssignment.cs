using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Editor {
    internal static class TransitionAssignment {
        internal static object[] PreflightValues(InspectorProperty property, object value, Object source = null) {
            source = source ? source : property.Tree.WeakTargets[0] as Object;
            var owners = TransitionFieldDrawing.SerializationOwners(property);
            if (owners is null) return null;
            var copies = new object[owners.Length];
            for (var i = 0; i < copies.Length; i++) {
                copies[i] = PresetUtils.Copy(value);
                if (!Map(ref copies[i], source, owners[i])) return null;
            }
            return copies;

            // Read raw serialized holders before a SerObject<T> typed view can hide
            // an incompatible GameObject. Traverse inactive definitions as well.
            static bool Map(ref object value, Object source, Object owner) {
                var graph = ScriptableObject.CreateInstance<SerializedGraph>();
                graph.hideFlags = HideFlags.HideAndDontSave;
                graph.value = value;
                try {
                    using var serialized = new SerializedObject(graph);
                    using var property = serialized.GetIterator();
                    var seen = new HashSet<long>();
                    var enter = true;
                    while (property.Next(enter)) {
                        enter = true;
                        object definition = null;
                        if (property.propertyType is SerializedPropertyType.ManagedReference) {
                            if (!seen.Add(property.managedReferenceId)) { enter = false; continue; }
                            definition = property.managedReferenceValue;
                        } else if (property.propertyType is SerializedPropertyType.Generic && property.type is nameof(AssignedTransition)) definition = property.boxedValue;
                        Type expected = null;
                        var required = false;
                        var insideOwner = false;
                        SerializedProperty holder = null;
                        if (definition is ITransitionTarget target && definition is IUntypedTarget) {
                            expected = target.TargetType;
                            using var container = property.FindPropertyRelative(nameof(TransitionTarget<Object>.target));
                            holder = container?.FindPropertyRelative(nameof(RiseOn.Serializables.SerObject<UnityEngine.Object>.value));
                        } else if (definition is AssignedTransition field) {
                            expected = field.Asset?.TargetType;
                            required = field.Asset;
                            insideOwner = true;
                            holder = property.FindPropertyRelative(nameof(AssignedTransition.target));
                        }
                        if (holder is null) continue;
                        using (holder) {
                            var raw = holder.objectReferenceValue;
                            if (!raw) continue;
                            var mapped = TransitionFieldDrawing.Preflight(new[] { source, owner }, raw, _ => expected, requireType: _ => required, insideOwner: insideOwner);
                            if (mapped is null) return false;
                            holder.objectReferenceValue = mapped[1];
                        }
                    }
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    value = graph.value;
                    return true;
                } finally { Object.DestroyImmediate(graph); }
            }
        }

        private sealed class SerializedGraph : ScriptableObject {
            [SerializeReference] public object value;
        }
    }
}