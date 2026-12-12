# Modifiers

[Runtime guide](../README.md)

Modifiers return a relative `TransitionVelocity`, not the final member value. Their contributions mix around the member's rest value. Addition, Multiplication and Blend use affine operations; Rotation uses rotation operations; Axis restricts a child modifier to a registered value axis.

Implement `ITransitionModifier<in T,V>.Evaluate(float t, T target)` as a pure function. Use a serializable type with a parameterless constructor for Inspector selection and declare the operations it needs with `RequiresOperation`. The pack skips modifier evaluation at t >= 1 and contributes identity. A failed source also makes its consuming modifier contribute identity.

Addition evaluates its source at the original progress and remaps only its ease through Range. An ease whose endpoint is invalid makes the modifier contribute identity until corrected.
