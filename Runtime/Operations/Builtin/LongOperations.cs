using System;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Longs; interpolation rounds to the nearest.<br/>
    /// Mixing applies rounded, saturating offsets without converting the stored rest to double.
    /// </summary>
    public sealed class LongOperations : IAddition<long>, IMultiplication<long>, IInterpolation<long>, IAffine<long> {
        long IAddition<long>.Apply(long a, long b) {
            return a + b;
        }

        long IMultiplication<long>.Apply(long a, long b) {
            return a * b;
        }

        long IInterpolation<long>.Apply(long a, long b, float t) {
            return IntegerInterpolation.Apply(a, b, t);
        }

        int IAffine<long>.Channels => 1;

        double IAffine<long>.Read(long value, int channel) {
            return value;
        }

        long IAffine<long>.Offset(long value, int channel, double delta) {
            return IntegerInterpolation.Offset(value, delta);
        }
    }
}