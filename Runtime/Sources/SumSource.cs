using System;
using RiseOn.Serialization;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The sum of several sources; invalid when empty.<br/>
    /// Needs an <see cref="IAddition&lt;V&gt;"/> for <typeparamref name="V"/>.
    /// </summary>
    [Serializable, TypeRegistryItem("Sum", "Combine")]
    [RequiresOperation(typeof(IAddition<>))]
    public sealed class SumSource<T, V> : ITransitionSource<T, V> where T : class {
        [SerializeField]
        private ListSerRef<ITransitionSource<T, V>> sources = new();

        [NonSerialized] private bool isReported;

        public SumSource() { }

        public SumSource(params ITransitionSource<T, V>[] sources) {
            foreach (var source in sources) this.sources.Add(source);
        }

        public bool TryEvaluate(float t, T target, out V value) {
            value = default;
            var operation = Operation<IAddition<V>>.Instance;
            if (operation == null || sources == null || sources.Count == 0) {
                if (!isReported) TransitionLog.Once(ref isReported, $"The Sum source requires IAddition<{typeof(V).Name}> and at least one child source; its consuming modifier contributes identity.");
                return false;
            }

            var sum = default(V);
            for (var i = 0; i < sources.Count; i++) {
                if (sources[i] == null) {
                    if (!isReported) TransitionLog.Once(ref isReported, "The Sum source has a null child source; its consuming modifier contributes identity.");
                    return false;
                }

                if (!sources[i].TryEvaluate(t, target, out var child)) return false;

                sum = i == 0 ? child : operation.Apply(sum, child);
            }

            value = sum;
            return true;
        }
    }
}