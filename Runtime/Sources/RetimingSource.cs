using System;
using LitMotion;
using RiseOn.Core.LitMotion;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Runs another source on its own clock: the part <see cref="range"/> of the clock stretched over 0 to 1, then repeated, mirrored (there and back), eased and reversed, in that order.
    /// </summary>
    [Serializable, TypeRegistryItem("Retiming", "Combine")]
    public sealed class RetimingSource<T, V> : ITransitionSource<T, V> where T : class {
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        private ITransitionSource<T, V> source;

        [SerializeField, MinMaxSlider(0f, 1f, true)]
        private Vector2 range = new(0f, 1f);

        [SerializeField, MinValue(1)]
        private int repeat = 1;

        [SerializeField]
        private bool mirror;

        [SerializeField]
        private EaseExt ease = new(Ease.Linear);

        [SerializeField]
        private bool reverse;

        [NonSerialized] private bool isReported;

        public RetimingSource() { }

        public RetimingSource(ITransitionSource<T, V> source) {
            this.source = source;
        }

        public bool TryEvaluate(float t, T target, out V value) {
            value = default;
            if (source == null) {
                if (!isReported) TransitionLog.Once(ref isReported, "The Retiming source has no child source; its consuming modifier contributes identity.");
                return false;
            }

            var local = TransitionUtils.Remap(t, range.x, range.y);
            if (repeat > 1) local = TransitionUtils.Repeat(local, repeat);
            if (mirror) local = TransitionUtils.Mirror(local);
            local = ease.Evaluate(local);
            if (reverse) local = 1f - local;

            return source.TryEvaluate(local, target, out value);
        }
    }
}