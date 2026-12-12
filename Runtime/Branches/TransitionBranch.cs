using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using RiseOn.Serializables;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions {
    /// <summary>
    /// Reaches another object through public properties or marked fields or properties (<see cref="Path"/>), one or several in a row, and writes its own nodes on it.<br/>
    /// <typeparamref name="U"/> is the type the last property is declared as.<br/>
    /// The path is read again on every apply, so it follows the object the properties name now; when it reaches nothing, the branch is skipped.
    /// </summary>
    [Serializable]
    public sealed class TransitionBranch<T, U> : ITransitionNode<T>, IUntypedNode, IUntypedBranch where T : class where U : class {
        // Picked when the branch is added, and named by the Inspector's header.
        [SerializeField, HideInInspector]
        internal string path;

        [SerializeField]
        internal ListSerRef<ITransitionNode<U>> nodes = new();

        [NonSerialized] private string foundPath;
        [NonSerialized] private MemberInfo[] hops;
        [NonSerialized] private bool isFound;
        [NonSerialized] private bool isReported;
        [NonSerialized] private bool isEmptyReported;
        [NonSerialized] private bool isStructReported;

        public TransitionBranch() { }

        public TransitionBranch(string path) {
            this.path = path;
        }

        public string Path => path;

        public IList<ITransitionNode<U>> Nodes => nodes;

        string IUntypedNode.Name => path;

        Type IUntypedNodes.NodeTarget => typeof(U);

        IEnumerable IUntypedNodes.Nodes => nodes;

        bool IUntypedNodes.TryAdd(object node) {
            if (node is not null && node is not ITransitionNode<U>) return false;

            nodes.Add((ITransitionNode<U>)node);
            return true;
        }

        // The nodes are kept as they are: they work on U, which the path reaches from the new type as from T.
        object IUntypedNode.Retarget(Type target) {
            var found = MemberAccess.FindPath(target, path);
            if (found is null || found[^1].ValueType() != typeof(U)) return null;

            var copy = (IUntypedNodes)Activator.CreateInstance(typeof(TransitionBranch<,>).MakeGenericType(target, typeof(U)), MemberAccess.GetPathId(target, found));
            foreach (var node in nodes) copy.TryAdd(node);
            return copy;
        }

        void IUntypedNode.ListWrites(object target, ICollection<(object Instance, MemberInfo Member)> writes) {
            var reached = Reach(target);
            if (reached is null) return;

            foreach (var node in nodes) (node as IUntypedNode)?.ListWrites(reached, writes);
        }

        object IUntypedBranch.Reach(object target) {
            return Reach(target);
        }

        // Read through reflection, so it leaves nothing behind for the transitions running.
        private object Reach(object target) {
            var found = MemberAccess.FindPath(typeof(T), path);
            if (found is null || found[^1].ValueType() != typeof(U)) return null;

            var current = target;
            foreach (var hop in found) {
                current = IsNone(current) ? null : hop.GetValue(current);
            }

            return IsNone(current) || current.GetType().IsValueType ? null : current;
        }

        /// <summary>
        /// Adds a property written through <paramref name="member"/> of the object reached, such as <c>group => group.alpha</c>.<br/>
        /// The expression references only the getter; the game must preserve the property, for example with <c>[UnityEngine.Scripting.Preserve]</c> on it or a link.xml entry.
        /// </summary>
        public TransitionBranch<T, U> Add<V>(Expression<Func<U, V>> member, ITransitionModifier<U, V> modifier) {
            nodes.Add(new TransitionProperty<U, V>(MemberAccess.GetName(member), modifier));
            return this;
        }

        /// <summary>
        /// Adds a branch reaching on from the object reached through <paramref name="path"/>, such as <c>page => page.Root.Group</c>, and returns it.
        /// </summary>
        public TransitionBranch<U, W> Branch<W>(Expression<Func<U, W>> path) where W : class {
            var branch = new TransitionBranch<U, W>(MemberAccess.GetPath(path));
            nodes.Add(branch);
            return branch;
        }

        public void Apply(T target, float t, TransitionContext context) {
            var reached = Follow(this, target);
            if (reached is null) return;

            for (var i = 0; i < nodes.Count; i++) nodes[i]?.Apply(reached, t, context);

            static U Follow(TransitionBranch<T, U> node, T target) {
                var found = Find(node);
                if (found is null) return null;

                object current = target;
                for (var i = 0; i < found.Length; i++) {
                    current = TransitionMixer.Follow(current, found[i]);
                    if (!IsNone(current)) continue;

                    if (!node.isEmptyReported) TransitionLog.Once(ref node.isEmptyReported, $"Branch {typeof(T).Name}.{node.path} reaches nothing; it is skipped.");
                    return null;
                }

                if (current.GetType().IsValueType) {
                    if (!node.isStructReported) TransitionLog.Once(ref node.isStructReported, $"Branch {typeof(T).Name}.{node.path} reaches a struct, whose writes would be lost on a boxed copy; it is skipped.");
                    return null;
                }

                return (U)current;

                // Resolve each hop on its declared type.
                static MemberInfo[] Find(TransitionBranch<T, U> branch) {
                    if (branch.isFound && branch.path == branch.foundPath) return branch.hops;

                    branch.isFound = true;
                    branch.foundPath = branch.path;
                    branch.hops = MemberAccess.FindPath(typeof(T), branch.path);
                    if (branch.hops is null) {
                        if (!branch.isReported) TransitionLog.Once(ref branch.isReported, $"{typeof(T).Name} has no single path \"{branch.path}\" of reachable members with readable access; the branch is skipped.");
                    } else if (branch.hops[^1].ValueType() != typeof(U)) {
                        if (!branch.isReported) TransitionLog.Once(ref branch.isReported, $"{typeof(T).Name}.{branch.path} is {branch.hops[^1].ValueType().Name}, not {typeof(U).Name}; the branch is skipped.");
                        branch.hops = null;
                    }

                    return branch.hops;
                }
            }
        }

        void IUntypedNode.Release(object target, object owner) {
            var reached = Reach(target);
            if (reached is null) return;

            foreach (var node in nodes) (node as IUntypedNode)?.Release(reached, owner);
        }

        void IUntypedNode.ReleaseAll(object owner) {
            foreach (var node in nodes) (node as IUntypedNode)?.ReleaseAll(owner);
        }

        private static bool IsNone(object value) {
            return value is null || value is Object unity && !unity;
        }
    }
}