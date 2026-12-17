using System;
using System.Threading;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>The shared lifetime registration of a root transition.</summary>
    internal sealed class TransitionLink {
        private CancellationTokenRegistration registration;
        private CancellationToken token;
        private int generation;
        private bool isLinkedInCode;
        private bool isFieldLinked;
        private bool isConflictReported;
        private MonoBehaviour linkedOwner;

        public void Link(object root, CancellationToken token, MonoBehaviour field, MonoBehaviour component) {
            registration.Dispose();
            isLinkedInCode = true;
            linkedOwner = component;
            if (field != null && !ReferenceEquals(field, component)) {
                if (!isConflictReported) TransitionLog.Once(ref isConflictReported, "The code Link differs from the Link field; code wins over the Link field.");
            }

            Register(root, token);
        }

        // The token records cancellation before its callbacks run; queued releases cannot outlive a replacement link.
        private void Register(object root, CancellationToken token) {
            this.token = token;
            var current = Interlocked.Increment(ref generation);
            registration = token.Register(() => TransitionMixer.OnMainThread(() => {
                TransitionMixer.Release(root, () => Volatile.Read(ref generation) == current && token.IsCancellationRequested);
            }));
        }

        public bool Apply(object root, MonoBehaviour field) {
            if (isLinkedInCode) {
                if (field != null && !ReferenceEquals(field, linkedOwner)) {
                    if (!isConflictReported) TransitionLog.Once(ref isConflictReported, "The code Link differs from the Link field; code wins over the Link field.");
                }
            } else if (Application.isPlaying && !isFieldLinked) {
                isFieldLinked = true;
                if (!ReferenceEquals(field, null)) Register(root, field == null ? new CancellationToken(true) : field.destroyCancellationToken);
            }

            return !token.IsCancellationRequested;
        }
    }
}