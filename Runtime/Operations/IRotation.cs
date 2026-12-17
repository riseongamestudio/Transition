using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// Rotations whose effects mix by adding rotation logs, never per channel.
    /// </summary>
    public interface IRotation<V> : IOperation {
        /// <summary>
        /// Returns the shortest axis times angle in radians for <paramref name="rotation"/>, with zero for the identity.
        /// </summary>
        Vector3 Log(V rotation);

        /// <summary>
        /// Returns the rotation whose axis times angle in radians is <paramref name="log"/>, with the identity for zero.<br/>
        /// The log may be a sum of several relative rotations.
        /// </summary>
        V Exp(Vector3 log);

        /// <summary>
        /// Applies <paramref name="rotation"/> after <paramref name="value"/>, such as <c>value * rotation</c> for a quaternion.
        /// </summary>
        V Rotate(V value, V rotation);
    }
}