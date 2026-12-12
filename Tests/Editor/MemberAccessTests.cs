using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class MemberAccessTests {
        [TestCase(null)]
        [TestCase("")]
        public void UnsetDisplayNameMatchesTheInspectorLabel(string id) {
            Assert.That(MemberAccess.GetDisplayName(id), Is.EqualTo("None"));
            Assert.That(MemberAccess.GetDisplayName(id, typeof(Holder)), Is.EqualTo("None"));
        }

        private class BaseModel {
            public double Value { get; set; }
            public double value { get; set; }
        }

        private sealed class HiddenByStaticProperty : BaseModel {
            public new static double Value { get; set; }
        }

        private sealed class HiddenByPrivateField : BaseModel {
            // Only its presence matters: it hides the base member that MemberAccess must still find.
#pragma warning disable CS0414
            private new double value = 3d;
#pragma warning restore CS0414
        }

        private sealed class HiddenByPrivateMethod : BaseModel {
            private new double Value() { return 3d; }
        }

        private interface IMethodValue : First.IValue {
            new float Value();
        }

        private sealed class HiddenByField : BaseModel {
            public new double Value = 3d;
        }

        private sealed class HiddenByMethod : BaseModel {
            public new double Value() { return 3d; }
        }

        private sealed class HiddenByType : BaseModel {
            public new sealed class Value { }
        }

        private class VirtualBase {
            public virtual double Value { get; set; }
        }

        private sealed class GetterOverride : VirtualBase {
            public override double Value { get { return base.Value; } }
        }

        private sealed class FullOverride : VirtualBase {
            public override double Value { get; set; }
        }

        private sealed class Holder {
            public ICombined Child { get; set; }
        }

        private interface ICombined : First.IValue, Second.IValue { }

        private interface IOut<out T> {
            T Child { get; }
        }

        private interface ICovariantCombined : IOut<BaseModel>, IOut<HiddenByField> { }

        private interface IDeclaredOut : IOut<BaseModel> {
            new HiddenByField Child { get; }
        }

        private interface IIndirectOut : IDeclaredOut { }

        private sealed class Container<T> {
            public interface IValue {
                double Value { get; set; }
            }

            public interface IValue<U> {
                double Value { get; set; }
            }
        }

        private interface INestedCombined : Container<int>.IValue, Container<string>.IValue { }

        private interface INestedGenericCombined : Container<int>.IValue<float>, Container<string>.IValue<float>, Container<int>.IValue<double> { }

        [TestCase(typeof(INestedCombined), typeof(Container<int>.IValue), "Container<System:Int32>+IValue")]
        [TestCase(typeof(INestedCombined), typeof(Container<string>.IValue), "Container<System:String>+IValue")]
        [TestCase(typeof(INestedGenericCombined), typeof(Container<int>.IValue<float>), "Container<System:Int32>+IValue<System:Single>")]
        [TestCase(typeof(INestedGenericCombined), typeof(Container<string>.IValue<float>), "Container<System:String>+IValue<System:Single>")]
        [TestCase(typeof(INestedGenericCombined), typeof(Container<int>.IValue<double>), "Container<System:Int32>+IValue<System:Double>")]
        public void NestedGenericQualifiersKeepEachLevelsArguments(System.Type combined, System.Type declaring, string qualifier) {
            var property = declaring.GetProperty(nameof(Container<int>.IValue.Value));
            var id = MemberAccess.GetId(combined, property);
            var prefix = typeof(MemberAccessTests).FullName.Replace('.', ':') + "+";
            Assert.That(id, Is.EqualTo(prefix + qualifier + MemberAccess.DeclaringSeparator + property.Name));
            Assert.That(MemberAccess.Find(combined, id), Is.EqualTo(property));
            Assert.That(MemberAccess.List(combined).Select(member => MemberAccess.GetId(combined, member)).Distinct().Count(), Is.EqualTo(combined.GetInterfaces().Length));
        }

        [Test]
        public void OpenNestedGenericQualifiersUseParameterNames() {
            var declaring = typeof(Container<>.IValue<>);
            var property = declaring.GetProperty(nameof(Container<int>.IValue.Value));
            var id = MemberAccess.GetId(typeof(INestedCombined), property);
            Assert.That(id, Does.EndWith("+Container<T>+IValue<U>/" + property.Name));
            Assert.That(MemberAccess.Find(declaring, id), Is.EqualTo(property));
        }

        private sealed class RefHolder {
            private BaseModel child = new BaseModel();

            public ref BaseModel Child { get { return ref child; } }
            public ref readonly BaseModel ReadOnlyChild { get { return ref child; } }
        }

        [TestCase(nameof(RefHolder.Child))]
        [TestCase(nameof(RefHolder.ReadOnlyChild))]
        public void ByRefPropertiesAreExcludedWithoutThrowing(string name) {
            var type = typeof(RefHolder);
            var property = type.GetProperty(name);
            Assert.That(property.PropertyType.IsByRef, Is.True);
            Assert.That(MemberAccess.ListReadable(type).ToArray(), Is.Empty);
            Assert.That(MemberAccess.List(type).ToArray(), Is.Empty);
            Assert.That(Editor.TargetTypeUtils.ListMembers(type).ToArray(), Is.Empty);
            Assert.That(MemberAccess.FindReadable(type, name), Is.Null);
            Assert.That(MemberAccess.Find(type, name), Is.Null);
            var qualified = MemberAccess.GetId(type, property);
            Assert.That(MemberAccess.FindReadable(type, qualified), Is.Null);
            Assert.That(MemberAccess.Find(type, qualified), Is.Null);
        }

        [SetUp]
        public void SetUp() {
            TransitionMixer.Clear();
        }

        [TearDown]
        public void TearDown() {
            TransitionMixer.Clear();
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void InterfaceQualifiersIncludeNamespacesAndAmbiguousShortNamesAreRejected() {
            var first = typeof(First.IValue).GetProperty(nameof(First.IValue.Value));
            var second = typeof(Second.IValue).GetProperty(nameof(Second.IValue.Value));
            var a = MemberAccess.GetId(typeof(ICombined), first);
            var b = MemberAccess.GetId(typeof(ICombined), second);
            Assert.That(a, Is.Not.EqualTo(b));
            Assert.That(MemberAccess.Find(typeof(ICombined), a), Is.EqualTo(first));
            Assert.That(MemberAccess.Find(typeof(ICombined), b), Is.EqualTo(second));
            Assert.That(MemberAccess.Find(typeof(ICombined), nameof(First.IValue) + MemberAccess.DeclaringSeparator + nameof(First.IValue.Value)), Is.Null);
            Assert.That(MemberAccess.GetDisplayName(a), Is.EqualTo("IValue.Value"));
            Assert.That(MemberAccess.GetDisplayName(a, typeof(ICombined)), Does.Contain("First.IValue.Value"));
            Assert.That(MemberAccess.GetDisplayName(b, typeof(ICombined)), Does.Contain("Second.IValue.Value"));
            Assert.That(MemberAccess.GetDisplayName(a, typeof(ICombined)), Is.Not.EqualTo(MemberAccess.GetDisplayName(b, typeof(ICombined))));
            Assert.That(MemberAccess.GetFullName(a, typeof(ICombined)), Is.EqualTo(typeof(First.IValue).FullName + "." + nameof(First.IValue.Value)));
            Assert.That(MemberAccess.GetFullName(nameof(BaseModel.Value), typeof(BaseModel)), Is.EqualTo(typeof(BaseModel).FullName + "." + nameof(BaseModel.Value)));
            var path = nameof(Holder.Child) + MemberAccess.PathSeparator + a;
            Assert.That(MemberAccess.GetDisplayName(path, typeof(Holder)), Does.Contain("First.IValue.Value"));
            Assert.That(MemberAccess.GetFullName(path, typeof(Holder)), Does.Contain(typeof(First.IValue).FullName));
        }
        [TestCase(typeof(GetterOverride), typeof(VirtualBase))]
        [TestCase(typeof(FullOverride), typeof(FullOverride))]
        public void OverridesKeepTheExistingAccessorResolution(System.Type type, System.Type declaring) {
            var property = MemberAccess.Find(type, nameof(VirtualBase.Value));
            Assert.That(property, Is.EqualTo(declaring.GetProperty(nameof(VirtualBase.Value))));
            Assert.That(MemberAccess.GetId(type, property), Is.EqualTo(nameof(VirtualBase.Value)));
        }

        [Test]
        public void CovariantInterfaceConversionsDoNotHideDeclaredProperties() {
            var type = typeof(ICovariantCombined);
            var first = typeof(IOut<BaseModel>).GetProperty(nameof(IOut<BaseModel>.Child));
            var second = typeof(IOut<HiddenByField>).GetProperty(nameof(IOut<HiddenByField>.Child));
            Assert.That(MemberAccess.ListReadable(type), Is.EquivalentTo(new[] { first, second }));
            Assert.That(MemberAccess.FindReadable(type, nameof(IOut<BaseModel>.Child)), Is.Null);
            var firstId = MemberAccess.GetId(type, first);
            var secondId = MemberAccess.GetId(type, second);
            Assert.That(firstId, Is.Not.EqualTo(secondId));
            Assert.That(MemberAccess.FindReadable(type, firstId), Is.EqualTo(first));
            Assert.That(MemberAccess.FindReadable(type, secondId), Is.EqualTo(second));
        }

        [TestCase(typeof(IDeclaredOut))]
        [TestCase(typeof(IIndirectOut))]
        public void DeclaredInterfaceInheritanceStillHidesTheBaseProperty(System.Type type) {
            var property = typeof(IDeclaredOut).GetProperty(nameof(IDeclaredOut.Child));
            Assert.That(MemberAccess.ListReadable(type), Is.EqualTo(new[] { property }));
            Assert.That(MemberAccess.FindReadable(type, nameof(IDeclaredOut.Child)), Is.EqualTo(property));
        }

        [Test]
        public void DerivedInterfaceMethodHidesTheBaseProperty() {
            var property = typeof(First.IValue).GetProperty(nameof(First.IValue.Value));
            Assert.That(MemberAccess.Find(typeof(IMethodValue), nameof(First.IValue.Value)), Is.Null);
            Assert.That(MemberAccess.List(typeof(IMethodValue)), Is.Empty);
            Assert.That(MemberAccess.Find(typeof(IMethodValue), MemberAccess.GetId(typeof(IMethodValue), property)), Is.EqualTo(property));
        }

        [TestCase(typeof(HiddenByPrivateField), nameof(BaseModel.value))]
        [TestCase(typeof(HiddenByPrivateMethod), nameof(BaseModel.Value))]
        public void NonPublicDeclarationsLeaveTheBasePropertyVisible(System.Type type, string name) {
            var property = typeof(BaseModel).GetProperty(name);
            Assert.That(MemberAccess.Find(type, name), Is.EqualTo(property));
            Assert.That(MemberAccess.List(type).Single(member => member.Name == name), Is.EqualTo(property));
            var target = (BaseModel)System.Activator.CreateInstance(type);
            property.SetValue(target, 10d);
            var slot = TransitionMixer.GetProperty<BaseModel, double>(target, property);
            slot.Submit(target, new object(), new object(), TransitionMix.Affine(1d, 5d));
            Assert.That(property.GetValue(target), Is.EqualTo(15d));
        }

        [TestCase(typeof(HiddenByStaticProperty))]
        [TestCase(typeof(HiddenByField))]
        [TestCase(typeof(HiddenByMethod))]
        [TestCase(typeof(HiddenByType))]
        public void DerivedNonPropertyMembersHideTheBaseProperty(System.Type type) {
            var property = typeof(BaseModel).GetProperty(nameof(BaseModel.Value));
            Assert.That(MemberAccess.Find(type, nameof(BaseModel.Value)), Is.Null);
            Assert.That(MemberAccess.List(type).Any(member => member.Name == nameof(BaseModel.Value)), Is.False);
            var id = MemberAccess.GetId(type, property);
            Assert.That(id, Does.Contain(MemberAccess.DeclaringSeparator.ToString()));
            Assert.That(MemberAccess.Find(type, id), Is.EqualTo(property));
            var target = new HiddenByField();
            ((BaseModel)target).Value = 10d;
            var root = new TransitionUnboundTarget<HiddenByField>();
            root.Add(x => ((BaseModel)x).Value, new AdditionModifier<object, double>(new ConstantSource<double>(5d), LitMotion.Ease.Linear));
            root.Apply(target, 0f);
            Assert.That(((BaseModel)target).Value, Is.EqualTo(15d));
            Assert.That(target.Value, Is.EqualTo(3d));
        }
    }
}

namespace RiseOn.Transitions.Tests.First {
    public interface IValue {
        float Value { get; set; }
    }
}

namespace RiseOn.Transitions.Tests.Second {
    public interface IValue {
        float Value { get; set; }
    }
}