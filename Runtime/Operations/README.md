# Operations

[Runtime guide](../README.md)

Operation contracts separate value arithmetic from sources and modifiers. `Operation<TOperation>.Instance` resolves the selected implementation, or null when none is available. Implement the desired contract with a parameterless constructor; the generator registers implementations. An implementation in an assembly referencing another implementation's assembly takes precedence.

`IInterpolation<V>` interpolates values. `IAffine<V>` exposes up to four double channels through `Read` and `Offset`; modifiers mix a delta onto the original rest value. Integer offsets round half to even and clamp to the type's range. Color and Color32 use normalized channels; Color32 converts the delta to byte units before rounding and clamping. `IRotation<V>` supplies rotation operations.

[Value axes](../Values/README.md) are a separate float-based interface used by Axis/Vector sources and Axis modifiers.
