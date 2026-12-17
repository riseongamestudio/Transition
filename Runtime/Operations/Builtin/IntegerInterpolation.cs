using System;

namespace RiseOn.Transition {
    internal static class IntegerInterpolation {
        internal static long Apply(long from, long to, float t, long minimum = long.MinValue, long maximum = long.MaxValue) {
            if (from == to || t == 0f) return from;
            if (t == 1f) return to;
            if (float.IsNaN(t)) return from;

            try {
                var value = Math.Round((decimal)from + ((decimal)to - (decimal)from) * (decimal)(double)t, MidpointRounding.ToEven);
                return value <= minimum ? minimum : value >= maximum ? maximum : (long)value;
            } catch (OverflowException) {
                return (to > from) == (t > 0f) ? maximum : minimum;
            }
        }

        internal static long Offset(long value, double delta, long minimum = long.MinValue, long maximum = long.MaxValue) {
            if (double.IsNaN(delta)) return value;

            var rounded = Math.Round(delta, MidpointRounding.ToEven);
            if (rounded >= 18446744073709551616d) return maximum;
            if (rounded <= -18446744073709551616d) return minimum;

            // Split the integral double before converting, keeping all its bits and the original rest.
            var offset = (decimal)(long)(rounded / 2d) * 2m + (decimal)(rounded % 2d);
            var result = (decimal)value + offset;
            return result <= minimum ? minimum : result >= maximum ? maximum : (long)result;
        }
    }
}