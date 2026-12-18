using System;
using LitMotion;
using RiseOn.Core.LitMotion;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Blends toward its source with a weight that approaches zero at rest.<br/>
    /// At t = 1 the contribution is always removed, regardless of the source or ease.
    /// </summary>
    [Serializable, TypeRegistryItem("Blend")]
    [RequiresOperation(typeof(IAffine<>))]
    public sealed class BlendModifier<T, V> : ITransitionModifier<T, V> where T : class {
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        private ITransitionSource<T, V> to = new ConstantSource<V>();

        [SerializeField]
        private float weight = 1f;

        [SerializeField, MinMaxSlider(0f, 1f, true)]
        [PropertyTooltip("The part of the 0-1 progress this change runs over; its eased progress is held at the start before it and at the end after it.")]
        private Vector2 range = new(0f, 1f);

        [SerializeField, EndsAtRest]
        internal EaseExt ease = TransitionEaseUtils.Create(Ease.OutCubic);

        [NonSerialized] private bool isEndReported;
        [NonSerialized] private bool isMissingReported;

        /// <summary>
        /// Creates a blend toward a constant of the value type's default, with full hidden weight, the full progress range, and OutCubic ease.
        /// </summary>
        public BlendModifier() { }

        /// <summary>
        /// Blends toward <paramref name="to"/> with <paramref name="weight"/> at the hidden end, fading to zero over the progress from <paramref name="start"/> to <paramref name="end"/>, using <paramref name="ease"/>.<br/>
        /// The source is evaluated at the original progress; the range remaps only the ease.<br/>
        /// An ease that does not end at 1 makes the modifier contribute identity at every t until the ease is fixed.
        /// </summary>
        public BlendModifier(ITransitionSource<T, V> to, float weight = 1f, Ease ease = Ease.OutCubic, float start = 0f, float end = 1f) {
            this.to = to;
            this.weight = weight;
            this.ease = TransitionEaseUtils.Create(ease);
            range = new Vector2(start, end);
        }

        public TransitionVelocity Evaluate(float t, T target) {
            if (to == null) {
                if (!isMissingReported) TransitionLog.Once(ref isMissingReported, "The Blend configuration has no to source; its contribution is identity.");
                return default;
            }

            var end = ease.Evaluate(1f);
            if (float.IsNaN(end) || float.IsInfinity(end) || Mathf.Abs(end - 1f) > 1e-4f) {
                if (!isEndReported) TransitionLog.Once(ref isEndReported, "The Blend configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
                return default;
            }

            if (t >= 1f) return default;

            var p = ease.Evaluate(TransitionUtils.Remap(t, range.x, range.y));
            var affine = TransitionMix.GetAffine<V>();
            if (affine == null) return default;

            if (!to.TryEvaluate(t, target, out var value)) return default;
            var w = weight * (1d - p);
            var alpha = default(AffineChannels);
            var beta = default(AffineChannels);
            for (var i = 0; i < affine.Channels; i++) {
                alpha[i] = 1f - w;
                beta[i] = w * affine.Read(value, i);
            }

            return TransitionMix.FromAffine(alpha, beta, affine.Channels);
        }
    }
}