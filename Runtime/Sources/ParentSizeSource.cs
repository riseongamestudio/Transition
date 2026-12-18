using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The size of the rect of the target's parent, measured live.
    /// </summary>
    [Serializable, TypeRegistryItem("Parent Size", "Measure")]
    public sealed class ParentSizeSource : ITransitionSource<Component, Vector2> {
        [NonSerialized] private bool isReported;

        public bool TryEvaluate(float t, Component target, out Vector2 value) {
            value = default;
            if (target != null && target.transform.parent is RectTransform parent) {
                value = parent.rect.size;
                return true;
            }

            if (!isReported) TransitionLog.Once(ref isReported, "The ParentSize source requires a RectTransform parent; its consuming modifier contributes identity.");
            return false;
        }
    }
}