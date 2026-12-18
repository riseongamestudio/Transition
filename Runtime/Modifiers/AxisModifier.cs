using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Runs a number modifier on one axis of a struct, such as <c>y</c> of a <see cref="Vector2"/>, leaving the other axes as they are; the axes come from <see cref="ValueAxes"/>.
    /// </summary>
    [Serializable, TypeRegistryItem("Axis")]
    [RequiresOperation(typeof(IAffine<>))]
    public sealed class AxisModifier<T, [Axes] TVector> : ITransitionModifier<T, TVector> where T : class where TVector : struct {
        [SerializeField, ValueDropdown(nameof(ListAxes))]
        private string axis;

        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        private ITransitionModifier<T, float> modifier;

        [NonSerialized] private bool isReported;
        [NonSerialized] private bool isMissingReported;

        /// <summary>
        /// Creates an axis modifier with no axis or number modifier selected.
        /// </summary>
        public AxisModifier() { }

        /// <summary>
        /// Runs <paramref name="modifier"/> on the registered <paramref name="axis"/> of <typeparamref name="TVector"/>, leaving the other channels unchanged.<br/>
        /// The axis name comes from ValueAxes; a missing axis is reported once and skipped.
        /// </summary>
        public AxisModifier(string axis, ITransitionModifier<T, float> modifier) {
            this.axis = axis;
            this.modifier = modifier;
        }

        public TransitionVelocity Evaluate(float t, T target) {
            if (modifier == null) {
                if (!isMissingReported) TransitionLog.Once(ref isMissingReported, "The Axis configuration has no inner modifier; its contribution is identity.");
                return default;
            }

            if (t >= 1f) return default;

            var velocity = modifier.Evaluate(t, target);

            var affine = TransitionMix.GetAffine<TVector>();
            if (affine == null) return default;

            var index = ValueAxes<TVector>.IndexOf(axis);
            if (index < 0 || index >= affine.Channels) {
                if (!isReported) TransitionLog.Once(ref isReported, $"{typeof(TVector).Name} has no registered axis \"{axis}\"; the modifier is skipped.");
                return default;
            }

            return velocity.OnAxis(index);
        }

        private IReadOnlyList<string> ListAxes() {
            return ValueAxes.GetNames(typeof(TVector));
        }
    }
}