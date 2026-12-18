namespace RiseOn.Transition {
    /// <summary>
    /// The independent channels of a value under the map x -> alpha * x + beta, up to four.<br/>
    /// Read and delta are doubles; Color and Color32 use normalized 0..1 units.<br/>
    /// The mix computes delta = (sign * A - 1) * Read(rest, c) + B directly and calls Offset, so a long rest beyond ±2^53 stays exact when a small delta is added.
    /// </summary>
    public interface IAffine<V> : IOperation {
        /// <summary>
        /// The number of independent channels, one to four, in the same order for Read and Offset.
        /// </summary>
        int Channels { get; }

        /// <summary>
        /// Reads channel <paramref name="channel"/> (from 0) of <paramref name="value"/> as a double for the mix.
        /// </summary>
        double Read(V value, int channel);

        /// <summary>
        /// Returns a copy of <paramref name="value"/> with channel <paramref name="channel"/> moved by <paramref name="delta"/>, keeping the other channels.<br/>
        /// Floats and doubles add delta; integers add delta rounded half to even and clamped to the type's range, keeping the original value exact.<br/>
        /// Color adds the normalized delta; Color32 adds delta * 255 to the byte, rounds half to even and clamps to 0..255.
        /// </summary>
        V Offset(V value, int channel, double delta);
    }
}