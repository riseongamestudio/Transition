using System;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Vector2Ints, multiplied per component; interpolation rounds to the nearest.
    /// </summary>
    public sealed class Vector2IntOperations : IAddition<Vector2Int>, IMultiplication<Vector2Int>, IInterpolation<Vector2Int>, IAffine<Vector2Int> {
        Vector2Int IAddition<Vector2Int>.Apply(Vector2Int a, Vector2Int b) {
            return a + b;
        }

        Vector2Int IMultiplication<Vector2Int>.Apply(Vector2Int a, Vector2Int b) {
            return Vector2Int.Scale(a, b);
        }

        Vector2Int IInterpolation<Vector2Int>.Apply(Vector2Int a, Vector2Int b, float t) {
            return new((int)IntegerInterpolation.Apply(a.x, b.x, t, int.MinValue, int.MaxValue), (int)IntegerInterpolation.Apply(a.y, b.y, t, int.MinValue, int.MaxValue));
        }

        int IAffine<Vector2Int>.Channels => 2;

        double IAffine<Vector2Int>.Read(Vector2Int value, int channel) {
            return value[channel];
        }

        Vector2Int IAffine<Vector2Int>.Offset(Vector2Int value, int channel, double delta) {
            value[channel] = (int)IntegerInterpolation.Offset(value[channel], delta, int.MinValue, int.MaxValue);
            return value;
        }
    }
}