namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Doubles.
    /// </summary>
    public sealed class DoubleOperations : IAddition<double>, IMultiplication<double>, IInterpolation<double>, IAffine<double> {
        double IAddition<double>.Apply(double a, double b) {
            return a + b;
        }

        double IMultiplication<double>.Apply(double a, double b) {
            return a * b;
        }

        double IInterpolation<double>.Apply(double a, double b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return a + (b - a) * t;
        }

        int IAffine<double>.Channels => 1;

        double IAffine<double>.Read(double value, int channel) {
            return value;
        }

        double IAffine<double>.Offset(double value, int channel, double delta) {
            return value + delta;
        }
    }
}