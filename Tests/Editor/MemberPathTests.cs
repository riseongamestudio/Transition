using System;
using System.Linq;
using System.Reflection;
using LitMotion;
using NUnit.Framework;
using RiseOn.Transitions;

// Global interface names reproduce the collision without a namespace qualifier.
public interface IMemberPathContract {
    MemberPathLeaf Child { get; }
    float Value { get; set; }
}

public sealed class MemberPathLeaf {
    public float Value { get; set; } = 10;
    public MemberPathLeaf Child => this;
}

public sealed class MemberPathStep {
    public MemberPathLeaf Child { get; } = new();
}

public sealed class MemberPathCollision : IMemberPathContract {
    public MemberPathStep IMemberPathContract { get; } = new();
    public MemberPathCollision Root => this;
    [TransitionMember] MemberPathLeaf IMemberPathContract.Child { get; } = new();
    [TransitionMember] float IMemberPathContract.Value { get; set; } = 10;
}

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class MemberPathTests {
        private sealed class Other {
            public MemberPathLeaf Child { get; } = new();
            public float Value { get; set; }
        }

        private class Base {
            public virtual MemberPathLeaf Child { get; } = new();
            public virtual float Value { get; set; }
        }

        private sealed class Derived : Base {
            public override MemberPathLeaf Child { get; } = new();
            public override float Value { get; set; }
        }

        private sealed class EventHider : Base {
            public new event Action Value { add { } remove { } }
            public new event Action Child { add { } remove { } }
        }

        private sealed class PrivateEventHider : Base {
            private new event Action Value { add { } remove { } }
            private new event Action Child { add { } remove { } }
        }

        [Test] public void UnmarkedPrivateEventsLeaveBasePropertiesReachable() {
            Assert.That(MemberAccess.Find(typeof(PrivateEventHider), nameof(Base.Value)).DeclaringType, Is.EqualTo(typeof(Base)));
            Assert.That(MemberAccess.FindPath(typeof(PrivateEventHider), nameof(Base.Child)).Single().DeclaringType, Is.EqualTo(typeof(Base)));
            Assert.That(Editor.NodeUtils.ListChoices(typeof(PrivateEventHider), true).Any(choice => choice.Value.Member.Name is nameof(Base.Value)), Is.True);
            Assert.That(Editor.NodeUtils.ListChoices(typeof(PrivateEventHider), false).Any(choice => choice.Value.Member.Name is nameof(Base.Child)), Is.True);
        }

        [Test] public void PublicEventsHideBasePropertiesInFindBranchAndPicker() {
            Assert.That(MemberAccess.Find(typeof(EventHider), nameof(Base.Value)), Is.Null);
            Assert.That(MemberAccess.FindPath(typeof(EventHider), nameof(Base.Child)), Is.Null);
            Assert.That(Editor.NodeUtils.ListChoices(typeof(EventHider), true).Any(choice => choice.Value.Member.Name is nameof(Base.Value)), Is.False);
            Assert.That(Editor.NodeUtils.ListChoices(typeof(EventHider), false).Any(choice => choice.Value.Member.Name is nameof(Base.Child)), Is.False);
            Assert.That(MemberAccess.Find(typeof(Base), nameof(Base.Value)), Is.Not.Null);
            Assert.That(MemberAccess.FindPath(typeof(Base), nameof(Base.Child)), Is.Not.Null);
        }

        [SetUp] public void SetUp() => TransitionMixer.Clear();
        [TearDown] public void TearDown() => TransitionMixer.Clear();

        [TestCase(false, false, false)]
        [TestCase(false, false, true)]
        [TestCase(false, true, false)]
        [TestCase(false, true, true)]
        [TestCase(true, false, false)]
        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        [TestCase(true, true, true)]
        public void PickerPathsRoundTripAndWriteOnlyTheSelectedObject(bool explicitMember, bool prefix, bool suffix) {
            var type = typeof(MemberPathCollision);
            var exact = Editor.NodeUtils.ListChoices(type, false).Select(choice => choice.Value.Member).Single(member => member.Name.Contains("."));
            var ordinary = type.GetProperty(nameof(MemberPathCollision.IMemberPathContract));
            var child = typeof(MemberPathStep).GetProperty(nameof(MemberPathStep.Child));
            var hops = explicitMember ? new[] { exact } : new MemberInfo[] { ordinary, child };
            if (prefix) hops = new[] { type.GetProperty(nameof(MemberPathCollision.Root)) }.Concat(hops).ToArray();
            if (suffix) hops = hops.Append(typeof(MemberPathLeaf).GetProperty(nameof(MemberPathLeaf.Child))).ToArray();

            var id = MemberAccess.GetPathId(type, hops);
            Assert.That(MemberAccess.FindPath(type, id), Is.EqualTo(hops));
            Assert.That(MemberAccess.FindReadable(type, MemberAccess.GetId(type, exact)), Is.EqualTo(exact));
            Assert.That(MemberAccess.GetId(type, exact), Is.Not.EqualTo(MemberAccess.GetPathId(type, new MemberInfo[] { ordinary, child })));
            Assert.That(MemberAccess.GetDisplayName(id, type), Does.Not.Contain("%2E"));
            Assert.That(MemberAccess.GetFullName(id, type), Does.Contain(hops[^1].Name));

            object node = null;
            Assert.That(Editor.NodeUtils.TryAddSelection(type, hops, true, make => node = make(), Assert.Fail), Is.True);
            var branch = (TransitionBranch<MemberPathCollision, MemberPathLeaf>)node;
            Assert.That(branch.Path, Is.EqualTo(id));
            branch.Nodes.Add(new TransitionProperty<MemberPathLeaf, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            var transition = new TransitionUnboundTarget<MemberPathCollision>();
            transition.Nodes.Add(branch);
            var target = new MemberPathCollision();
            var selected = explicitMember ? ((IMemberPathContract)target).Child : target.IMemberPathContract.Child;
            var untouched = explicitMember ? target.IMemberPathContract.Child : ((IMemberPathContract)target).Child;
            Assert.That(selected, Is.Not.SameAs(untouched));
            foreach (var t in new[] { 0f, .5f, 1f }) {
                transition.Apply(target, t);
                Assert.That(selected.Value, Is.EqualTo(10 + 4 * (1 - t)));
                Assert.That(untouched.Value, Is.EqualTo(10));
            }
        }

        [TestCase("IMemberPathContract.Child")]
        [TestCase("Root.IMemberPathContract.Child")]
        [TestCase("Root.IMemberPathContract.Child.Child")]
        [TestCase("MemberPathCollision/IMemberPathContract.Child")]
        public void PlainPathsResolveEachEncodedStep(string id) {
            var type = typeof(MemberPathCollision);
            var hops = id.Split('.').Select(step => {
                var member = MemberAccess.FindReadable(type, step);
                Assert.That(member, Is.Not.Null);
                type = member.ValueType();
                return member;
            }).ToArray();
            Assert.That(MemberAccess.FindPath(typeof(MemberPathCollision), id), Is.EqualTo(hops));
            var target = new MemberPathCollision();
            object reached = target;
            foreach (var hop in hops) reached = hop.GetValue(reached);
            Assert.That(reached, Is.SameAs(target.IMemberPathContract.Child));
        }

        [Test] public void ExplicitWritableMemberUsesTheSameEncodingAndReader() {
            var type = typeof(MemberPathCollision);
            var pick = Editor.NodeUtils.ListChoices(type, true).Select(choice => choice.Value).Single(pick => !pick.IsBranch && pick.Member.Name.Contains("."));
            var id = MemberAccess.GetId(type, pick.Member);
            Assert.That(id, Is.EqualTo("IMemberPathContract%2EValue"));
            Assert.That(MemberAccess.Find(type, id), Is.EqualTo(pick.Member));
            Assert.That(MemberAccess.GetFullName(id, type), Is.EqualTo(type.FullName + "." + pick.Member.Name));
            object node = null;
            Assert.That(Editor.NodeUtils.TryAddSelection(type, new[] { pick.Member }, false, make => node = make(), Assert.Fail), Is.True);
            var property = (TransitionProperty<MemberPathCollision, float>)node;
            property.Modifier = new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear);
            var transition = new TransitionUnboundTarget<MemberPathCollision>();
            transition.Nodes.Add(property);
            var target = new MemberPathCollision();
            transition.Apply(target, 0);
            Assert.That(((IMemberPathContract)target).Value, Is.EqualTo(14));
            transition.Apply(target, 1);
            Assert.That(((IMemberPathContract)target).Value, Is.EqualTo(10));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PickerRejectsAnUnresolvableSelectionBeforeCreatingAnyNode(bool branch) {
            var member = typeof(Other).GetProperty(branch ? nameof(Other.Child) : nameof(Other.Value));
            var calls = 0;
            string message = null;
            var accepted = Editor.NodeUtils.TryAddSelection(typeof(MemberPathCollision), new[] { member }, branch, make => { calls++; make(); }, text => message = text);
            Assert.That(accepted, Is.False);
            Assert.That(calls, Is.Zero);
            Assert.That(message, Does.Contain("cannot be resolved to the selected member path"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PickerRejectsAResolvedPathWithDifferentMemberIdentity(bool branch) {
            var selected = typeof(Base).GetProperty(branch ? nameof(Base.Child) : nameof(Base.Value));
            var id = MemberAccess.GetId(typeof(Derived), selected);
            var resolved = branch ? MemberAccess.FindReadable(typeof(Derived), id) : MemberAccess.Find(typeof(Derived), id);
            Assert.That(resolved, Is.Not.Null);
            Assert.That(resolved, Is.Not.EqualTo(selected));
            var calls = 0;
            string message = null;
            Assert.That(Editor.NodeUtils.TryAddSelection(typeof(Derived), new[] { selected }, branch, make => { calls++; make(); }, text => message = text), Is.False);
            Assert.That(calls, Is.Zero);
            Assert.That(message, Does.Contain("No node was added"));
        }
    }
}