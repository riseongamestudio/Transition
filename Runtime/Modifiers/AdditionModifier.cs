using System;
using LitMotion;
using RiseOn.Core.LitMotion;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Adds an offset from its hidden value to zero, mixed with all other effects on the member.<br/>
    /// At t = 1 the contribution is always removed, regardless of the source or ease.
    /// </summary>
    [Serializable, TypeRegistryItem("Addition")]
    [RequiresOperation(typeof(IAffine<>))]
    public sealed class AdditionModifier<T, V> : ITransitionModifier<T, V> where T : class {
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        internal ITransitionSource<T, V> from = new ConstantSource<V>();

        [SerializeField, MinMaxSlider(0f, 1f, true)]
        [PropertyTooltip("The part of the 0-1 progress this change runs over; its eased progress is held at the start before it and at the end after it.")]
        private Vector2 range = new(0f, 1f);

        [SerializeField, EndsAtRest]
        internal EaseExt ease = TransitionEaseUtils.Create(Ease.OutCubic);

        [NonSerialized] private bool isEndReported;
        [NonSerialized] private bool isMissingReported;

        /// <summary>
        /// Creates an addition with a constant hidden offset of the value type's default, the full progress range, and OutCubic ease.
        /// </summary>
        public AdditionModifier() { }

        /// <summary>
        /// Adds the offset from <paramref name="from"/> toward zero over the progress from <paramref name="start"/> to <paramref name="end"/>, using <paramref name="ease"/>.<br/>
        /// The source is evaluated at the original progress; the range remaps only the ease.<br/>
        /// An ease that does not end at 1 makes the modifier contribute identity at every t until the ease is fixed.
        /// </summary>
        public AdditionModifier(ITransitionSource<T, V> from, Ease ease = Ease.OutCubic, float start = 0f, float end = 1f) {
            this.from = from;
            this.ease = TransitionEaseUtils.Create(ease);
            range = new Vector2(start, end);
        }

        public TransitionVelocity Evaluate(float t, T target) {
            if (from == null) {
                if (!isMissingReported) TransitionLog.Once(ref isMissingReported, "The Addition configuration has no from source; its contribution is identity.");
                return default;
            }

            var end = ease.Evaluate(1f);
            if (float.IsNaN(end) || float.IsInfinity(end) || Mathf.Abs(end - 1f) > 1e-4f) {
                if (!isEndReported) TransitionLog.Once(ref isEndReported, "The Addition configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
                return default;
            }

            if (t >= 1f) return default;

            var p = ease.Evaluate(TransitionUtils.Remap(t, range.x, range.y));
            var affine = TransitionMix.GetAffine<V>();
            if (affine == null) return default;

            if (!from.TryEvaluate(t, target, out var value)) return default;
            var alpha = default(AffineChannels);
            var beta = default(AffineChannels);
            for (var i = 0; i < affine.Channels; i++) {
                alpha[i] = 1f;
                beta[i] = affine.Read(value, i) * (1d - p);
            }

            return TransitionMix.FromAffine(alpha, beta, affine.Channels);
        }
    }
}