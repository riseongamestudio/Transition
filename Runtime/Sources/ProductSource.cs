using System;
using RiseOn.Serialization;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The product of several sources; invalid when empty.<br/>
    /// Needs an <see cref="IMultiplication&lt;V&gt;"/> for <typeparamref name="V"/>.
    /// </summary>
    [Serializable, TypeRegistryItem("Product", "Combine")]
    [RequiresOperation(typeof(IMultiplication<>))]
    public sealed class ProductSource<T, V> : ITransitionSource<T, V> where T : class {
        [SerializeField]
        private ListSerRef<ITransitionSource<T, V>> sources = new();

        [NonSerialized] private bool isReported;

        public ProductSource() { }

        public ProductSource(params ITransitionSource<T, V>[] sources) {
            foreach (var source in sources) this.sources.Add(source);
        }

        public bool TryEvaluate(float t, T target, out V value) {
            value = default;
            var operation = Operation<IMultiplication<V>>.Instance;
            if (operation == null || sources == null || sources.Count == 0) {
                if (!isReported) TransitionLog.Once(ref isReported, $"The Product source requires IMultiplication<{typeof(V).Name}> and at least one child source; its consuming modifier contributes identity.");
                return false;
            }

            var product = default(V);
            for (var i = 0; i < sources.Count; i++) {
                if (sources[i] == null) {
                    if (!isReported) TransitionLog.Once(ref isReported, "The Product source has a null child source; its consuming modifier contributes identity.");
                    return false;
                }

                if (!sources[i].TryEvaluate(t, target, out var child)) return false;

                product = i == 0 ? child : operation.Apply(product, child);
            }

            value = product;
            return true;
        }
    }
}