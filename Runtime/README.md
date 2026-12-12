# Transitions Runtime

The Runtime assembly contains transition sources, targets, branches, nodes, modifiers, rest values and run lifetime handling. `Apply(t)` evaluates the current run at a caller-owned progress value. Linker preservation and dependency discovery cover every stored source so runtime source switching remains safe.
