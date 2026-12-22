using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using RiseOn.Serialization;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// One animation from hidden (<c>t</c> = 0) to shown (<c>t</c> = 1) over some objects, set up in the Inspector or in code.<br/>
    /// Its current contributions mix with those of other transitions, so each clock can run either way and turn around anywhere.<br/>
    /// The shown state of each member is captured when a transition first touches it, including Apply(1), until changed through TransitionRest.Set.
    /// </summary>
    [Serializable]
    public sealed class Transition {
        [SerializeField, Tooltip("The MonoBehaviour whose destruction drops what this transition still holds on its members. Empty: they stay until the transition is applied at 1 or collected.")]
        internal MonoBehaviour link;

        [NonSerialized] private TransitionLink lifetime;

        [SerializeField]
        internal ListSerRef<ITransitionTarget> targets = new();

        public IList<ITransitionTarget> Targets => targets;

        /// <summary>
        /// Adds <paramref name="target"/> to set properties on, such as <c>transition.Add(group).Add(g => g.alpha, modifier)</c>.
        /// </summary>
        public TransitionTarget<T> Add<T>(T target, string label = null) where T : class {
            var entry = new TransitionTarget<T>(target, label);
            targets.Add(entry);
            return entry;
        }

        /// <summary>
        /// Drops this root's contributions when <paramref name="token"/> is canceled, replacing any previous link.<br/>
        /// Takes precedence over the Link field; a different nonempty field is reported once.
        /// </summary>
        public void Link(CancellationToken token) {
            (lifetime ??= new TransitionLink()).Link(this, token, link, null);
        }

        /// <summary>
        /// Drops this root's contributions when <paramref name="owner"/> is destroyed, replacing any previous link.<br/>
        /// Takes precedence over the Link field; a different nonempty field is reported once.
        /// </summary>
        public void Link(MonoBehaviour owner) {
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            (lifetime ??= new TransitionLink()).Link(this, owner.destroyCancellationToken, link, owner);
        }

        /// <summary>
        /// Drops this root's contributions when <paramref name="owner"/> is destroyed, using UniTask's destruction token and replacing any previous link.<br/>
        /// Takes precedence over the Link field; a nonempty field is reported as a different link once.
        /// </summary>
        public void Link(GameObject owner) {
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            Link(owner.GetCancellationTokenOnDestroy());
        }

        public void Apply(float t) {
            if (!float.IsFinite(t)) throw new ArgumentException("Progress must be finite.", nameof(t));
            TransitionMixer.Run((Root: this, Progress: t), static state => {
                var (root, t) = state;
                if (!(root.lifetime ??= new TransitionLink()).Apply(root, root.link)) return;
                var context = TransitionMixer.BeginApply(root);
                try {
                    for (var i = 0; i < root.targets.Count; i++) root.targets[i]?.Apply(t, context);
                } finally {
                    TransitionMixer.EndApply(context);
                }
            });
        }
    }
}