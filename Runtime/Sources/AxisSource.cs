using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// One axis of a struct source, such as <c>y</c> of a <see cref="Vector2"/>; the axes come from <see cref="ValueAxes"/>.
    /// </summary>
    [Serializable, TypeRegistryItem("Axis", "Vector")]
    public sealed class AxisSource<T, [Axes] TVector> : ITransitionSource<T, float> where T : class where TVector : struct {
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        private ITransitionSource<T, TVector> source;

        [SerializeField, ValueDropdown(nameof(ListAxes))]
        private string axis;

        [NonSerialized] private bool isReported;

        public AxisSource() { }

        public AxisSource(ITransitionSource<T, TVector> source, string axis) {
            this.source = source;
            this.axis = axis;
        }

        public bool TryEvaluate(float t, T target, out float value) {
            value = default;
            if (source == null) {
                if (!isReported) TransitionLog.Once(ref isReported, "The Axis source has no child source; its consuming modifier contributes identity.");
                return false;
            }

            var index = ValueAxes<TVector>.IndexOf(axis);
            if (index < 0) {
                if (!isReported) TransitionLog.Once(ref isReported, $"{typeof(TVector).Name} has no registered axis \"{axis}\"; its consuming modifier contributes identity.");
                return false;
            }

            if (!source.TryEvaluate(t, target, out var vector)) return false;

            value = ValueAxes<TVector>.Read(vector, index);
            return true;
        }

        private IReadOnlyList<string> ListAxes() {
            return ValueAxes.GetNames(typeof(TVector));
        }
    }
}