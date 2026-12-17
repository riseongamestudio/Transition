using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Vector3s, multiplied per component.
    /// </summary>
    public sealed class Vector3Operations : IAddition<Vector3>, IMultiplication<Vector3>, IInterpolation<Vector3>, IAffine<Vector3> {
        Vector3 IAddition<Vector3>.Apply(Vector3 a, Vector3 b) {
            return a + b;
        }

        Vector3 IMultiplication<Vector3>.Apply(Vector3 a, Vector3 b) {
            return Vector3.Scale(a, b);
        }

        Vector3 IInterpolation<Vector3>.Apply(Vector3 a, Vector3 b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return Vector3.LerpUnclamped(a, b, t);
        }

        int IAffine<Vector3>.Channels => 3;

        double IAffine<Vector3>.Read(Vector3 value, int channel) {
            return value[channel];
        }

        Vector3 IAffine<Vector3>.Offset(Vector3 value, int channel, double delta) {
            value[channel] = (float)(value[channel] + delta);
            return value;
        }
    }
}