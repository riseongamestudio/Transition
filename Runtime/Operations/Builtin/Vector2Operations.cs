using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Vector2s, multiplied per component.
    /// </summary>
    public sealed class Vector2Operations : IAddition<Vector2>, IMultiplication<Vector2>, IInterpolation<Vector2>, IAffine<Vector2> {
        Vector2 IAddition<Vector2>.Apply(Vector2 a, Vector2 b) {
            return a + b;
        }

        Vector2 IMultiplication<Vector2>.Apply(Vector2 a, Vector2 b) {
            return Vector2.Scale(a, b);
        }

        Vector2 IInterpolation<Vector2>.Apply(Vector2 a, Vector2 b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return Vector2.LerpUnclamped(a, b, t);
        }

        int IAffine<Vector2>.Channels => 2;

        double IAffine<Vector2>.Read(Vector2 value, int channel) {
            return value[channel];
        }

        Vector2 IAffine<Vector2>.Offset(Vector2 value, int channel, double delta) {
            value[channel] = (float)(value[channel] + delta);
            return value;
        }
    }
}