using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseOn.Utils.Editor.SearchWindow;
using Sirenix.Utilities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Editor {
    /// <summary>
    /// What the Inspector offers for targets.<br/>
    /// The types an object can be targeted as: its own type, each base class that declares a member worth writing or one a branch can follow, and each interface with one; a GameObject offers itself and, in a folder each, its components.<br/>
    /// The objects a transition can target from where it is: every GameObject of its scene, or of its prefab, a folder each.<br/>
    /// The members worth writing: the writable properties of the type, without those of <see cref="Object"/> and <see cref="Component"/>, such as <c>name</c> and <c>hideFlags</c>, which no transition animates.
    /// </summary>
    internal static class TargetTypeUtils {
        private static readonly Type[] roots = { typeof(Object), typeof(Component), typeof(ScriptableObject) };

        /// <summary>
        /// The object to target and the type to target it as, for each type <paramref name="source"/> offers, under <paramref name="prefix"/>.
        /// </summary>
        public static IEnumerable<SearchChoice<(Object Holder, Type Type)>> ListChoices(Object source, string prefix) {
            var gameObject = source as GameObject;
            var components = !gameObject ? Array.Empty<Component>() : gameObject.GetComponents<Component>().Where(component => component).ToArray();
            var typeNames = components.Select(component => component.GetType()).Prepend(source.GetType())
                .SelectMany(ListTypes).Distinct().GroupBy(type => type.GetNiceName())
                .SelectMany(group => group.Select(type => (Type: type, Name: group.Count() is > 1 ? GetQualifiedName(type) : group.Key)))
                .ToDictionary(entry => entry.Type, entry => entry.Name);
            var choices = ListChain(source, prefix, typeNames);
            var names = components.GroupBy(component => component.GetType())
                .SelectMany(group => group.Select((component, index) => (Component: component,
                    Name: index is 0 ? typeNames[group.Key] : $"{typeNames[group.Key]} ({index + 1})", Repeated: group.Count() is > 1)))
                .ToDictionary(entry => entry.Component);
            return choices.Concat(components.SelectMany(component => ListChain(component, prefix, typeNames, names[component].Name, names[component].Repeated)));

            static string GetQualifiedName(Type type) {
                var qualifier = type.Namespace;
                return string.IsNullOrEmpty(qualifier) ? type.GetNiceName() : $"{qualifier}.{type.GetNiceName()}";
            }

            // The chain of a component goes in a folder named after it, showing its icon, as the Hierarchy and the Inspector show it;
            // one offering its own type alone goes without, as the folder would hold that type alone, named as the folder is.
            static IEnumerable<SearchChoice<(Object, Type)>> ListChain(Object holder, string prefix, IReadOnlyDictionary<Type, string> typeNames, string folder = null, bool repeated = false) {
                var types = ListTypes(holder.GetType()).ToList();
                var path = folder is null || types.Count is 1 ? prefix : $"{prefix}{folder}/";
                return types.Select(type => {
                    var typeName = typeNames[type];
                    var name = repeated ? type == holder.GetType() ? folder : $"{typeName} ({folder})" : typeName;
                    var fullPath = path + name;
                    return new SearchChoice<(Object, Type)>(fullPath, (holder, type), icon: () => GetIcon(type),
                        labelSearch: repeated || typeName != type.GetNiceName() ? fullPath.Replace("/", " › ") : null, folderIcon: () => GetObjectIcon(holder));
                });
            }

            // A GameObject's icon as the Hierarchy shows it, a prefab instance's included; any other object's as the Inspector shows it.
            static Texture2D GetObjectIcon(Object source) {
                return source is GameObject gameObject ? PrefabUtility.GetIconForGameObject(gameObject) : AssetPreview.GetMiniThumbnail(source);
            }

            static IEnumerable<Type> ListTypes(Type type) {
                yield return type;

                for (var parent = type.BaseType; parent is not null && !roots.Contains(parent); parent = parent.BaseType) {
                    if (ListMembers(parent).Concat(MemberAccess.ListReadable(parent)).Any(member => member.DeclaringType == parent)) yield return parent;
                }

                foreach (var contract in type.GetInterfaces().OrderBy(contract => contract.GetNiceName(), StringComparer.Ordinal)) {
                    if (ListMembers(contract).Any() || MemberAccess.ListReadable(contract).Any()) yield return contract;
                }
            }
        }

        /// <summary>
        /// The types the GameObject of <paramref name="target"/>'s object offers, as <see cref="ListChoices"/> lists them, each grayed out unless every property of <paramref name="target"/> keeps working on it: the one in use, and those missing a member or not fitting a modifier, with why.
        /// </summary>
        public static IEnumerable<SearchChoice<(Object Holder, Type Type)>> ListReplaceChoices(ITransitionTarget target) {
            var source = ((IUntypedTarget)target).Object;
            return ListChoices(source is Component component ? component.gameObject : source, string.Empty)
                .Select(choice => new SearchChoice<(Object, Type)>(choice.Path, choice.Value, FindBreak(target, source, choice.Value.Type, choice.Value.Holder), choice.Icon, choice.LabelSearch, choice.FolderIcon));

            static string FindBreak(ITransitionTarget target, Object source, Type type, Object holder) {
                if (type == target.TargetType && holder == source) return "current";

                var lost = FindLost(target, type);
                return lost.Count is 0 ? null : $"loses {string.Join(", ", lost)}";
            }
        }

        /// <summary>
        /// The names of <paramref name="target"/>'s nodes that would not keep working on <paramref name="type"/>: the members and paths <paramref name="type"/> lacks or has of another type, and those whose modifier does not work on <paramref name="type"/>.
        /// </summary>
        public static List<string> FindLost(ITransitionTarget target, Type type) {
            var lost = new List<string>();
            foreach (var node in ((IUntypedTarget)target).Nodes) {
                if (node is null) continue;

                if (node is IUntypedNode moving) {
                    if (moving.Retarget(type) is null) lost.Add(MemberAccess.GetDisplayName(moving.Name));
                } else if (!typeof(ITransitionNode<>).MakeGenericType(type).IsInstanceOfType(node)) {
                    lost.Add(node.GetType().Name);
                }
            }

            return lost;
        }

        /// <summary>
        /// Every GameObject beside <paramref name="owner"/>, in hierarchy order, a folder each holding the types it offers: the GameObjects of the prefab it belongs to (open in Prefab Mode or as an asset), or else of its scene.<br/>
        /// Repeated names include their parent path, with sibling indices on colliding segments in labels, search text and tooltips.<br/>
        /// The search window shows the folders above a result, such as <c>Counter › CanvasGroup</c>.
        /// </summary>
        public static IEnumerable<SearchChoice<(Object Holder, Type Type)>> ListHierarchyChoices(Object owner, bool withinOwner = false) {
            var roots = withinOwner ? new[] { TransitionOwner.GameObject(owner) }.Where(value => value) : ListRoots(owner);
            var gameObjects = roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(transform => transform.gameObject).ToList();
            var shared = gameObjects.GroupBy(gameObject => gameObject.name).Where(group => group.Count() is > 1).Select(group => group.Key).ToHashSet();

            var names = gameObjects.GroupBy(gameObject => (gameObject.transform.parent, gameObject.name))
                .SelectMany(group => group.Select(gameObject => (Transform: gameObject.transform, Name: group.Count() is > 1 ? $"{gameObject.name} [{gameObject.transform.GetSiblingIndex()}]" : gameObject.name)))
                .ToDictionary(entry => entry.Transform, entry => entry.Name);

            foreach (var gameObject in gameObjects) {
                var folder = shared.Contains(gameObject.name) ? $"{names[gameObject.transform]} ({GetPath(gameObject.transform.parent, names)})" : gameObject.name;
                foreach (var choice in ListChoices(gameObject, $"{folder.Replace('/', '∕')}/")) {
                    yield return shared.Contains(gameObject.name)
                        ? new SearchChoice<(Object, Type)>($"{choice.Path} ({folder.Replace('/', '∕')})", choice.Value, choice.DisabledReason, choice.Icon, choice.Path.Replace("/", " › "), choice.FolderIcon)
                        : choice;
                }
            }

            static IEnumerable<GameObject> ListRoots(Object owner) {
                var gameObject = owner switch {
                    GameObject itself => itself,
                    Component component => component.gameObject,
                    _ => null
                };
                if (!gameObject) return Enumerable.Empty<GameObject>();

                var stage = PrefabStageUtility.GetPrefabStage(gameObject);
                if (stage) return new[] { stage.prefabContentsRoot };
                if (EditorUtility.IsPersistent(gameObject)) return new[] { gameObject.transform.root.gameObject };

                return gameObject.scene.GetRootGameObjects();
            }

            static string GetPath(Transform transform, IReadOnlyDictionary<Transform, string> names) {
                return !transform ? "root" : string.Join(" › ", transform.GetComponentsInParent<Transform>(true).Reverse().Select(parent => names[parent]));
            }
        }

        /// <summary>
        /// Unity's own icon for its object types, such as a component's; an interface or a plain class gets the one Unity marks types with, as on the Project window's Search by Type button, so every row of a list has an icon.
        /// </summary>
        public static Texture2D GetIcon(Type type) {
            var icon = typeof(Object).IsAssignableFrom(type) ? AssetPreview.GetMiniTypeThumbnail(type) : null;
            return icon ? icon : (Texture2D)EditorGUIUtility.IconContent("FilterByType").image;
        }

        public static IEnumerable<MemberInfo> ListMembers(Type type) {
            return MemberAccess.List(type).Where(member => !roots.Contains(member.DeclaringType));
        }

        /// <summary>
        /// A new <see cref="TransitionProperty{T, V}"/> writing <paramref name="member"/> of <paramref name="target"/>, with no modifier yet.
        /// </summary>
        public static object CreateProperty(Type target, MemberInfo member) {
            return Activator.CreateInstance(typeof(TransitionProperty<,>).MakeGenericType(target, member.ValueType()), MemberAccess.GetId(target, member), null);
        }

        /// <summary>
        /// A new <see cref="TransitionBranch{T, U}"/> following <paramref name="path"/> from <paramref name="target"/> to <paramref name="reached"/>, with no node yet.
        /// </summary>
        public static object CreateBranch(Type target, string path, Type reached) {
            return Activator.CreateInstance(typeof(TransitionBranch<,>).MakeGenericType(target, reached), path);
        }

        /// <summary>
        /// A new target of <paramref name="type"/> on <paramref name="holder"/>, named as <paramref name="old"/>, carrying its nodes over as they are: each property whose member <paramref name="type"/> has, of the same value type, and whose modifier works on <paramref name="type"/>, as any does on a type deriving from the old one, and each branch whose path <paramref name="type"/> has, to the same type.<br/>
        /// The names of those left out come back in <paramref name="dropped"/>; empty slots are kept.
        /// </summary>
        public static ITransitionTarget Retarget(ITransitionTarget old, Type type, Object holder, out List<string> dropped) {
            var from = (IUntypedTarget)old;
            var copy = Create(type, holder, from.Label);
            var to = (IUntypedTarget)copy;

            dropped = new List<string>();
            foreach (var node in from.Nodes) {
                if (node is not IUntypedNode moving) {
                    if (!to.TryAdd(node)) dropped.Add(node.GetType().Name);
                    continue;
                }

                var moved = moving.Retarget(type);
                if (moved is null || !to.TryAdd(moved)) dropped.Add(MemberAccess.GetDisplayName(moving.Name));
            }

            return copy;
        }

        /// <param name="label">Null leaves the target named after its object.</param>
        public static ITransitionTarget Create(Type type, Object holder, string label = null) {
            return (ITransitionTarget)Activator.CreateInstance(typeof(TransitionTarget<>).MakeGenericType(type), holder, label);
        }
    }
}