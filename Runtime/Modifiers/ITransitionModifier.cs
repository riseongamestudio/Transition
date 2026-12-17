namespace RiseOn.Transition {
    /// <summary>
    /// The relative change at a point on the clock, mixed with every other effect on the member.<br/>
    /// It must be a pure function of its arguments and write nothing.<br/>
    /// At t >= 1, the pack skips evaluation and treats the contribution as identity.
    /// </summary>
    /// <typeparam name="T">What it reads off the target; declare the widest type that still works, <see cref="object"/> when it reads nothing.</typeparam>
    [TransitionBlock]
    public interface ITransitionModifier<in T, V> {
        TransitionVelocity Evaluate(float t, T target);
    }
}