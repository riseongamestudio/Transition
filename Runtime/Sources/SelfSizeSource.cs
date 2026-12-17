using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The size of the target's own rect, measured live.
    /// </summary>
    [Serializable, TypeRegistryItem("Self Size", "Measure")]
    public sealed class SelfSizeSource : ITransitionSource<Component, Vector2> {
        [NonSerialized] private bool isReported;

        public bool TryEvaluate(float t, Component target, out Vector2 value) {
            value = default;
            if (target != null && target.transform is RectTransform rect) {
                value = rect.rect.size;
                return true;
            }

            if (!isReported) TransitionLog.Once(ref isReported, "The SelfSize source requires a target on a RectTransform; its consuming modifier contributes identity.");
            return false;
        }
    }
}