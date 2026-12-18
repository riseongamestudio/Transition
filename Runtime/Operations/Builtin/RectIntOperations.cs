using System;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on RectInts, per x, y, width and height; interpolation rounds to the nearest.
    /// </summary>
    public sealed class RectIntOperations : IAddition<RectInt>, IMultiplication<RectInt>, IInterpolation<RectInt>, IAffine<RectInt> {
        RectInt IAddition<RectInt>.Apply(RectInt a, RectInt b) {
            return new(a.x + b.x, a.y + b.y, a.width + b.width, a.height + b.height);
        }

        RectInt IMultiplication<RectInt>.Apply(RectInt a, RectInt b) {
            return new(a.x * b.x, a.y * b.y, a.width * b.width, a.height * b.height);
        }

        RectInt IInterpolation<RectInt>.Apply(RectInt a, RectInt b, float t) {
            return new((int)IntegerInterpolation.Apply(a.x, b.x, t, int.MinValue, int.MaxValue), (int)IntegerInterpolation.Apply(a.y, b.y, t, int.MinValue, int.MaxValue), (int)IntegerInterpolation.Apply(a.width, b.width, t, int.MinValue, int.MaxValue), (int)IntegerInterpolation.Apply(a.height, b.height, t, int.MinValue, int.MaxValue));
        }

        int IAffine<RectInt>.Channels => 4;

        double IAffine<RectInt>.Read(RectInt value, int channel) {
            return channel switch { 0 => value.x, 1 => value.y, 2 => value.width, _ => value.height };
        }

        RectInt IAffine<RectInt>.Offset(RectInt value, int channel, double delta) {
            switch (channel) {
                case 0: value.x = (int)IntegerInterpolation.Offset(value.x, delta, int.MinValue, int.MaxValue); break;
                case 1: value.y = (int)IntegerInterpolation.Offset(value.y, delta, int.MinValue, int.MaxValue); break;
                case 2: value.width = (int)IntegerInterpolation.Offset(value.width, delta, int.MinValue, int.MaxValue); break;
                default: value.height = (int)IntegerInterpolation.Offset(value.height, delta, int.MinValue, int.MaxValue); break;
            }

            return value;
        }
    }
}