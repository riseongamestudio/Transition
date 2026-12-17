using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Rects, per x, y, width and height.
    /// </summary>
    public sealed class RectOperations : IAddition<Rect>, IMultiplication<Rect>, IInterpolation<Rect>, IAffine<Rect> {
        Rect IAddition<Rect>.Apply(Rect a, Rect b) {
            return new(a.x + b.x, a.y + b.y, a.width + b.width, a.height + b.height);
        }

        Rect IMultiplication<Rect>.Apply(Rect a, Rect b) {
            return new(a.x * b.x, a.y * b.y, a.width * b.width, a.height * b.height);
        }

        Rect IInterpolation<Rect>.Apply(Rect a, Rect b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return new(Mathf.LerpUnclamped(a.x, b.x, t), Mathf.LerpUnclamped(a.y, b.y, t), Mathf.LerpUnclamped(a.width, b.width, t), Mathf.LerpUnclamped(a.height, b.height, t));
        }

        int IAffine<Rect>.Channels => 4;

        double IAffine<Rect>.Read(Rect value, int channel) {
            return channel switch { 0 => value.x, 1 => value.y, 2 => value.width, _ => value.height };
        }

        Rect IAffine<Rect>.Offset(Rect value, int channel, double delta) {
            switch (channel) {
                case 0: value.x = (float)(value.x + delta); break;
                case 1: value.y = (float)(value.y + delta); break;
                case 2: value.width = (float)(value.width + delta); break;
                default: value.height = (float)(value.height + delta); break;
            }

            return value;
        }
    }
}