namespace RiseOn.Transition {
    /// <summary>
    /// Carries the root that owns the contributions of one apply through its targets and branches.<br/>
    /// Nodes pass it unchanged to their children so a lifetime link releases only that root's contributions.<br/>
    /// The root creates it; custom nodes receive it through their Apply method.
    /// </summary>
    public readonly struct TransitionContext {
        internal object Owner { get; }

        internal object Scope { get; }
        internal long Generation { get; }

        internal TransitionContext(object owner, object scope = null, long generation = 0) {
            Owner = owner;
            Scope = scope;
            Generation = generation;
        }
    }
}