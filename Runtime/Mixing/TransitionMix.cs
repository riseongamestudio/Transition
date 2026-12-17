using System;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Builds relative changes for modifier authors, and applies their sum to a member's rest value.
    /// </summary>
    public static class TransitionMix {
        private const double MinimumFactor = 1e-6d;
        private const double SmallRate = 1e-6d;

        /// <summary>
        /// Builds the relative change <c>x -> alpha * x + beta</c> on each channel of <typeparamref name="V"/>, as defined by <see cref="IAffine{V}"/>.<br/>
        /// Factors become logs of their magnitudes, clamped to at least 0.000001, with negative signs kept as flips of the rest value.<br/>
        /// Adding the result to other affine velocities combines simultaneous effects around one rest value.<br/>
        /// Returns the identity and reports once per value type <typeparamref name="V"/> if no operation with one to four channels is registered.
        /// </summary>
        public static TransitionVelocity Affine<V>(V alpha, V beta) {
            var affine = GetAffine<V>();
            if (affine == null) return default;

            var factors = default(AffineChannels);
            var offsets = default(AffineChannels);
            for (var i = 0; i < affine.Channels; i++) {
                factors[i] = affine.Read(alpha, i);
                offsets[i] = affine.Read(beta, i);
            }

            return FromAffine(factors, offsets, affine.Channels);
        }

        // Keep parameters as doubles until the final write, including for integer value types.
        internal static TransitionVelocity FromAffine(AffineChannels alpha, AffineChannels beta, int channels) {
            var rate = default(AffineChannels);
            var shift = default(AffineChannels);
            var flips = default(AffineChannels);
            for (var i = 0; i < channels; i++) {
                var factor = alpha[i];
                var magnitude = Math.Max(Math.Abs(factor), MinimumFactor);
                var log = Math.Log(magnitude);
                rate[i] = log;
                shift[i] = Math.Abs(log) < SmallRate ? beta[i] : beta[i] * (log / (magnitude - 1d));
                flips[i] = factor < 0f ? 1f : 0f;
            }

            return new TransitionVelocity(rate, shift, flips);
        }

        /// <summary>
        /// Builds a relative rotation from the shortest axis times angle in radians, as defined by <see cref="IRotation{V}"/>.<br/>
        /// Adding the result to other rotation velocities combines their logs before applying the rotation after the rest value.<br/>
        /// Returns the identity and reports once per value type <typeparamref name="V"/> if no rotation operation is registered.
        /// </summary>
        public static TransitionVelocity Rotation<V>(V rotation) {
            var operation = Operation<IRotation<V>>.Instance;
            if (operation != null) return TransitionVelocity.FromRotation(operation.Log(rotation));

            if (!Reports<V>.rotation) TransitionLog.Once(ref Reports<V>.rotation, $"No IRotation<{typeof(V).Name}> is implemented; the rotation is skipped.");
            return default;
        }

        internal static IAffine<V> GetAffine<V>() {
            var operation = Operation<IAffine<V>>.Instance;
            if (operation == null || operation.Channels < 1 || operation.Channels > 4) {
                if (!Reports<V>.affine) TransitionLog.Once(ref Reports<V>.affine, $"No IAffine<{typeof(V).Name}> with one to four channels is implemented; the change is skipped.");
                return null;
            }

            return operation;
        }

        internal static V Apply<V>(V rest, TransitionVelocity sum) {
            var rotation = Operation<IRotation<V>>.Instance;
            if (rotation != null) return rotation.Rotate(rest, rotation.Exp(new Vector3((float)sum.shift.x, (float)sum.shift.y, (float)sum.shift.z)));

            var affine = GetAffine<V>();
            if (affine == null) return rest;

            var value = rest;
            for (var i = 0; i < affine.Channels; i++) {
                var rate = sum.rate[i];
                var factor = Math.Exp(rate);
                var offset = Math.Abs(rate) < SmallRate ? sum.shift[i] * (1d + rate / 2d) : sum.shift[i] * ((factor - 1d) / rate);
                var sign = sum.flips[i] == 0f ? 1d : -1d;
                var x0 = affine.Read(rest, i);
                var delta = (sign * factor - 1d) * x0 + offset;
                value = affine.Offset(value, i, delta);
            }

            return value;
        }

        internal static TransitionVelocity ScaleRotation(TransitionVelocity velocity, float factor) {
            return velocity.ScaleRotation(factor);
        }

        private static class Reports<V> {
            internal static bool affine;
            internal static bool rotation;
        }
    }
}