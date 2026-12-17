using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Floats.
    /// </summary>
    public sealed class FloatOperations : IAddition<float>, IMultiplication<float>, IInterpolation<float>, IAffine<float> {
        float IAddition<float>.Apply(float a, float b) {
            return a + b;
        }

        float IMultiplication<float>.Apply(float a, float b) {
            return a * b;
        }

        float IInterpolation<float>.Apply(float a, float b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return Mathf.LerpUnclamped(a, b, t);
        }

        int IAffine<float>.Channels => 1;

        double IAffine<float>.Read(float value, int channel) {
            return value;
        }

        float IAffine<float>.Offset(float value, int channel, double delta) {
            return (float)(value + delta);
        }
    }
}