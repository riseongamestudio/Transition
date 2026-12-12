using System;

namespace RiseOn.Transitions {
    /// <summary>Makes an instance field or property reachable by transitions through its declared target type.<br/>
    /// Put it on an interface property to reach explicit implementations through that interface.</summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
    public sealed class TransitionMemberAttribute : Attribute { }
}