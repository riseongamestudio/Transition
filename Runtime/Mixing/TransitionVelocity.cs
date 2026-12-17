using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// A relative change in the member's mix, with up to four affine channels or one rotation log.<br/>
    /// Describes the effect at the current progress, independent of elapsed time.<br/>
    /// The default value is the identity; adding velocities combines simultaneous effects on the same member.
    /// </summary>
    public readonly struct TransitionVelocity {
        internal readonly AffineChannels rate;
        internal readonly AffineChannels shift;
        internal readonly AffineChannels flips;

        internal TransitionVelocity(AffineChannels rate, AffineChannels shift, AffineChannels flips) {
            this.rate = rate;
            this.shift = shift;
            this.flips = flips;
        }

        /// <summary>
        /// Whether this is the identity, with no relative change to the rest value.
        /// </summary>
        public bool IsZero => rate.IsZero && shift.IsZero && flips.IsZero;

        /// <summary>
        /// Combines simultaneous effects on the same member by adding their logs and shifts, with two sign flips canceling each other.<br/>
        /// Both values must describe the same kind of effect, affine or rotation, with the same channel layout.
        /// </summary>
        public static TransitionVelocity operator +(TransitionVelocity a, TransitionVelocity b) {
            var flips = default(AffineChannels);
            for (var i = 0; i < 4; i++) flips[i] = a.flips[i] == b.flips[i] ? 0f : 1f;
            return new TransitionVelocity(a.rate + b.rate, a.shift + b.shift, flips);
        }

        internal static TransitionVelocity FromRotation(Vector3 log) {
            return new TransitionVelocity(default, new AffineChannels(log.x, log.y, log.z, 0f), default);
        }

        internal TransitionVelocity ScaleRotation(float factor) {
            return new TransitionVelocity(default, shift * factor, default);
        }

        internal TransitionVelocity OnAxis(int channel) {
            var rate = default(AffineChannels);
            var shift = default(AffineChannels);
            var flips = default(AffineChannels);
            rate[channel] = this.rate.x;
            shift[channel] = this.shift.x;
            flips[channel] = this.flips.x;
            return new TransitionVelocity(rate, shift, flips);
        }
    }

    // Four double channels, stored inline to keep every mix allocation-free.
    internal struct AffineChannels {
        internal double x;
        internal double y;
        internal double z;
        internal double w;

        internal AffineChannels(double x, double y, double z, double w) {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        internal bool IsZero => x == 0d && y == 0d && z == 0d && w == 0d;

        internal double this[int channel] {
            get => channel switch { 0 => x, 1 => y, 2 => z, _ => w };
            set {
                switch (channel) {
                    case 0: x = value; break;
                    case 1: y = value; break;
                    case 2: z = value; break;
                    default: w = value; break;
                }
            }
        }

        public static AffineChannels operator +(AffineChannels a, AffineChannels b) {
            return new AffineChannels(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
        }

        public static AffineChannels operator *(AffineChannels value, double factor) {
            return new AffineChannels(value.x * factor, value.y * factor, value.z * factor, value.w * factor);
        }
    }
}