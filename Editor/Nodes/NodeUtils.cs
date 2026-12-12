using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseOn.Utils.Editor;
using RiseOn.Utils.Editor.SearchWindow;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace RiseOn.Transitions.Editor {
    /// <summary>
    /// What the Inspector does the same on every list of nodes: that of a target, a branch, or an unbound target.<br/>
    /// Adding one picks it in one list by name, as code completion does: a property writing a member worth writing, or a branch following a member to an object.<br/>
    /// Picking a branch steps on from the type it reaches until Branch Here ends the path; its row shows the arrow of a folder.<br/>
    /// Every row shows the member's type in its own column and non-public access in a badge.<br/>
    /// Two interfaces declaring one name are two rows, each named with its interface, as <c>IA.Value</c>.
    /// </summary>
    internal static class NodeUtils {
        /// <summary>
        /// Opens the window picking a node for a list of nodes of <paramref name="type"/> under <paramref name="button"/>, None first; <paramref name="add"/> gets a maker of the node picked, called once for each value the list is drawn for, null for None.<br/>
        /// Includes properties alongside branches when <paramref name="withProperties"/>.
        /// </summary>
        public static void ShowAdd(Rect button, Type type, bool withProperties, Action<Func<object>> add) {
            MemberSearchWindow window = null;
            var choices = ListChoices(type, withProperties).Prepend(SearchChoice<Pick>.None());

            window = MemberSearchWindow.OpenMembers(button, "Node", choices, (Pick picked) => {
                if (picked is null) add(() => null);
                else if (picked.IsBranch) Follow(window, type, add, new List<MemberInfo> { picked.Member });
                else TryAddSelection(type, new[] { picked.Member }, false, add, Reject);
            });

            // Each step lists Branch Here first, ending the path at the type reached, then the members going on from it.
            static void Follow(MemberSearchWindow window, Type type, Action<Func<object>> add, List<MemberInfo> hops) {
                var reached = hops[^1].ValueType();
                var path = MemberAccess.GetPathId(type, hops);
                var steps = ListChoices(reached, false)
                    .Prepend(new SearchChoice<Pick>("Branch Here", new Pick(null, true), icon: () => TargetTypeUtils.GetIcon(reached), labelSearch: "Branch Here") { SecondaryLabel = reached.GetNiceName() });

                window.PresentMembers($"{type.GetNiceName()}.{MemberAccess.GetDisplayName(path, type)}", steps, (Pick next) => {
                    if (next.Member is null) {
                        TryAddSelection(type, hops, true, add, Reject);
                        return;
                    }

                    hops.Add(next.Member);
                    Follow(window, type, add, hops);
                });
            }

            static void Reject(string message) {
                EditorUtility.DisplayDialog("Cannot Add Transition Node", message, "OK");
            }
        }

        // Both picker completion paths validate before handing a node factory to the Inspector.
        internal static bool TryAddSelection(Type type, IReadOnlyList<MemberInfo> hops, bool isBranch, Action<Func<object>> add, Action<string> reject) {
            var id = MemberAccess.GetPathId(type, hops);
            var found = isBranch ? MemberAccess.FindPath(type, id) : new[] { MemberAccess.Find(type, id) };
            if (found is null || !found.SequenceEqual(hops)) {
                reject($"Cannot add this transition node: '{id}' cannot be resolved to the selected member path on {type.GetNiceName()}. No node was added.");
                return false;
            }

            var member = hops[^1];
            add(isBranch ? () => TargetTypeUtils.CreateBranch(type, id, member.ValueType()) : () => TargetTypeUtils.CreateProperty(type, member));
            return true;
        }

        // The members of type a node starts from, by name, a property before a branch of the same name; the properties left out when withProperties is false,
        // as on a branch's later steps.
        internal static IEnumerable<SearchChoice<Pick>> ListChoices(Type type, bool withProperties) {
            var properties = withProperties ? TargetTypeUtils.ListMembers(type).Select(member => new Pick(member, false)) : Enumerable.Empty<Pick>();
            var picks = properties
                .Concat(MemberAccess.ListReadable(type).Select(member => new Pick(member, true)))
                .OrderBy(pick => pick.Member.Name, StringComparer.Ordinal)
                .ThenBy(pick => MemberAccess.GetId(type, pick.Member), StringComparer.Ordinal)
                .ThenBy(pick => pick.IsBranch);

            return picks.Select(pick => {
                var member = pick.Member;
                var id = MemberAccess.GetId(type, member);
                var label = MemberAccess.GetDisplayName(member, type, id);
                var fullName = $"{member.DeclaringType.FullName}.{member.Name}";
                var found = pick.IsBranch ? MemberAccess.FindReadable(type, id) : MemberAccess.Find(type, id);
                var reason = found == member ? null : $"ID '{id}' resolves to another member or is unavailable. This choice cannot be added.";
                return new SearchChoice<Pick>(label, pick, reason,
                    () => TargetTypeUtils.GetIcon(member.ValueType()), labelSearch: fullName, hasNextStep: pick.IsBranch, tooltip: fullName) {
                    SecondaryLabel = member.ValueType().GetNiceName(),
                    BadgeLabel = MemberAccess.Visibility(member)
                };
            });
        }

        /// <summary>
        /// Adds a node made by <paramref name="make"/> to the list <paramref name="nodes"/> gives of each value of <paramref name="property"/>.
        /// </summary>
        public static void Add(InspectorProperty property, Func<object, IUntypedNodes> nodes, Func<object> make) {
            TransitionGraphEditing.Prepare(property, "Add Transition Node");
            for (var i = 0; i < property.ValueEntry.ValueCount; i++) if (property.ValueEntry.WeakValues[i] is { } value) nodes(value)?.TryAdd(make());

            property.ValueEntry.WeakValues.ForceMarkDirty();
            property.State.Expanded = true;
        }

        public static void Move<TNode>(InspectorProperty property, Func<object, IList<TNode>> nodes, int from, int to) {
            TransitionGraphEditing.Prepare(property, "Move Transition Node");
            for (var i = 0; i < property.ValueEntry.ValueCount; i++) {
                if (property.ValueEntry.WeakValues[i] is not { } value) continue;
                var list = nodes(value);
                if (list is null) continue;
                if (from >= list.Count || to >= list.Count) continue;

                var node = list[from];
                list.RemoveAt(from);
                list.Insert(to, node);
            }

            property.ValueEntry.WeakValues.ForceMarkDirty();
        }

        public static void Remove<TNode>(InspectorProperty property, Func<object, IList<TNode>> nodes, int index) {
            TransitionGraphEditing.Prepare(property, "Remove Transition Node");
            for (var i = 0; i < property.ValueEntry.ValueCount; i++) {
                if (property.ValueEntry.WeakValues[i] is not { } value) continue;
                var list = nodes(value);
                if (list is null) continue;
                if (index >= list.Count) continue;

                list.RemoveAt(index);
            }

            property.ValueEntry.WeakValues.ForceMarkDirty();
        }

        /// <summary>
        /// Queues a pack-owned edit until the current property draw has finished, on the Inspector's next repaint, made to happen now.
        /// </summary>
        public static void Run(InspectorProperty property, Action action) {
            property.Tree.DelayActionUntilRepaint(action);
            InternalEditorUtility.RepaintAllViews();
        }

        // A member picked: one a property writes, or one a branch follows; a branch's step of its own with no member is Branch Here.
        internal sealed class Pick {
            public readonly MemberInfo Member;
            public readonly bool IsBranch;

            public Pick(MemberInfo member, bool isBranch) {
                Member = member;
                IsBranch = isBranch;
            }
        }
    }
}