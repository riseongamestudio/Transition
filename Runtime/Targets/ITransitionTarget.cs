using System;

namespace RiseOn.Transitions {
    /// <summary>
    /// One object of a <see cref="Transition"/> and the nodes written on it.<br/>
    /// The Inspector's target picker offers only the types every node keeps working on.<br/>
    /// Pack-owned type pickers confirm data loss before writing. Standard Odin and Unity actions use their normal Undo behavior; a foreign target is reported as a broken use with Fix target.
    /// </summary>
    public interface ITransitionTarget {
        string Label { get; }

        /// <summary>
        /// The type the nodes were set up for; the object may be of this type or derive from it.
        /// </summary>
        Type TargetType { get; }

        void Apply(float t, TransitionContext context);
    }
}