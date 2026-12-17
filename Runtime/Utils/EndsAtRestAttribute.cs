using System;

namespace RiseOn.Transition {
    /// <summary>
    /// Marks an ease that must evaluate to one at its end to approach rest continuously.<br/>
    /// The Inspector warns when it ends elsewhere; built-in modifiers still remove their contribution at t = 1.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    internal sealed class EndsAtRestAttribute : Attribute { }
}