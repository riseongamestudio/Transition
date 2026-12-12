using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

namespace RiseOn.Transitions {
    /// <summary>
    /// Finds public instance properties and marked instance fields or properties on the declared target type, and binds their access.<br/>
    /// A public or marked declaration in a derived class or interface hides the same name in its base types; unmarked non-public declarations do not.<br/>
    /// An override of only one accessor resolves to the property it overrides, and two interfaces declaring the name, neither hiding the other, reach neither.<br/>
    /// What a name alone does not reach, a cast does in C#; here it is named with the type declaring it, as <c>IA/Value</c>.
    /// </summary>
    internal static class MemberAccess {
        private const BindingFlags MemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>The separator of the members of a path, such as <c>Root.Group</c>.</summary>
        public const char PathSeparator = '.';

        /// <summary>The separator between the type declaring a property and its name, such as <c>IA/Value</c>.</summary>
        public const char DeclaringSeparator = '/';

        /// <summary>
        /// The reachable field or property of <paramref name="type"/> named <paramref name="id"/>, or null when not exactly one can be read and written.
        /// </summary>
        public static MemberInfo Find(Type type, string id) {
            return Find(type, id, IsWritable);
        }

        /// <summary>
        /// The property of <paramref name="type"/> named <paramref name="id"/> a branch can follow, or null when not exactly one can.
        /// </summary>
        public static MemberInfo FindReadable(Type type, string id) {
            return Find(type, id, IsReadable);
        }

        /// <summary>
        /// The properties a branch follows from <paramref name="type"/> along <paramref name="path"/>, one per member, or null when one is missing.
        /// </summary>
        public static MemberInfo[] FindPath(Type type, string path) {
            if (string.IsNullOrEmpty(path)) return null;

            var hops = new List<MemberInfo>();
            foreach (var id in path.Split(PathSeparator)) {
                var member = FindReadable(type, id);
                if (member is null) return null;

                hops.Add(member);
                type = member.ValueType();
            }

            return hops.ToArray();
        }

        /// <summary>
        /// How a node names <paramref name="property"/> on <paramref name="type"/>: its name when that alone reaches it, as in C#, or else with the type declaring it.<br/>
        /// Every member name escapes percent signs and separators within one path step.
        /// </summary>
        public static string GetId(Type type, MemberInfo property) {
            var reached = Find(type, EncodeName(property.Name), IsPlain);
            var name = EncodeName(property.Name);
            if (reached is not null && IsSameMember(reached, property)) return name;

            return $"{GetDeclaringName(property.DeclaringType)}{DeclaringSeparator}{name}";

            static bool IsSameMember(MemberInfo a, MemberInfo b) {
                return a == b || a is PropertyInfo pa && b is PropertyInfo pb && (IsSameMethod(pa.GetGetMethod(true), pb.GetGetMethod(true)) || IsSameMethod(pa.GetSetMethod(true), pb.GetSetMethod(true)));
            }

            static bool IsSameMethod(MethodInfo a, MethodInfo b) {
                return a is not null && b is not null && a.GetBaseDefinition() == b.GetBaseDefinition();
            }

        }

        /// <summary>
        /// A node's name as the Inspector shows it, written as C# writes a member of an interface: <c>IA.Value</c> for <c>IA/Value</c>, or <c>None</c> when no member or path is selected.
        /// </summary>
        public static string GetDisplayName(string id, Type type = null) {
            if (string.IsNullOrEmpty(id)) return "None";

            if (type is null) return Regex.Replace(DecodeName(id), @"(?:[\w]+:)+", string.Empty).Replace(DeclaringSeparator, '.');

            var names = GetMemberIds(type, id);
            for (var i = 0; i < names.Length; i++) {
                var memberId = names[i];
                var found = Find(type, memberId) ?? FindReadable(type, memberId);
                if (found is null) break;

                names[i] = GetDisplayName(found, type, memberId);
                type = found.ValueType();
            }

            return string.Join(PathSeparator.ToString(), names);
        }

        // The input segment controls qualification; the selected metadata controls the raw name.
        internal static string GetDisplayName(MemberInfo member, Type target, string id) {
            var shortName = Format(member, id, false);
            var matches = List(target).Concat(ListReadable(target)).Distinct();
            return matches.Count(candidate => Format(candidate, GetId(target, candidate), false) == shortName) is > 1 ? Format(member, id, true) : shortName;

            static string Format(MemberInfo member, string id, bool qualified) {
                var separator = id.IndexOf(DeclaringSeparator);
                if (separator is < 0) return member.Name;

                var declaring = id.Substring(0, separator);
                return (qualified ? declaring : Regex.Replace(declaring, @"(?:[\w]+:)+", string.Empty)).Replace(':', '.') + "." + member.Name;
            }
        }

        public static string GetFullName(string id, Type type = null) {
            if (type is null) return DecodeName(id).Replace(':', '.').Replace(DeclaringSeparator, '.');

            var names = GetMemberIds(type, id);
            for (var i = 0; i < names.Length; i++) {
                var found = Find(type, names[i]) ?? FindReadable(type, names[i]);
                names[i] = found is null ? GetFullName(names[i]) : $"{found.DeclaringType.FullName}.{found.Name}";
                if (found is null) break;

                type = found.ValueType();
            }

            return string.Join(PathSeparator.ToString(), names);
        }

        private static string[] GetMemberIds(Type type, string id) {
            var hops = FindPath(type, id);
            if (hops is null) return Find(type, id) is not null ? new[] { id } : id.Split(PathSeparator);

            var names = new string[hops.Length];
            for (var i = 0; i < hops.Length; i++) {
                names[i] = GetId(type, hops[i]);
                type = hops[i].ValueType();
            }

            return names;
        }

        /// <summary>
        /// How a branch names the properties <paramref name="hops"/> it follows from <paramref name="type"/>, such as <c>Root.Group</c>.
        /// </summary>
        public static string GetPathId(Type type, IEnumerable<MemberInfo> hops) {
            var ids = new List<string>();
            foreach (var hop in hops) {
                ids.Add(GetId(type, hop));
                type = hop.ValueType();
            }

            return string.Join(PathSeparator.ToString(), ids);
        }

        /// <summary>
        /// The method that runs when <paramref name="property"/> is written on an object of <paramref name="type"/>, one for an override and what it overrides, and for an interface's property and what implements it: two properties write the same member when they run the same method.
        /// </summary>
        public static MemberInfo FindWriter(Type type, MemberInfo property) {
            if (property is FieldInfo) return property;

            var setter = ((PropertyInfo)property).GetSetMethod(true);
            if (property.DeclaringType.IsInterface) {
                var map = type.GetInterfaceMap(property.DeclaringType);
                setter = map.TargetMethods[Array.IndexOf(map.InterfaceMethods, setter)];
            }

            return setter.GetBaseDefinition();
        }

        /// <summary>
        /// The access to <paramref name="property"/> on <paramref name="target"/>: delegates bound to a Unity object, delegates taking the object on each call for any other, holding nothing of it, so it can still be collected.
        /// </summary>
        public static IMemberAccess<V> Bind<T, V>(T target, MemberInfo property) where T : class {
            if (property is FieldInfo field) return new FieldAccess<V>(field);

            return target is UnityEngine.Object ? new PropertyAccess<V>(target, (PropertyInfo)property) : new OpenAccess<T, V>((PropertyInfo)property);
        }

        /// <summary>
        /// Reads a reference property without constructing generic types: a covariant delegate for Unity objects, cached reflection for other objects.
        /// </summary>
        public static Func<object, object> BindReadable(object target, MemberInfo property) {
            if (property is FieldInfo || target is not UnityEngine.Object) return property.GetValue;

            var getter = (Func<object>)Delegate.CreateDelegate(typeof(Func<object>), target, ((PropertyInfo)property).GetGetMethod(true));
            return _ => getter();
        }

        /// <summary>
        /// Every readable and writable public property or marked field or property of <paramref name="type"/>, one per name, or per interface declaring it.
        /// </summary>
        public static IEnumerable<MemberInfo> List(Type type) {
            return List(type, IsWritable);
        }

        /// <summary>
        /// Every reachable field or property a branch can read, one per name, or per interface declaring it: an object as value, not a string, an array or a delegate, which hold nothing to write.
        /// </summary>
        public static IEnumerable<MemberInfo> ListReadable(Type type) {
            return List(type, IsReadable);
        }

        /// <summary>
        /// How a node names the one property <paramref name="member"/> reads on its parameter, such as <c>group => group.alpha</c>, or <c>IA/Value</c> for <c>target => ((IA)target).Value</c> when <c>Value</c> alone does not reach that one.
        /// </summary>
        public static string GetName(LambdaExpression member) {
            var path = GetPath(member);
            if (path.IndexOf(PathSeparator) is < 0) return path;

            throw new ArgumentException($"Expected one property of the target, such as target => target.alpha, but got {member}; reach another object with a branch.", nameof(member));
        }

        /// <summary>
        /// How a branch names the properties <paramref name="path"/> reads from its parameter, such as <c>Root.Group</c> for <c>page => page.Root.Group</c>.
        /// </summary>
        public static string GetPath(LambdaExpression path) {
            var names = new List<string>();
            var body = Unwrap(path.Body);
            while (body is MemberExpression { Member: var property } access && (property is PropertyInfo || property is FieldInfo)) {
                body = Unwrap(access.Expression);
                names.Add(body is null ? property.Name : GetId(body.Type, property));
            }

            if (names.Count is 0 || body is not ParameterExpression) {
                throw new ArgumentException($"Expected properties of the target, such as target => target.alpha, but got {path}.", nameof(path));
            }

            names.Reverse();
            return string.Join(PathSeparator.ToString(), names);

            static Expression Unwrap(Expression expression) {
                return expression is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : expression;
            }
        }

        private static MemberInfo Find(Type type, string id, Func<MemberInfo, bool> isUsable) {
            if (string.IsNullOrEmpty(id)) return null;

            var separator = id.IndexOf(DeclaringSeparator);
            var encoded = id.Substring(separator + 1);
            if (!TryDecodeName(encoded, out var name)) return null;
            if (separator is >= 0) {
                var declaring = id.Substring(0, separator);
                var members = ListCastTypes(type)
                    .Where(candidate => GetDeclaringName(candidate) == declaring || GetDeclaringName(candidate, false) == declaring)
                    .SelectMany(candidate => candidate.GetMembers(MemberFlags).Where(IsExposed)).ToArray();
                var matches = members.Where(property => property.Name == name && isUsable(property))
                    .Take(2).ToArray();
                return matches.Length is 1 ? matches[0] : null;
            }

            if (type.IsInterface && List(type, IsPlain).Count(property => property.Name == name) is > 1) return null;

            return List(type, isUsable).FirstOrDefault(property => property.Name == name);

            // What a cast reaches from type: itself, its base classes, and its interfaces.
            static IEnumerable<Type> ListCastTypes(Type type) {
                for (var current = type; current is not null; current = current.BaseType) yield return current;
                foreach (var contract in type.GetInterfaces()) yield return contract;
            }
        }

        private static string EncodeName(string name) {
            return name.Replace("%", "%25").Replace("/", "%2F").Replace(".", "%2E");
        }

        private static bool TryDecodeName(string encoded, out string name) {
            name = DecodeName(encoded);
            return EncodeName(name) == encoded;
        }

        private static string DecodeName(string name) {
            return name.Replace("%2E", ".").Replace("%2F", "/").Replace("%25", "%");
        }

        // Colons keep namespace qualifiers separate from path separators.
        private static string GetDeclaringName(Type type, bool qualified = true) {
            if (type.IsGenericParameter) return type.Name;

            return Format(type, type.GetGenericArguments(), qualified);

            static string Format(Type type, Type[] arguments, bool qualified) {
                var declaring = type.DeclaringType;
                var inherited = declaring is null ? 0 : declaring.GetGenericArguments().Length;
                var prefix = !qualified ? string.Empty : declaring is not null ? Format(declaring, arguments, true) + "+" : string.IsNullOrEmpty(type.Namespace) ? string.Empty : type.Namespace.Replace('.', ':') + ":";
                var arity = type.Name.IndexOf('`');
                var name = arity is < 0 ? type.Name : type.Name.Substring(0, arity);
                var count = type.GetGenericArguments().Length - inherited;
                if (count is 0) return prefix + name;

                return $"{prefix}{name}<{string.Join(",", arguments.Skip(inherited).Take(count).Select(argument => GetDeclaringName(argument, qualified)))}>";
            }
        }

        private static IEnumerable<MemberInfo> List(Type type, Func<MemberInfo, bool> isUsable) {
            var declarations = ListTypes(type)
                .SelectMany(declaring => declaring.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(member => IsVisibleDeclaration(member))
                .ToArray();
            return declarations.Where(member => member is PropertyInfo || member is FieldInfo)
                .Where(property => IsExposed(property) && IsInstance(property) && isUsable(property))
                .Where(property => !declarations.Any(member => member.Name == property.Name
                    && member.DeclaringType != property.DeclaringType
                    && IsDeclaredDescendant(member.DeclaringType, property.DeclaringType)
                    && !IsUnusableOverride(member, isUsable)));

            static bool IsDeclaredDescendant(Type type, Type ancestor) {
                if (ancestor.IsInterface) return type.GetInterfaces().Contains(ancestor);

                for (var current = type.BaseType; current is not null; current = current.BaseType) {
                    if (current == ancestor) return true;
                }

                return false;
            }

            static IEnumerable<Type> ListTypes(Type type) {
                if (type.IsInterface) return type.GetInterfaces().Prepend(type);

                var types = new List<Type>();
                for (var declaring = type; declaring is not null; declaring = declaring.BaseType) types.Add(declaring);
                return types;
            }

            static bool IsUnusableOverride(MemberInfo member, Func<MemberInfo, bool> isUsable) {
                var property = member as PropertyInfo;
                if (property is null || isUsable(property)) return false;

                var accessor = property.GetGetMethod(true) ?? property.GetSetMethod(true);
                return accessor is not null && accessor.GetBaseDefinition().DeclaringType != accessor.DeclaringType;
            }

        }

        /// <summary>The declarations a serialized name relies on, including declarations that hide an unusable base member.</summary>
        internal static MemberInfo[] Declarations(Type type, string path, bool branch) {
            if (string.IsNullOrEmpty(path)) return Array.Empty<MemberInfo>();
            var result = new HashSet<MemberInfo>();
            foreach (var id in branch ? path.Split(PathSeparator) : new[] { path }) {
                var raw = id.Substring(id.IndexOf(DeclaringSeparator) + 1);
                if (!TryDecodeName(raw, out var decoded)) break;
                var types = type.IsInterface ? type.GetInterfaces().Prepend(type) : Bases(type);
                foreach (var declaring in types) {
                    foreach (var member in declaring.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)) {
                        if (member.Name == decoded && IsVisibleDeclaration(member)) result.Add(member);
                    }
                }
                var reached = branch ? FindReadable(type, id) : Find(type, id);
                if (reached is null) break;
                type = reached.ValueType();
            }
            return result.ToArray();

            static IEnumerable<Type> Bases(Type type) {
                for (var current = type; current is not null; current = current.BaseType) yield return current;
            }
        }

        private static bool IsVisibleDeclaration(MemberInfo member) {
            if (member is PropertyInfo) return IsExposed(member);
            if (member is FieldInfo field) return field.IsPublic || IsExposed(member);
            if (member is MethodBase method) return method.IsPublic;
            if (member is EventInfo eventInfo) return eventInfo.GetAddMethod() is not null || eventInfo.GetRemoveMethod() is not null;
            return member is Type type && type.IsNestedPublic;
        }

        internal static string Visibility(MemberInfo member) {
            if (member is FieldInfo field) return field.IsPublic ? null : field.IsAssembly ? "internal" : field.IsFamily ? "protected" : field.IsFamilyOrAssembly ? "protected internal" : field.IsFamilyAndAssembly ? "private protected" : "private";
            if (member.DeclaringType.IsInterface && !member.DeclaringType.IsVisible) return "internal";
            var access = ((PropertyInfo)member).GetAccessors(true);
            return access.Length is > 0 && access.All(method => method.IsPublic) ? null : access.Any(method => method.IsAssembly) ? "internal" : access.Any(method => method.IsFamily) ? "protected" : access.Any(method => method.IsFamilyOrAssembly) ? "protected internal" : access.Any(method => method.IsFamilyAndAssembly) ? "private protected" : "private";
        }

        private static bool IsExposed(MemberInfo member) {
            return member.IsDefined(typeof(TransitionMemberAttribute), false) || member is PropertyInfo property && property.GetAccessors().Length is > 0;
        }

        private static bool IsInstance(MemberInfo member) {
            return member is FieldInfo field ? !field.IsStatic : ((PropertyInfo)member).GetAccessors(true).All(method => !method.IsStatic);
        }

        private static bool IsWritable(MemberInfo member) {
            if (!IsPlain(member) || !IsExposed(member) || !IsInstance(member)) return false;
            if (member is FieldInfo field) return !field.IsInitOnly && !field.IsLiteral;
            var property = (PropertyInfo)member;
            var marked = property.IsDefined(typeof(TransitionMemberAttribute), false);
            return property.GetGetMethod(marked) is not null && property.GetSetMethod(marked) is not null;
        }

        private static bool IsReadable(MemberInfo member) {
            if (!IsPlain(member) || !IsExposed(member) || !IsInstance(member)) return false;
            if (member is PropertyInfo property && property.GetGetMethod(property.IsDefined(typeof(TransitionMemberAttribute), false)) is null) return false;
            var type = member.ValueType();
            return !type.IsValueType && !type.IsPointer && !type.IsArray && type != typeof(string) && !typeof(Delegate).IsAssignableFrom(type);
        }

        private static bool IsPlain(MemberInfo member) {
            return IsExposed(member) && !member.ValueType().IsByRef && (member is not PropertyInfo property || property.GetIndexParameters().Length is 0) && !member.IsDefined(typeof(ObsoleteAttribute), true);
        }
    }
}