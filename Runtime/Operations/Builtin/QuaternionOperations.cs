using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// The pack's operations on Quaternions: multiplication composes rotations, interpolation is spherical; there is no addition.
    /// </summary>
    public sealed class QuaternionOperations : IMultiplication<Quaternion>, IInterpolation<Quaternion>, IRotation<Quaternion> {
        Quaternion IMultiplication<Quaternion>.Apply(Quaternion a, Quaternion b) {
            return a * b;
        }

        Quaternion IInterpolation<Quaternion>.Apply(Quaternion a, Quaternion b, float t) {
            if (t == 0f) return a;
            if (t == 1f) return b;

            return Quaternion.SlerpUnclamped(a, b, t);
        }

        Vector3 IRotation<Quaternion>.Log(Quaternion rotation) {
            rotation = rotation.normalized;
            var sign = rotation.w == 0f ? rotation.x != 0f ? rotation.x : rotation.y != 0f ? rotation.y : rotation.z : rotation.w;
            if (sign < 0f) rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);

            var vector = new Vector3(rotation.x, rotation.y, rotation.z);
            var length = vector.magnitude;
            return length < 1e-6f ? vector * 2f : vector * (2f * Mathf.Atan2(length, rotation.w) / length);
        }

        Quaternion IRotation<Quaternion>.Exp(Vector3 log) {
            var angle = log.magnitude;
            if (angle == 0f) return Quaternion.identity;

            var vector = log * (Mathf.Sin(angle / 2f) / angle);
            return new Quaternion(vector.x, vector.y, vector.z, Mathf.Cos(angle / 2f));
        }

        Quaternion IRotation<Quaternion>.Rotate(Quaternion value, Quaternion rotation) {
            return value * rotation;
        }
    }
}