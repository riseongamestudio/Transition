using System;
using LitMotion;
using RiseOn.Core.LitMotion;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Interpolates between <see cref="From"/> and <see cref="To"/> over a part of the clock, holding the interpolation at ease(0) before it and ease(1) after it.<br/>
    /// These are exactly From and To only when ease(0) = 0 and ease(1) = 1.<br/>
    /// Needs an <see cref="IInterpolation&lt;V&gt;"/> for <typeparamref name="V"/>.
    /// </summary>
    [Serializable, TypeRegistryItem("Tween", "Value")]
    [RequiresOperation(typeof(IInterpolation<>))]
    public sealed class TweenSource<T, V> : ITransitionSource<T, V> where T : class {
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        private ITransitionSource<T, V> from = new ConstantSource<V>();

        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        private ITransitionSource<T, V> to = new ConstantSource<V>();

        [SerializeField, MinMaxSlider(0f, 1f, true)]
        private Vector2 range = new(0f, 1f);

        [SerializeField]
        private EaseExt ease = new(Ease.OutCubic);

        [NonSerialized] private bool isReported;

        public TweenSource() { }

        public TweenSource(ITransitionSource<T, V> from, ITransitionSource<T, V> to, Ease ease = Ease.OutCubic, float start = 0f, float end = 1f) {
            this.from = from;
            this.to = to;
            this.ease = new EaseExt(ease);
            range = new Vector2(start, end);
        }

        public ITransitionSource<T, V> From => from;

        public ITransitionSource<T, V> To => to;

        public bool TryEvaluate(float t, T target, out V value) {
            value = default;
            var interpolation = Operation<IInterpolation<V>>.Instance;
            if (interpolation == null || from == null || to == null) {
                if (!isReported) TransitionLog.Once(ref isReported, $"The Tween source requires IInterpolation<{typeof(V).Name}> and both child sources; its consuming modifier contributes identity.");
                return false;
            }

            if (!from.TryEvaluate(t, target, out var start) || !to.TryEvaluate(t, target, out var end)) return false;

            value = interpolation.Apply(start, end, ease.Evaluate(TransitionUtils.Remap(t, range.x, range.y)));
            return true;
        }
    }
}