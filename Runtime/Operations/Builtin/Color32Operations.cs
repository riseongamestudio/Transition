using System;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Color32s, per channel, clamped to 0-255.
    /// </summary>
    public sealed class Color32Operations : IAddition<Color32>, IMultiplication<Color32>, IInterpolation<Color32>, IAffine<Color32> {
        Color32 IAddition<Color32>.Apply(Color32 a, Color32 b) {
            return (Color)a + (Color)b;
        }

        Color32 IMultiplication<Color32>.Apply(Color32 a, Color32 b) {
            return (Color)a * (Color)b;
        }

        Color32 IInterpolation<Color32>.Apply(Color32 a, Color32 b, float t) {
            return new Color32(
                (byte)IntegerInterpolation.Apply(a.r, b.r, t, byte.MinValue, byte.MaxValue),
                (byte)IntegerInterpolation.Apply(a.g, b.g, t, byte.MinValue, byte.MaxValue),
                (byte)IntegerInterpolation.Apply(a.b, b.b, t, byte.MinValue, byte.MaxValue),
                (byte)IntegerInterpolation.Apply(a.a, b.a, t, byte.MinValue, byte.MaxValue));
        }

        int IAffine<Color32>.Channels => 4;

        double IAffine<Color32>.Read(Color32 value, int channel) {
            return (channel switch { 0 => value.r, 1 => value.g, 2 => value.b, _ => value.a }) / 255d;
        }

        Color32 IAffine<Color32>.Offset(Color32 value, int channel, double delta) {
            switch (channel) {
                case 0: value.r = OffsetByte(value.r, delta); break;
                case 1: value.g = OffsetByte(value.g, delta); break;
                case 2: value.b = OffsetByte(value.b, delta); break;
                default: value.a = OffsetByte(value.a, delta); break;
            }

            return value;

            static byte OffsetByte(byte value, double delta) {
                var rounded = Math.Round(value + delta * 255d, MidpointRounding.ToEven);
                return (byte)Math.Max(0d, Math.Min(rounded, 255d));
            }
        }
    }
}