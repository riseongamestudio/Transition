using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Colors, per channel.
    /// </summary>
    public sealed class ColorOperations : IAddition<Color>, IMultiplication<Color>, IInterpolation<Color>, IAffine<Color> {
        Color IAddition<Color>.Apply(Color a, Color b) {
            return a + b;
        }

        Color IMultiplication<Color>.Apply(Color a, Color b) {
            return a * b;
        }

        Color IInterpolation<Color>.Apply(Color a, Color b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return Color.LerpUnclamped(a, b, t);
        }

        int IAffine<Color>.Channels => 4;

        double IAffine<Color>.Read(Color value, int channel) {
            return value[channel];
        }

        Color IAffine<Color>.Offset(Color value, int channel, double delta) {
            value[channel] = (float)(value[channel] + delta);
            return value;
        }
    }
}