using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Serialization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition {
    /// <summary>
    /// The nodes of a target without its object: written on whichever object is passed to <see cref="Apply"/>, such as each element a page covers.<br/>
    /// <typeparamref name="T"/> is fixed in code, often an interface naming what the nodes reach.<br/>
    /// Each object keeps its own rest values.<br/>
    /// A struct passed through an interface is boxed, so writes on it would be lost; it is reported once and skipped.
    /// </summary>
    [Serializable]
    public sealed class TransitionUnboundTarget<T> : IUntypedNodes, ITransitionPayload where T : class {
        [SerializeField, Tooltip("The MonoBehaviour whose destruction drops what this transition still holds on its members. Empty: they stay until the transition is applied at 1 or collected.")]
        internal MonoBehaviour link;

        [NonSerialized] private TransitionLink lifetime;

        [SerializeField]
        internal ListSerRef<ITransitionNode<T>> nodes = new();

        [NonSerialized] private bool isNoneReported;
        [NonSerialized] private bool isStructReported;

        public IList<ITransitionNode<T>> Nodes => nodes;

        ITransitionPayload ITransitionPayload.Copy() {
            var copy = JsonUtility.FromJson<TransitionUnboundTarget<T>>(JsonUtility.ToJson(this));
            copy.link = null;
            return copy;
        }

        void ITransitionPayload.Apply(Object target, float progress) => Apply(target as T, progress);

        Type IUntypedNodes.NodeTarget => typeof(T);

        IEnumerable IUntypedNodes.Nodes => nodes;

        bool IUntypedNodes.TryAdd(object node) {
            if (node is not null && node is not ITransitionNode<T>) return false;

            nodes.Add((ITransitionNode<T>)node);
            return true;
        }

        /// <summary>
        /// Adds a property written through <paramref name="member"/>, such as <c>group => group.alpha</c>.<br/>
        /// Marked members are preserved automatically; an unmarked property needs preservation of both accessors by the game.
        /// </summary>
        public TransitionUnboundTarget<T> Add<V>(Expression<Func<T, V>> member, ITransitionModifier<T, V> modifier) {
            nodes.Add(new TransitionProperty<T, V>(MemberAccess.GetName(member), modifier));
            return this;
        }

        /// <summary>
        /// Adds a branch reaching another object through <paramref name="path"/>, such as <c>page => page.Root.Group</c>, and returns it.
        /// </summary>
        public TransitionBranch<T, U> Branch<U>(Expression<Func<T, U>> path) where U : class {
            var branch = new TransitionBranch<T, U>(MemberAccess.GetPath(path));
            nodes.Add(branch);
            return branch;
        }

        /// <summary>
        /// Drops this root's contributions on every object it has been applied to when <paramref name="token"/> is canceled, replacing any previous link.<br/>
        /// Takes precedence over the Link field; a different nonempty field is reported once.
        /// </summary>
        public void Link(CancellationToken token) {
            (lifetime ??= new TransitionLink()).Link(this, token, link, null);
        }

        /// <summary>
        /// Drops this root's contributions on every object it has been applied to when <paramref name="owner"/> is destroyed, replacing any previous link.<br/>
        /// Takes precedence over the Link field; a different nonempty field is reported once.
        /// </summary>
        public void Link(MonoBehaviour owner) {
            if (!owner) throw new ArgumentNullException(nameof(owner));

            (lifetime ??= new TransitionLink()).Link(this, owner.destroyCancellationToken, link, owner);
        }

        /// <summary>
        /// Drops this root's contributions on every object it has been applied to when <paramref name="owner"/> is destroyed, using UniTask's destruction token and replacing any previous link.<br/>
        /// Takes precedence over the Link field; a nonempty field is reported as a different link once.
        /// </summary>
        public void Link(GameObject owner) {
            if (!owner) throw new ArgumentNullException(nameof(owner));

            Link(owner.GetCancellationTokenOnDestroy());
        }

        public void Apply(T target, float t) {
            if (!float.IsFinite(t)) throw new ArgumentException("Progress must be finite.", nameof(t));
            TransitionMixer.Run((Root: this, Target: target, Progress: t), static state => {
                var (root, target, t) = state;
                if (target is null || target is Object unity && !unity) {
                    if (!root.isNoneReported) TransitionLog.Once(ref root.isNoneReported, $"An unbound target ({typeof(T).Name}) was applied to nothing; it is skipped.");
                    return;
                }

                if (target.GetType().IsValueType) {
                    if (!root.isStructReported) TransitionLog.Once(ref root.isStructReported, $"An unbound target ({typeof(T).Name}) was applied to {target.GetType().Name}, a struct, whose writes would be lost on a boxed copy; it is skipped.");
                    return;
                }

                if (!(root.lifetime ??= new TransitionLink()).Apply(root, root.link)) return;
                var context = TransitionMixer.BeginApply(root, target);
                try {
                    for (var i = 0; i < root.nodes.Count; i++) root.nodes[i]?.Apply(target, t, context);
                } finally {
                    TransitionMixer.EndApply(context);
                }
            });
        }
    }
}