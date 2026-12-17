using System;
using RiseOn.Serialization;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Builds a struct from one number source per axis, in the order <see cref="ValueAxes"/> registers them (<c>x</c>, <c>y</c>, …).
    /// </summary>
    [Serializable, TypeRegistryItem("Vector", "Vector")]
    public sealed class VectorSource<T, [Axes] TVector> : ITransitionSource<T, TVector> where T : class where TVector : struct {
        [SerializeField]
        private ListSerRef<ITransitionSource<T, float>> axes = new();

        [NonSerialized] private bool isReported;

        public VectorSource() { }

        public VectorSource(params ITransitionSource<T, float>[] axes) {
            foreach (var axis in axes) this.axes.Add(axis);
        }

        public bool TryEvaluate(float t, T target, out TVector value) {
            value = default;
            var count = ValueAxes.GetNames(typeof(TVector)).Count;
            if (count == 0 || axes == null || axes.Count != count) {
                if (!isReported) TransitionLog.Once(ref isReported, $"The Vector source requires one source per registered axis of {typeof(TVector).Name}; its consuming modifier contributes identity.");
                return false;
            }

            var vector = default(TVector);
            for (var i = 0; i < count; i++) {
                if (axes[i] == null) {
                    if (!isReported) TransitionLog.Once(ref isReported, "The Vector source has a null child source; its consuming modifier contributes identity.");
                    return false;
                }

                if (!axes[i].TryEvaluate(t, target, out var axis)) return false;

                vector = ValueAxes<TVector>.Write(vector, i, axis);
            }

            value = vector;
            return true;
        }
    }
}