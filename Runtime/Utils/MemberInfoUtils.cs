using System;
using System.Reflection;

namespace RiseOn.Transitions {
    internal static class MemberInfoUtils {
        public static Type ValueType(this MemberInfo member) => member is FieldInfo field ? field.FieldType : ((PropertyInfo)member).PropertyType;
        public static object GetValue(this MemberInfo member, object target) => member is FieldInfo field ? field.GetValue(target) : ((PropertyInfo)member).GetValue(target);
        public static void SetValue(this MemberInfo member, object target, object value) {
            if (member is FieldInfo field) field.SetValue(target, value);
            else ((PropertyInfo)member).SetValue(target, value);
        }
    }
}