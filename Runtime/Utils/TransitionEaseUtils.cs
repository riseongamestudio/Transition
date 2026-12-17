using LitMotion;
using RiseOn.Core.LitMotion;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Creates an ease with a curve from hidden to rest, ready if the ease is changed to a custom curve.
    /// </summary>
    internal static class TransitionEaseUtils {
        public static EaseExt Create(Ease ease) {
            return new EaseExt(ease, AnimationCurve.EaseInOut(0f, 0f, 1f, 1f));
        }
    }
}