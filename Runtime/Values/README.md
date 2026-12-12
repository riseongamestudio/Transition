# Value axes

[Runtime guide](../README.md)

`ValueAxes` registers named float axes for struct values used by Axis modifiers and Axis/Vector sources. Built-in registrations cover vectors, integer vectors, Color and Rect.

Register other structs with `ValueAxes.Register<TStruct>` in runtime and Editor initialization. Supply axis names, a typed read delegate and a write delegate that returns a copy with one axis changed. Axis values use float precision; affine operation channels use double instead.
