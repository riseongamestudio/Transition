using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using LitMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    internal interface IHiddenTransition {
        [TransitionMember] float Value { get; set; }
        [TransitionMember] internal float InternalValue { get; set; }
    }

    [EditorResources]

    public sealed class NonPublicMemberTests {
        private class Holder : IHiddenTransition {
            [TransitionMember] private float field = 10;
            [TransitionMember] private float Private { get; set; } = 10;
            [TransitionMember] internal float Internal { get; set; } = 10;
            [TransitionMember] protected float Protected { get; set; } = 10;
            [TransitionMember] protected internal float FamilyOrAssemblyField;
            [TransitionMember] private protected float FamilyAndAssemblyField;
            [TransitionMember] protected internal float FamilyOrAssembly { get; set; }
            [TransitionMember] private protected float FamilyAndAssembly { get; set; }
            [TransitionMember] protected internal float FamilyOrAssemblyPrivateSetter { get; private set; }
            [TransitionMember] protected internal float FamilyOrAssemblyProtectedSetter { get; protected set; }
            [TransitionMember] protected internal float FamilyOrAssemblyInternalSetter { get; internal set; }
            [TransitionMember] public float PublicFamilyAndAssemblySetter { get; private protected set; }
            private float Unmarked { get; set; }
            private float unmarkedField;
            public float Plain { get; set; }
            public float UnmarkedSetter { get; private set; }
            [TransitionMember] public float MarkedSetter { get; private set; } = 10;
            float IHiddenTransition.Value { get; set; } = 10;
            float IHiddenTransition.InternalValue { get; set; } = 10;

            public void SetFieldRest(float value) { TransitionRest.Set(this, target => target.field, value); }
            public bool TryGetFieldRest(out float value) { return TransitionRest.TryGet(this, target => target.field, out value); }
        }

        private sealed class BranchHolder {
            [TransitionMember] private readonly Holder child = new();
            [TransitionMember] private Holder Child { get; } = new();
        }

        private interface IExplicitBranch {
            BranchHolder Child { get; }
        }

        private sealed class ExplicitBranchHolder : IExplicitBranch {
            [TransitionMember] BranchHolder IExplicitBranch.Child { get; } = new();
            public ExplicitBranchHolder Root => this;
        }

        private sealed class UnsupportedHolder {
            [TransitionMember] private static float Static { get; set; }
            [TransitionMember] private static float staticField;
            [TransitionMember] private readonly float readOnly;
            [TransitionMember] private float this[int index] { get => 0; set { } }
        }

        private struct StructHolder : IHiddenTransition {
            public float Value { get; set; }
            float IHiddenTransition.InternalValue { get; set; }
            [TransitionMember] private float field;
        }

        private sealed class LinkHolder<T> {
            [TransitionMember] private Dictionary<string, T[]> values;
            private T unmarked;
        }

        [SetUp] public void SetUp() => TransitionMixer.Clear();
        [TearDown] public void TearDown() { TransitionMixer.Clear(); LogAssert.NoUnexpectedReceived(); }

        [TestCase("field")]
        [TestCase("Private")]
        [TestCase("Internal")]
        [TestCase("Protected")]
        [TestCase("MarkedSetter")]
        public void MarkedMembersWriteInPlaceAndKeepRest(string name) {
            var holder = new Holder();
            var member = MemberAccess.Find(typeof(Holder), name);
            Assert.That(member, Is.Not.Null);
            Assert.That(MemberAccess.List(typeof(Holder)), Does.Contain(member));
            var transition = new TransitionUnboundTarget<Holder>();
            transition.Nodes.Add(new TransitionProperty<Holder, float>(name, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            transition.Apply(holder, 0);
            Assert.That(member.GetValue(holder), Is.EqualTo(14));
            transition.Apply(holder, .5f);
            Assert.That(member.GetValue(holder), Is.EqualTo(12));
            transition.Apply(holder, 1);
            Assert.That(member.GetValue(holder), Is.EqualTo(10));
            Assert.That(TransitionMixer.TryGetRest<float>(holder, member, out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(10));
            Assert.That(MemberAccess.Find(typeof(Holder), MemberAccess.GetId(typeof(Holder), member)), Is.EqualTo(member));
            Assert.That(Editor.TargetTypeUtils.ListMembers(typeof(Holder)), Does.Contain(member));
        }

        [Test] public void InternalInterfaceReachesExplicitImplementation() {
            IHiddenTransition holder = new Holder();
            var transition = new TransitionUnboundTarget<IHiddenTransition>();
            transition.Add(x => x.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear));
            transition.Apply(holder, 0);
            Assert.That(holder.Value, Is.EqualTo(14));
            transition.Apply(holder, 1);
            Assert.That(holder.Value, Is.EqualTo(10));
            Assert.That(TransitionMixer.TryGetRest<float>(holder, MemberAccess.Find(typeof(IHiddenTransition), nameof(IHiddenTransition.Value)), out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(10));
        }

        [Test] public void NonPublicInterfaceDeclarationReachesExplicitImplementation() {
            IHiddenTransition holder = new Holder();
            var member = MemberAccess.Find(typeof(IHiddenTransition), nameof(IHiddenTransition.InternalValue));
            Assert.That(member, Is.Not.Null);
            Assert.That(MemberAccess.Visibility(member), Is.EqualTo("internal"));
            var transition = new TransitionUnboundTarget<IHiddenTransition>();
            transition.Nodes.Add(new TransitionProperty<IHiddenTransition, float>(nameof(IHiddenTransition.InternalValue), new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            transition.Apply(holder, 0);
            Assert.That(member.GetValue(holder), Is.EqualTo(14));
            transition.Apply(holder, 1);
            Assert.That(member.GetValue(holder), Is.EqualTo(10));
            Assert.That(MemberAccess.List(typeof(Holder)).Any(candidate => candidate.Name.Contains(nameof(IHiddenTransition.InternalValue))), Is.False);
        }

        [Test] public void UnmarkedMembersAndRuntimeSubtypesStayUnreachable() {
            Assert.That(MemberAccess.Find(typeof(Holder), "Unmarked"), Is.Null);
            Assert.That(MemberAccess.List(typeof(Holder)).Any(member => member.Name is "Unmarked"), Is.False);
            Assert.That(MemberAccess.Find(typeof(object), "field"), Is.Null);
            Assert.That(MemberAccess.Find(typeof(Holder), "unmarkedField"), Is.Null);
            Assert.That(MemberAccess.Find(typeof(Holder), nameof(Holder.UnmarkedSetter)), Is.Null);
            var transition = new TransitionUnboundTarget<object>();
            transition.Nodes.Add(new TransitionProperty<object, float>("field", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            LogAssert.Expect(LogType.Error, new Regex("Object has no single reachable member"));
            transition.Apply(new Holder(), 0);
            transition.Apply(new Holder(), 0);
        }

        [TestCase("child")]
        [TestCase("Child")]
        public void BranchesFollowMarkedReferenceMembers(string name) {
            var holder = new BranchHolder();
            var hop = MemberAccess.FindReadable(typeof(BranchHolder), name);
            var target = hop.GetValue(holder);
            var member = MemberAccess.Find(typeof(Holder), "field");
            var transition = new TransitionUnboundTarget<BranchHolder>();
            transition.Branch<Holder>(MakePath(name)).Nodes.Add(new TransitionProperty<Holder, float>("field", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            transition.Apply(holder, 0);
            Assert.That(member.GetValue(target), Is.EqualTo(14));
            transition.Apply(holder, 1);
            Assert.That(member.GetValue(target), Is.EqualTo(10));

            static System.Linq.Expressions.Expression<Func<BranchHolder, Holder>> MakePath(string name) {
                var parameter = System.Linq.Expressions.Expression.Parameter(typeof(BranchHolder), "target");
                return System.Linq.Expressions.Expression.Lambda<Func<BranchHolder, Holder>>(System.Linq.Expressions.Expression.MakeMemberAccess(parameter, MemberAccess.FindReadable(typeof(BranchHolder), name)), parameter);
            }
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void BranchesFollowExplicitImplementationOnClass(bool prefix, bool suffix) {
            var holder = new ExplicitBranchHolder();
            var explicitMember = MemberAccess.ListReadable(typeof(ExplicitBranchHolder)).Single(member => member.Name.Contains("."));
            var id = MemberAccess.GetId(typeof(ExplicitBranchHolder), explicitMember);
            Assert.That(id, Does.Contain("%2E"), "Explicit member dots must stay inside one path step.");
            Assert.That(MemberAccess.FindReadable(typeof(ExplicitBranchHolder), id), Is.EqualTo(explicitMember));
            var path = (prefix ? "Root." : string.Empty) + id + (suffix ? ".Child" : string.Empty);
            var transition = new TransitionUnboundTarget<ExplicitBranchHolder>();
            var property = new TransitionProperty<Holder, float>("field", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear));
            if (suffix) {
                var branch = new TransitionBranch<ExplicitBranchHolder, Holder>(path);
                branch.Nodes.Add(property);
                transition.Nodes.Add(branch);
            } else {
                var branch = new TransitionBranch<ExplicitBranchHolder, BranchHolder>(path);
                var child = new TransitionBranch<BranchHolder, Holder>("Child");
                child.Nodes.Add(property);
                branch.Nodes.Add(child);
                transition.Nodes.Add(branch);
            }

            var target = MemberAccess.FindReadable(typeof(BranchHolder), "Child").GetValue(((IExplicitBranch)holder).Child);
            var field = MemberAccess.Find(typeof(Holder), "field");
            transition.Apply(holder, 0);
            Assert.That(field.GetValue(target), Is.EqualTo(14));
            transition.Apply(holder, .5f);
            Assert.That(field.GetValue(target), Is.EqualTo(12));
            transition.Apply(holder, 1);
            Assert.That(field.GetValue(target), Is.EqualTo(10));
            Assert.That(MemberAccess.GetPathId(typeof(ExplicitBranchHolder), MemberAccess.FindPath(typeof(ExplicitBranchHolder), path)), Is.EqualTo(path));
            Assert.That(MemberAccess.GetFullName(path, typeof(ExplicitBranchHolder)), Does.Contain(explicitMember.DeclaringType.FullName + "." + explicitMember.Name));
        }

        [Test] public void MarkedFieldsUseRestApiAndPreviewRestoresValuesAndMix() {
            var holder = new Holder();
            var transition = new TransitionUnboundTarget<Holder>();
            transition.Nodes.Add(new TransitionProperty<Holder, float>("field", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            transition.Apply(holder, 0);
            holder.SetFieldRest(20);
            Assert.That(holder.TryGetFieldRest(out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(20));
            var member = MemberAccess.Find(typeof(Holder), "field");
            Assert.That(member.GetValue(holder), Is.EqualTo(24));
            var by = new object();
            Editor.TransitionPreview.Begin(by, t => transition.Apply(holder, t), new[] { ((object)holder, member) }, new object[] { transition });
            try {
                Editor.TransitionPreview.Apply(by, .5f);
                Assert.That(member.GetValue(holder), Is.EqualTo(22));
            } finally {
                Editor.TransitionPreview.End(by);
            }

            Assert.That(member.GetValue(holder), Is.EqualTo(24));
            transition.Apply(holder, 1);
            Assert.That(member.GetValue(holder), Is.EqualTo(20));
        }

        [Test] public void MarkedStructHolderIsReportedOnceAndSkipped() {
            IHiddenTransition holder = new StructHolder { Value = 10 };
            var transition = new TransitionUnboundTarget<IHiddenTransition>();
            transition.Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear));
            LogAssert.Expect(LogType.Error, new Regex("a struct, whose writes would be lost on a boxed copy"));
            transition.Apply(holder, 0);
            transition.Apply(holder, 0);
            Assert.That(holder.Value, Is.EqualTo(10));
            Assert.That(TransitionMixer.RowCount, Is.Zero);
        }

        [Test] public void StaticReadonlyAndIndexedMembersCannotBeWritten() {
            Assert.That(MemberAccess.List(typeof(UnsupportedHolder)), Is.Empty);
            foreach (var name in new[] { "Static", "staticField", "readOnly", "Item" }) {
                Assert.That(MemberAccess.Find(typeof(UnsupportedHolder), name), Is.Null);
            }
        }

        [Test] public void LinkXmlKeepsMarkedDeclarationsAndTheirValueTypes() {
            var inputs = AppDomain.CurrentDomain.GetAssemblies().Where(assembly => assembly == typeof(NonPublicMemberTests).Assembly || assembly == typeof(TransitionMemberAttribute).Assembly
                || assembly.GetName().Name is "mscorlib" or "netstandard" or "UnityEngine.CoreModule").Select(assembly => assembly.Location);
            var document = new XmlDocument();
            document.LoadXml(Editor.TransitionLinkerProcessor.BuildLinkXml(inputs, Array.Empty<MemberInfo>()));
            var holderName = typeof(Holder).FullName.Replace('+', '/');
            var holder = document.SelectSingleNode($"/linker/assembly/type[@fullname='{holderName}']");
            Assert.That(holder.SelectSingleNode("field[@name='field']"), Is.Not.Null);
            foreach (var name in new[] { "Private", "Internal", "Protected" }) Assert.That(holder.SelectSingleNode($"property[@name='{name}']"), Is.Not.Null);
            Assert.That(holder.SelectSingleNode("property[@name='Unmarked']"), Is.Null);
            Assert.That(document.SelectSingleNode($"/linker/assembly/type[@fullname='{typeof(IHiddenTransition).FullName}']/property[@name='InternalValue']"), Is.Not.Null);
            Assert.That(document.SelectSingleNode("/linker/assembly/type[@fullname='System.Collections.Generic.Dictionary`2']"), Is.Not.Null);
            Assert.That(document.SelectSingleNode("/linker/assembly/type[@fullname='System.String']"), Is.Not.Null);
            Assert.That(document.SelectNodes("/linker/assembly/type").Cast<XmlElement>().All(type => !type.GetAttribute("fullname").Contains("[]")), Is.True);
        }

        [TestCase("field", "private")]
        [TestCase("Private", "private")]
        [TestCase("Internal", "internal")]
        [TestCase("Protected", "protected")]
        public void MarkedMembersExposeVisibilityTags(string name, string tag) {
            Assert.That(MemberAccess.Visibility(MemberAccess.Find(typeof(Holder), name)), Is.EqualTo(tag));
        }

        [TestCase("field", "private")]
        [TestCase("Private", "private")]
        [TestCase("Internal", "internal")]
        [TestCase("Protected", "protected")]
        [TestCase("MarkedSetter", "private")]
        [TestCase("Plain", null)]
        [TestCase("FamilyOrAssemblyField", "protected internal")]
        [TestCase("FamilyAndAssemblyField", "private protected")]
        [TestCase("FamilyOrAssembly", "protected internal")]
        [TestCase("FamilyAndAssembly", "private protected")]
        [TestCase("FamilyOrAssemblyPrivateSetter", "protected internal")]
        [TestCase("FamilyOrAssemblyProtectedSetter", "protected")]
        [TestCase("FamilyOrAssemblyInternalSetter", "internal")]
        [TestCase("PublicFamilyAndAssemblySetter", "private protected")]
        public void PickerBuildsMetadataOnFlatRowsAndSearchResults(string name, string visibility) {
            var root = Editor.MemberSearchWindow.BuildTree("Members", Editor.NodeUtils.ListChoices(typeof(Holder), true));
            var row = root.Children.Single(node => ((Editor.NodeUtils.Pick)node.Data).Member.Name == name);
            var pick = (Editor.NodeUtils.Pick)row.Data;
            var choice = Editor.NodeUtils.ListChoices(typeof(Holder), true).Single(item => item.Value.Member == pick.Member);
            Assert.That(row.HasChildren, Is.False);
            Assert.That(choice.Path, Is.EqualTo(name));
            Assert.That(choice.SecondaryLabel, Is.EqualTo("float"));
            Assert.That(choice.BadgeLabel, Is.EqualTo(visibility));
            Assert.That(row.Label, Is.EqualTo(name));
            Assert.That(row.SecondaryLabel, Is.EqualTo("float"));
            Assert.That(row.BadgeLabel, Is.EqualTo(visibility));
            Assert.That(row.LabelSearch, Is.EqualTo(typeof(Holder).FullName + "." + name));
            Assert.That(row.Tooltip, Is.EqualTo(typeof(Holder).FullName + "." + name));
            Assert.That(pick.IsBranch, Is.False);
        }
    }
}