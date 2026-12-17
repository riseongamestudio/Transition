using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Vector4s, multiplied per component.
    /// </summary>
    public sealed class Vector4Operations : IAddition<Vector4>, IMultiplication<Vector4>, IInterpolation<Vector4>, IAffine<Vector4> {
        Vector4 IAddition<Vector4>.Apply(Vector4 a, Vector4 b) {
            return a + b;
        }

        Vector4 IMultiplication<Vector4>.Apply(Vector4 a, Vector4 b) {
            return Vector4.Scale(a, b);
        }

        Vector4 IInterpolation<Vector4>.Apply(Vector4 a, Vector4 b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return Vector4.LerpUnclamped(a, b, t);
        }

        int IAffine<Vector4>.Channels => 4;

        double IAffine<Vector4>.Read(Vector4 value, int channel) {
            return value[channel];
        }

        Vector4 IAffine<Vector4>.Offset(Vector4 value, int channel, double delta) {
            value[channel] = (float)(value[channel] + delta);
            return value;
        }
    }
}