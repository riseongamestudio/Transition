using System;

using System.Collections.Generic;

using System.IO;

using System.Linq;

using RiseOn.Serialization;

using RiseOn.Core.Editor;

using Sirenix.OdinInspector.Editor;

using UnityEditor;

using UnityEngine;

using Object = UnityEngine.Object;



namespace RiseOn.Transition.Editor {

    internal static class TransitionAssetEditing {

        internal static bool IsPackage(Object asset) => AssetDatabase.GetAssetPath(asset).StartsWith("Packages/", StringComparison.Ordinal);

        internal static bool IsReadOnly(InspectorProperty property) => property.Tree.WeakTargets.OfType<TransitionAsset>().Any(IsPackage);



        internal static void Edit(IEnumerable<Object> owners, string label, Action change, PropertyTree tree = null) {

            var objects = owners.Where(owner => owner).Distinct().ToArray();

            Undo.IncrementCurrentGroup();

            var group = Undo.GetCurrentGroup();

            Undo.SetCurrentGroupName(label);

            Undo.RegisterCompleteObjectUndo(objects, label);

            TransitionGraphEditing.Separate(objects, tree);

            change();

            foreach (var owner in objects) {

                EditorUtility.SetDirty(owner);

                if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(owner)) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(owner);

            }

            Undo.CollapseUndoOperations(group);

        }



        internal static void AssignValues(InspectorProperty property, string label, Func<int, object> make) {

            var next = Enumerable.Range(0, property.ValueEntry.ValueCount).Select(make).ToArray();

            var owners = property.Tree.WeakTargets.OfType<Object>().Where(owner => owner).Distinct().ToArray();

            Undo.IncrementCurrentGroup();

            var group = Undo.GetCurrentGroup();

            Undo.RegisterCompleteObjectUndo(owners, label);

            var separated = TransitionGraphEditing.Separate(owners, property.Tree);

            property.Tree.UpdateTree();

            for (var i = 0; i < next.Length; i++) property.ValueEntry.WeakValues[i] = separated.Contains(property.Tree.WeakTargets[i] as Object) ? Sirenix.Serialization.SerializationUtility.CreateCopy(next[i]) : next[i];

            property.ValueEntry.WeakValues.ForceMarkDirty();

            property.ValueEntry.ApplyChanges();

            property.Tree.ApplyChanges();

            foreach (var owner in owners) {

                EditorUtility.SetDirty(owner);

                if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(owner)) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(owner);

            }

            Undo.CollapseUndoOperations(group);

            property.Tree.UpdateTree();



        }



        internal static bool ConfirmTypeChange(IEnumerable<Type> previous, Type next, int lost, Func<string, string, bool> confirm = null, string loss = "nodes", IEnumerable<string> unresolvedNames = null) {

            if (lost is 0) return true;

            var types = previous.ToArray();

            var identities = unresolvedNames?.ToArray();

            var all = types.Append(next).Distinct().ToArray();

            var old = string.Join(", ", types.Select((type, index) => type is null && identities is not null && index < identities.Length && !string.IsNullOrEmpty(identities[index]) ? identities[index] : Name(type, all)).Distinct());

            var title = old + " → " + Name(next, all);

            confirm ??= PickerOpening.Confirm;

            return confirm(title, $"{lost} {loss} will be removed across the selection.");



            static string Name(Type type, Type[] all) => type is null ? "None" : all.Count(other => other?.Name == type.Name) is > 1 ? type.FullName : type.Name;

        }



        internal static ITransitionPayload Retarget(ITransitionPayload previous, Type type, out int lost) {

            var next = (ITransitionPayload)Activator.CreateInstance(typeof(TransitionUnboundTarget<>).MakeGenericType(type));

            lost = 0;

            if (previous is null) return next;

            foreach (var node in previous.Nodes) {

                if (node is null) { next.TryAdd(null); continue; }

                var moved = node is IUntypedNode moving ? moving.Retarget(type) : node;

                if (moved is null || !next.TryAdd(moved)) lost++;

            }

            return next;

        }



        internal static TransitionSingle CreateSingle(Type type) {

            if (!AssetDatabase.IsValidFolder("Assets/Transition")) AssetDatabase.CreateFolder("Assets", "Transition");

            var asset = ScriptableObject.CreateInstance<TransitionSingle>();

            asset.name = "Transition Single";

            asset.targetType = new SerType(type);

            asset.transition = Retarget(null, type, out _);

            AssetDatabase.CreateAsset(asset, AssetDatabase.GenerateUniqueAssetPath("Assets/Transition/Transition Single.asset"));

            Undo.RegisterCreatedObjectUndo(asset, "Create Transition Single");

            Selection.activeObject = asset;

            EditorGUIUtility.PingObject(asset);

            return asset;

        }



        internal static TransitionAsset Duplicate(TransitionAsset asset) {

            if (!AssetDatabase.IsValidFolder("Assets/Transition")) AssetDatabase.CreateFolder("Assets", "Transition");

            var copy = Object.Instantiate(asset);

            copy.name = asset.name;

            AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath("Assets/Transition/" + Path.GetFileName(AssetDatabase.GetAssetPath(asset))));

            Undo.RegisterCreatedObjectUndo(copy, "Duplicate Transition Asset");

            Selection.activeObject = copy;

            EditorGUIUtility.PingObject(copy);

            return copy;

        }



        internal static string ItemWarning(TransitionPriority priority, int index, Type accepted) {

            var type = priority.items[index]?.TargetType;

            if (type is null) return null;

            if (accepted is not null && !accepted.IsAssignableFrom(type)) return $"{type.Name} is not assignable to {accepted.Name}; this item can never apply.";

            for (var i = 0; i < index; i++) {

                var earlier = priority.items[i]?.TargetType;

                if (earlier is not null && earlier.IsAssignableFrom(type)) return $"Item {i + 1} catches every {type.Name} first; this item is shadowed.";

            }

            return null;

        }



        internal static Type[] TargetTypes() {

            var objects = TypeCache.GetTypesDerivedFrom<Object>().Where(PlayerGraph.Contains).ToArray();

            var types = objects.SelectMany(type => Bases(type).Concat(type.GetInterfaces())).Distinct();

            return types.Where(type => !type.ContainsGenericParameters && (type.IsClass || type.IsInterface))

                .Where(PlayerGraph.Contains).OrderBy(type => type.FullName, StringComparer.Ordinal).ToArray();



            static IEnumerable<Type> Bases(Type type) { for (var current = type; current is not null; current = current.BaseType) yield return current; }



        }

    }

}