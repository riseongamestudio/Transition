using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using LitMotion;
using NUnit.Framework;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class MemberEscapeTests {
        [SetUp] public void SetUp() => TransitionMixer.Clear();
        [TearDown] public void TearDown() => TransitionMixer.Clear();

        [TestCase("Rate%25Value", "Rate%Value", false)]
        [TestCase("Rate%25Value", "Rate%Value", true)]
        [TestCase("Rate%2EValue", "Rate.Value", false)]
        [TestCase("Rate%2EValue", "Rate.Value", true)]
        [TestCase("Rate%2FValue", "Rate/Value", false)]
        [TestCase("Rate%2FValue", "Rate/Value", true)]
        public void EveryNameHasOneEncodedIdAndWritesOnlyItsOwnObject(string literal, string decoded, bool qualified) {
            var type = EmitProperties(literal, decoded);
            var selected = type.GetProperty(literal);
            var other = type.GetProperty(decoded);
            var encoded = literal.Replace("%", "%25").Replace("/", "%2F").Replace(".", "%2E");
            var id = (qualified ? type.Name + "/" : string.Empty) + encoded;
            Assert.That(MemberAccess.GetId(type, selected), Is.EqualTo(encoded));
            Assert.That(MemberAccess.GetPathId(type, new[] { selected }), Is.EqualTo(encoded));
            Assert.That(MemberAccess.Find(type, id), Is.EqualTo(selected));
            Assert.That(MemberAccess.FindReadable(type, id), Is.EqualTo(selected));
            Assert.That(MemberAccess.FindPath(type, id), Is.EqualTo(new[] { selected }));

            var root = Activator.CreateInstance(type);
            var written = (MemberPathLeaf)selected.GetValue(root);
            var untouched = (MemberPathLeaf)other.GetValue(root);
            Assert.That(written, Is.Not.SameAs(untouched));
            object node = null;
            Assert.That(Editor.NodeUtils.TryAddSelection(type, new[] { selected }, true, factory => node = factory(), Assert.Fail), Is.True);
            var branch = (IUntypedNodes)(qualified ? Activator.CreateInstance(typeof(TransitionBranch<,>).MakeGenericType(type, typeof(MemberPathLeaf)), id) : node);
            Assert.That(branch.TryAdd(new TransitionProperty<MemberPathLeaf, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear))), Is.True);
            var transition = Activator.CreateInstance(typeof(TransitionUnboundTarget<>).MakeGenericType(type));
            Assert.That(((IUntypedNodes)transition).TryAdd(branch), Is.True);
            foreach (var t in new[] { 0f, .5f, 1f }) {
                transition.GetType().GetMethod(nameof(TransitionUnboundTarget<object>.Apply)).Invoke(transition, new object[] { root, t });
                Assert.That(written.Value, Is.EqualTo(10 + 4 * (1 - t)));
                Assert.That(untouched.Value, Is.EqualTo(10));
                TestContext.WriteLine($"ENCODED_MEMBER {id} t={t}: selected={written.Value}, untouched={untouched.Value}");
            }

            // A direct property node also uses the raw reader, independently of branch traversal.
            object propertyNode = null;
            Assert.That(Editor.NodeUtils.TryAddSelection(type, new[] { selected }, false, factory => propertyNode = factory(), Assert.Fail), Is.True);
            Assert.That(propertyNode, Is.Not.Null);

        }

        [TestCase("Rate%Value", false)]
        [TestCase("Rate%Value", true)]
        [TestCase("Rate%2fValue", false)]
        [TestCase("Rate%2fValue", true)]
        [TestCase("Rate.Value", false)]
        [TestCase("Rate.Value", true)]
        public void NoncanonicalIdsNeverReachLiteralMetadataNames(string literal, bool qualified) {
            var type = EmitProperties(literal, "Other");
            var id = (qualified ? type.Name + "/" : string.Empty) + literal;
            Assert.That(MemberAccess.Find(type, id), Is.Null);
            Assert.That(MemberAccess.FindReadable(type, id), Is.Null);
            Assert.That(MemberAccess.FindReadable(type, MemberAccess.GetId(type, type.GetProperty(literal))), Is.EqualTo(type.GetProperty(literal)));
            Assert.That(MemberAccess.Declarations(type, id, false), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DecodingNeverPrefersAnUnusableLiteralName(bool qualified) {
            var type = EmitProperties("Rate%25Value", "Rate%Value", false);
            var id = qualified ? type.Name + "/Rate%25Value" : "Rate%25Value";
            Assert.That(MemberAccess.Find(type, id), Is.EqualTo(type.GetProperty("Rate%Value")));
            Assert.That(MemberAccess.FindReadable(type, id), Is.EqualTo(type.GetProperty("Rate%Value")));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EncodedChoiceAndPercentLiteralAreBothReachable(bool qualified) {
            var type = EmitProperties("Rate%2EValue", "Rate.Value");
            var literal = type.GetProperty("Rate%2EValue");
            var explicitMember = type.GetProperty("Rate.Value");
            var id = qualified ? type.Name + "/Rate%2EValue" : MemberAccess.GetId(type, explicitMember);
            Assert.That(MemberAccess.FindReadable(type, id), Is.EqualTo(explicitMember));
            var adds = 0;
            var rejects = 0;
            Assert.That(Editor.NodeUtils.TryAddSelection(type, new[] { explicitMember }, true, _ => adds++, _ => rejects++), Is.True);
            Assert.That(adds, Is.EqualTo(1));
            Assert.That(rejects, Is.Zero);
        }

        [TestCase("Rate%25Value", "Rate%Value", false)]
        [TestCase("Rate%25Value", "Rate%Value", true)]
        [TestCase("Rate%2EValue", "Rate.Value", false)]
        [TestCase("Rate%2EValue", "Rate.Value", true)]
        [TestCase("Rate%2FValue", "Rate/Value", false)]
        [TestCase("Rate%2FValue", "Rate/Value", true)]
        public void TypedLabelsAndPickerKeepLiteralSpelling(string literal, string decoded, bool qualified) {
            var type = EmitProperties(literal, decoded);
            var selected = type.GetProperty(literal);
            var id = (qualified ? type.Name + "/" : string.Empty) + MemberAccess.GetId(type, selected);
            Assert.That(MemberAccess.GetDisplayName(id, type), Does.Contain(literal));
            var choice = Editor.NodeUtils.ListChoices(type, false).Single(candidate => candidate.Value.Member == selected);
            Assert.That(choice.Path, Does.Contain(literal));
            Assert.That(choice.LabelSearch, Does.Contain(literal));
            Assert.That(choice.Tooltip, Does.Contain(literal));
            var other = type.GetProperty(decoded);
            var otherId = MemberAccess.GetId(type, other);
            if (MemberAccess.FindReadable(type, otherId) == other) Assert.That(MemberAccess.GetDisplayName(id, type), Is.Not.EqualTo(MemberAccess.GetDisplayName(otherId, type)));
            var path = id + ".Value";
            Assert.That(MemberAccess.GetDisplayName(path, type), Does.Contain(literal + ".Value"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TypedEncodedLabelsUseResolvedMemberName(bool qualified) {
            var type = EmitProperties("Contract.Value", "Other");
            var selected = type.GetProperty("Contract.Value");
            var id = (qualified ? type.Name + "/" : string.Empty) + MemberAccess.GetId(type, selected);
            Assert.That(id, Does.Contain("%2E"));
            Assert.That(MemberAccess.GetDisplayName(id, type), Does.Contain(selected.Name).And.Not.Contain("%2E"));
            Assert.That(Editor.NodeUtils.ListChoices(type, false).Single(candidate => candidate.Value.Member == selected).Path, Does.Contain(selected.Name).And.Not.Contain("%2E"));
        }

        [TestCase("Capacity", "Capacity")]
        [TestCase("List<Int32>/Capacity", "List<Int32>.Capacity")]
        [TestCase("System:Collections:Generic:List<System:Int32>/Capacity", "List<Int32>.Capacity")]
        public void ScalarLabelsKeepTheInputQualifier(string id, string expected) {
            Assert.That(MemberAccess.Find(typeof(System.Collections.Generic.List<int>), id), Is.Not.Null);
            Assert.That(MemberAccess.GetDisplayName(id, typeof(System.Collections.Generic.List<int>)), Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EncodedChoicesDescribeTheirOwnIdentityAndRoundTrip(bool qualified) {
            var type = EmitProperties("A%2EB", "A.B", asInterface: qualified);
            var all = Editor.NodeUtils.ListChoices(type, false).ToArray();
            Assert.That(all.Select(choice => choice.Path).Distinct().Count(), Is.EqualTo(all.Length));
            Assert.That(all.Select(choice => choice.LabelSearch).Distinct().Count(), Is.EqualTo(all.Length));
            Assert.That(all.Select(choice => choice.Tooltip).Distinct().Count(), Is.EqualTo(all.Length));
            var choices = all.Where(choice => !qualified || choice.Value.Member.DeclaringType.Name is "IHolder").ToArray();
            Assert.That(choices.Length, Is.EqualTo(2));
            Assert.That(choices.Select(choice => choice.Path).Distinct().Count(), Is.EqualTo(2));
            Assert.That(choices.Select(choice => choice.LabelSearch).Distinct().Count(), Is.EqualTo(2));
            Assert.That(choices.Select(choice => choice.Tooltip).Distinct().Count(), Is.EqualTo(2));
            foreach (var choice in choices) {
                var member = choice.Value.Member;
                var prefix = qualified ? "IHolder." : string.Empty;
                Assert.That(choice.Path, Is.EqualTo(prefix + member.Name));
                Assert.That(choice.LabelSearch, Is.EqualTo(member.DeclaringType.FullName + "." + member.Name));
                Assert.That(choice.Tooltip, Is.EqualTo(member.DeclaringType.FullName + "." + member.Name));
                Assert.That(choice.SecondaryLabel, Is.EqualTo("MemberPathLeaf"));
                Assert.That(choice.BadgeLabel, Is.Null);
                var id = MemberAccess.GetId(type, member);
                Assert.That(id.Contains("/"), Is.EqualTo(qualified));
                var reachable = true;
                Assert.That(choice.DisabledReason is null, Is.EqualTo(reachable));
                if (!reachable) Assert.That(choice.DisabledReason, Does.Contain(id));
                var nodes = Editor.MemberSearchWindow.BuildTree("Members", new[] { choice });
                Assert.That(nodes.Children.Single().DisabledReason, Is.EqualTo(choice.DisabledReason));
                var adds = 0;
                var rejects = 0;
                Assert.That(Editor.NodeUtils.TryAddSelection(type, new[] { member }, true, _ => adds++, _ => rejects++), Is.EqualTo(reachable));
                Assert.That(adds, Is.EqualTo(reachable ? 1 : 0));
                Assert.That(rejects, Is.EqualTo(reachable ? 0 : 1));
            }
        }

        private static Type EmitProperties(string literal, string decoded, bool writableLiteral = true, bool asInterface = false) {
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("MemberEscape_" + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule("main");
            if (asInterface) {
                var contracts = new Type[2];
                for (var i = 0; i < contracts.Length; i++) {
                    var contract = module.DefineType(i is 0 ? "IHolder" : "IOther", TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract);
                    foreach (var name in new[] { literal, decoded }) {
                        var property = contract.DefineProperty(name, PropertyAttributes.None, typeof(MemberPathLeaf), null);
                        var getter = contract.DefineMethod("get_" + name, MethodAttributes.Public | MethodAttributes.Abstract | MethodAttributes.Virtual | MethodAttributes.SpecialName, typeof(MemberPathLeaf), Type.EmptyTypes);
                        property.SetGetMethod(getter);
                    }

                    contracts[i] = contract.CreateType();
                }

                var pair = module.DefineType("IPair", TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract);
                foreach (var contract in contracts) pair.AddInterfaceImplementation(contract);
                return pair.CreateType();
            }

            var type = module.DefineType("MemberEscapeHolder", TypeAttributes.Public);
            var constructor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes).GetILGenerator();
            constructor.Emit(OpCodes.Ldarg_0);
            constructor.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes));
            foreach (var name in new[] { literal, decoded }) {
                var field = type.DefineField("storage" + Guid.NewGuid().ToString("N"), typeof(MemberPathLeaf), FieldAttributes.Private);
                constructor.Emit(OpCodes.Ldarg_0);
                constructor.Emit(OpCodes.Newobj, typeof(MemberPathLeaf).GetConstructor(Type.EmptyTypes));
                constructor.Emit(OpCodes.Stfld, field);
                var property = type.DefineProperty(name, PropertyAttributes.None, typeof(MemberPathLeaf), null);
                var getter = type.DefineMethod("get_" + name, MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig, typeof(MemberPathLeaf), Type.EmptyTypes);
                var il = getter.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ret);
                property.SetGetMethod(getter);
                if (name == literal && !writableLiteral) continue;

                var setter = type.DefineMethod("set_" + name, MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig, typeof(void), new[] { typeof(MemberPathLeaf) });
                il = setter.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Stfld, field);
                il.Emit(OpCodes.Ret);
                property.SetSetMethod(setter);
            }

            constructor.Emit(OpCodes.Ret);
            return type.CreateType();
        }
    }
}