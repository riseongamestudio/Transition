using System;
using System.Threading;
using System.Linq;
using RiseOn.Transitions.Editor;
using LitMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class TargetValidationTests {
        [Serializable]
        private sealed class ComponentNode : ITransitionNode<Component> {
            internal int value = 17;

            public void Apply(Component target, float t, TransitionContext context) { }
        }

        [Serializable]
        private sealed class RectNode : ITransitionNode<RectTransform> {
            public void Apply(RectTransform target, float t, TransitionContext context) { }
        }

        private sealed class Model {
            public int Integer { get; set; }
            public float Value { get; set; }
            public Model Child { get; set; }
        }

        private sealed class ProgressModifier : ITransitionModifier<Model, float> {
            public TransitionVelocity Evaluate(float t, Model target) {
                return t is >= 1f ? default : TransitionMix.Affine(1f, 20f * (1f - t));
            }
        }

        private interface IBoxedValue {
            float Value { get; set; }
        }

        private struct BoxedValue : IBoxedValue {
            public float Value { get; set; }
        }

        private sealed class BoxedHolder {
            public IBoxedValue Child { get; set; }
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

        [TestCase(false)]
        [TestCase(true)]
        public void HierarchyPickerDisambiguatesCollidingSiblingPaths(bool duplicateParents) {
            var canvas = EditorResourcesAttribute.Keep(new GameObject("Picker canvas"));
            try {
                var first = EditorResourcesAttribute.Keep(new GameObject("Panel", typeof(RectTransform)));
                var second = EditorResourcesAttribute.Keep(new GameObject("Panel", typeof(RectTransform)));
                first.transform.SetParent(canvas.transform, false);
                second.transform.SetParent(canvas.transform, false);
                var firstTarget = first;
                var secondTarget = second;
                if (duplicateParents) {
                    firstTarget = EditorResourcesAttribute.Keep(new GameObject("Content", typeof(RectTransform)));
                    secondTarget = EditorResourcesAttribute.Keep(new GameObject("Content", typeof(RectTransform)));
                    firstTarget.transform.SetParent(first.transform, false);
                    secondTarget.transform.SetParent(second.transform, false);
                }

                var choices = TargetTypeUtils.ListHierarchyChoices(canvas).ToArray();
                var a = choices.Single(choice => choice.Value.Holder == firstTarget.transform && choice.Value.Type == typeof(RectTransform));
                var b = choices.Single(choice => choice.Value.Holder == secondTarget.transform && choice.Value.Type == typeof(RectTransform));
                var firstSegment = $"Panel [{first.transform.GetSiblingIndex()}]";
                var secondSegment = $"Panel [{second.transform.GetSiblingIndex()}]";
                Assert.That(a.Path, Is.Not.EqualTo(b.Path));
                Assert.That(a.Path, Does.Contain(firstSegment));
                Assert.That(b.Path, Does.Contain(secondSegment));
                Assert.That(a.LabelSearch, Does.Contain(firstSegment));
                Assert.That(b.LabelSearch, Does.Contain(secondSegment));
                Assert.That(a.Path.Substring(a.Path.LastIndexOf('/') + 1), Does.Contain(firstSegment));
                Assert.That(b.Path.Substring(b.Path.LastIndexOf('/') + 1), Does.Contain(secondSegment));
                Assert.That(choices.Single(choice => choice.Value.Holder == canvas && choice.Value.Type == typeof(GameObject)).Path, Is.EqualTo("Picker canvas/GameObject"));
            } finally {
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void ComponentPickerDisambiguatesRepeatedTypes(bool hierarchy, bool replace) {
            var holder = EditorResourcesAttribute.Keep(new GameObject("Repeated components"));
            try {
                var components = new[] { holder.AddComponent<AudioSource>(), holder.AddComponent<AudioSource>(), holder.AddComponent<AudioSource>() };
                var choices = replace
                    ? TargetTypeUtils.ListReplaceChoices(new TransitionTarget<AudioSource>(components[0])).ToArray()
                    : hierarchy ? TargetTypeUtils.ListHierarchyChoices(holder).ToArray() : TargetTypeUtils.ListChoices(holder, string.Empty).ToArray();
                for (var i = 0; i < components.Length; i++) {
                    var expected = i is 0 ? "AudioSource" : $"AudioSource ({i + 1})";
                    var offered = choices.Where(choice => choice.Value.Holder == components[i]).ToArray();
                    Assert.That(offered, Is.Not.Empty);
                    foreach (var choice in offered) {
                        Assert.That(choice.Path, Does.Contain(expected));
                        Assert.That(choice.LabelSearch, Does.Contain(expected));
                        var label = choice.Path.Substring(choice.Path.LastIndexOf('/') + 1);
                        Assert.That(label, Does.Contain(expected));
                        Assert.That(offered.Select(candidate => candidate.Path).Distinct().Count(), Is.EqualTo(offered.Length));
                        Assert.That(choices.Count(candidate => candidate.Path == choice.Path), Is.EqualTo(1));
                    }
                }
            } finally {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TypePickerQualifiesCollidingNamesInLabelsSearchAndTooltips(bool replace) {
            var holder = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<PickerCollisionHolder>());
            try {
                var choices = replace
                    ? TargetTypeUtils.ListReplaceChoices(new TransitionTarget<PickerCollisionHolder>(holder)).ToArray()
                    : TargetTypeUtils.ListChoices(holder, string.Empty).ToArray();
                var types = new[] { typeof(First.IValue), typeof(Second.IValue), typeof(First.Container.IValue), typeof(Second.Container.IValue) };
                foreach (var type in types) {
                    var choice = choices.Single(candidate => candidate.Value.Type == type);
                    var qualified = type.FullName.Replace('+', '.');
                    Assert.That(choice.Path, Is.EqualTo(qualified));
                    Assert.That(choice.LabelSearch, Is.EqualTo(qualified));
                    var labelAndTooltip = choice.Path.Substring(choice.Path.LastIndexOf('/') + 1);
                    Assert.That(labelAndTooltip, Is.EqualTo(qualified));
                }

                Assert.That(choices.Select(choice => choice.Path).Distinct().Count(), Is.EqualTo(choices.Length));
                var own = choices.Single(choice => choice.Value.Type == typeof(PickerCollisionHolder));
                Assert.That(own.Path, Is.EqualTo(nameof(PickerCollisionHolder)));
                Assert.That(own.LabelSearch, Is.Null);
            } finally {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void BrokenNodeReturnsToRestAndReportsOnlyOnce() {
            var model = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Link(CancellationToken.None);
            root.Add(x => x.Value, new ProgressModifier());
            root.Apply(model, 0f);
            var node = (TransitionProperty<Model, float>)root.Nodes[0];
            node.member = "Missing";
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: Model has no single reachable member \"Missing\" with readable and writable access; it is skipped.");
            root.Apply(model, .5f);
            root.Apply(model, .5f);
            Assert.That(model.Value, Is.EqualTo(10f));
        }

        [Test]
        public void BoundPlainObjectsReportTheRequiredUnboundApiOnce() {
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: Bound targets hold only Unity objects. Use TransitionUnboundTarget for plain C# objects.");
            var root = new Transition();
            var target = root.Add(new Model());
            target.Target = new Model();
            root.Apply(0f);
            root.Apply(1f);
        }

        [Test]
        public void BoxedBranchEndpointsAreReportedOnceAndSkipped() {
            var target = new BoxedHolder { Child = new BoxedValue { Value = 10f } };
            var root = new TransitionUnboundTarget<BoxedHolder>();
            root.Branch(x => x.Child).Add(x => x.Value, new AdditionModifier<IBoxedValue, float>(new ConstantSource<float>(5f), Ease.Linear));
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: Branch BoxedHolder.Child reaches a struct, whose writes would be lost on a boxed copy; it is skipped.");
            root.Apply(target, 0f);
            root.Apply(target, 0f);
            Assert.That(target.Child.Value, Is.EqualTo(10f));
        }
        [TestCase(null)]
        [TestCase("")]
        public void RetargetListsUnsetMembersAndPathsAsNone(string name) {
            var holder = EditorResourcesAttribute.Keep(new GameObject("Unset nodes"));
            try {
                var original = new TransitionTarget<Transform>(holder.transform);
                original.Nodes.Add(new TransitionProperty<Transform, float> { member = name });
                original.Nodes.Add(new TransitionBranch<Transform, Transform> { path = name });
                Assert.That(TargetTypeUtils.FindLost(original, typeof(Component)), Is.EqualTo(new[] { "None", "None" }));
                var choices = TargetTypeUtils.ListReplaceChoices(original).ToArray();
                var choice = choices.Single(candidate => candidate.Value.Type == typeof(GameObject));
                Assert.That(choice.DisabledReason, Is.EqualTo("loses None, None"));
                var moved = (TransitionTarget<Component>)TargetTypeUtils.Retarget(original, typeof(Component), holder.transform, out var dropped);
                Assert.That(dropped, Is.EqualTo(new[] { "None", "None" }));
                Assert.That(moved.Nodes, Is.Empty);
            } finally {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void RetargetKeepsCompatibleExternalNodesAndListsIncompatibleNodes() {
            var holder = EditorResourcesAttribute.Keep(new GameObject("Target", typeof(RectTransform)));
            try {
                var original = new TransitionTarget<RectTransform>((RectTransform)holder.transform);
                var compatible = new ComponentNode();
                original.Nodes.Add(compatible);
                original.Nodes.Add(null);
                original.Nodes.Add(new RectNode());
                Assert.That(TargetTypeUtils.FindLost(original, typeof(Transform)), Is.EqualTo(new[] { nameof(RectNode) }));
                var moved = (TransitionTarget<Transform>)TargetTypeUtils.Retarget(original, typeof(Transform), holder.transform, out var dropped);
                Assert.That(dropped, Is.EqualTo(new[] { nameof(RectNode) }));
                Assert.That(moved.Nodes.Count, Is.EqualTo(2));
                Assert.That(moved.Nodes[0], Is.SameAs(compatible));
                Assert.That(compatible.value, Is.EqualTo(17));
                Assert.That(moved.Nodes[1], Is.Null);
                Assert.That(TargetTypeUtils.FindLost(original, typeof(RectTransform)), Is.Empty);
            } finally {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }
    }
}

namespace RiseOn.Transitions.Tests.First {
    public static class Container {
        public interface IValue {
            float Value { get; set; }
        }
    }
}

namespace RiseOn.Transitions.Tests.Second {
    public static class Container {
        public interface IValue {
            float Value { get; set; }
        }
    }
}

namespace RiseOn.Transitions.Tests {
    public sealed class PickerCollisionHolder : ScriptableObject, First.IValue, Second.IValue, First.Container.IValue, Second.Container.IValue {
        public float Value { get; set; }
    }
}