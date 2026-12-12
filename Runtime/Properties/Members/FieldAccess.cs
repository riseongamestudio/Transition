using System.Reflection;

namespace RiseOn.Transitions {
    /// <summary>Cached field access that keeps no reference to its holder.</summary>
    internal sealed class FieldAccess<T> : IMemberAccess<T> {
        private readonly FieldInfo field;
        public FieldAccess(FieldInfo field) { this.field = field; }
        public T Get(object target) => (T)field.GetValue(target);
        public void Set(object target, T value) => field.SetValue(target, value);
    }
}