using System;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Ints; interpolation rounds to the nearest.
    /// </summary>
    public sealed class IntOperations : IAddition<int>, IMultiplication<int>, IInterpolation<int>, IAffine<int> {
        int IAddition<int>.Apply(int a, int b) {
            return a + b;
        }

        int IMultiplication<int>.Apply(int a, int b) {
            return a * b;
        }

        int IInterpolation<int>.Apply(int a, int b, float t) {
            return (int)IntegerInterpolation.Apply(a, b, t, int.MinValue, int.MaxValue);
        }

        int IAffine<int>.Channels => 1;

        double IAffine<int>.Read(int value, int channel) {
            return value;
        }

        int IAffine<int>.Offset(int value, int channel, double delta) {
            return (int)IntegerInterpolation.Offset(value, delta, int.MinValue, int.MaxValue);
        }
    }
}