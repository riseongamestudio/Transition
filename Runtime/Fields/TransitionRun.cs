using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition {
    /// <summary>A snapshot of a field at the start of one run.<br/>Apply the current progress in either direction; disposing or canceling releases only this run.</summary>
    public sealed class TransitionRun : IDisposable {
        private readonly List<(Object Target, ITransitionPayload Payload)> entries = new();
        private readonly CancellationTokenSource cancellation;
        private Transition custom;
        private bool disposed;

        /// <summary>Whether Begin accepted the definition and targets.<br/>Valid empty definitions and unmatched targets remain valid, even after disposal or cancellation.</summary>
        public bool IsValid { get; }

        internal TransitionRun(bool isValid, CancellationToken token) {
            IsValid = isValid;
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        }

        internal void Add(Object target, ITransitionPayload definition) {
            if (definition is null) return;
            // One clone per object and run: Link never mutates an asset or another use's lifetime.
            var copy = definition.Copy();
            copy.Link(cancellation.Token);
            entries.Add((target, copy));
        }

        internal void SetCustom(Transition definition) {
            if (definition is null) return;
            custom = JsonUtility.FromJson<Transition>(JsonUtility.ToJson(definition));
            custom.link = null;
            custom.Link(cancellation.Token);
        }

        public void Apply(float progress) {
            if (!float.IsFinite(progress)) throw new ArgumentException("Progress must be finite.", nameof(progress));
            if (disposed || cancellation.IsCancellationRequested) return;
            custom?.Apply(progress);
            foreach (var entry in entries) entry.Payload.Apply(entry.Target, progress);
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            cancellation.Cancel();
            cancellation.Dispose();
            entries.Clear();
            custom = null;
        }
    }
}