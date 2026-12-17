namespace RiseOn.Transition {
    /// <summary>
    /// What the Editor reaches on a branch without knowing its types: the object it reaches for the preview.
    /// </summary>
    internal interface IUntypedBranch : IUntypedNodes {
        string Path { get; }

        /// <summary>
        /// The object the path reaches from <paramref name="target"/> now, read through reflection, so it leaves nothing behind for the transitions running; null when it reaches nothing.
        /// </summary>
        object Reach(object target);
    }
}