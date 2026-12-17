using System;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Vector3Ints, multiplied per component; interpolation rounds to the nearest.
    /// </summary>
    public sealed class Vector3IntOperations : IAddition<Vector3Int>, IMultiplication<Vector3Int>, IInterpolation<Vector3Int>, IAffine<Vector3Int> {
        Vector3Int IAddition<Vector3Int>.Apply(Vector3Int a, Vector3Int b) {
            return a + b;
        }

        Vector3Int IMultiplication<Vector3Int>.Apply(Vector3Int a, Vector3Int b) {
            return Vector3Int.Scale(a, b);
        }

        Vector3Int IInterpolation<Vector3Int>.Apply(Vector3Int a, Vector3Int b, float t) {
            return new((int)IntegerInterpolation.Apply(a.x, b.x, t, int.MinValue, int.MaxValue), (int)IntegerInterpolation.Apply(a.y, b.y, t, int.MinValue, int.MaxValue), (int)IntegerInterpolation.Apply(a.z, b.z, t, int.MinValue, int.MaxValue));
        }

        int IAffine<Vector3Int>.Channels => 3;

        double IAffine<Vector3Int>.Read(Vector3Int value, int channel) {
            return value[channel];
        }

        Vector3Int IAffine<Vector3Int>.Offset(Vector3Int value, int channel, double delta) {
            value[channel] = (int)IntegerInterpolation.Offset(value[channel], delta, int.MinValue, int.MaxValue);
            return value;
        }
    }
}