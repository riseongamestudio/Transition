# Sources

[Runtime guide](../README.md)

Sources supply operands to modifiers or other sources. `ITransitionSource<in T,V>.TryEvaluate(float t, T target, out V value)` returns a value on success. On invalid configuration it reports the problem once and returns false; consumers must not use the out value after failure. A source must not write to its target.

Constant, Curve and Tween supply values; Sum, Product, Axis and Vector compose them. Tween needs `IInterpolation<V>` and both child sources. Outside its Range it holds interpolation at ease(0) and ease(1), which equal From and To only for those exact ease endpoints.

Retiming maps a range to local progress, then repeats, mirrors, eases and reverses in that order. Wrap a source tree in Retiming to change its clock. A modifier's Range changes its ease progress, while its source still receives the original progress.
