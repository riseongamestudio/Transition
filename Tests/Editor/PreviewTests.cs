using System;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class PreviewTests {
        private sealed class Model {
            public int Integer { get; set; }
            public float Value { get; set; }
            public Model Child { get; set; }
        }

        private sealed class ReentrantModel {
            private float value;
            internal Action onWrite;

            public float Value {
                get => value;
                set {
                    onWrite?.Invoke();
                    this.value = value;
                }
            }
        }

        private sealed class IntegerModel {
            public int Value { get; set; }
        }

        private sealed class ProgressModifier : ITransitionModifier<Model, float> {
            public TransitionVelocity Evaluate(float t, Model target) {
                return t is >= 1f ? default : TransitionMix.Affine(1f, 20f * (1f - t));
            }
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
        public void EndingPreviewClearsSessionBeforeSettersReenter(bool selectionChanged) {
            var target = new ReentrantModel { Value = 10f };
            var root = new TransitionUnboundTarget<ReentrantModel>();
            root.Add(x => x.Value, new AdditionModifier<ReentrantModel, float>(new ConstantSource<float>(5f), LitMotion.Ease.Linear));
            root.Apply(target, 0f);
            var by = new object();
            System.Reflection.MemberInfo member = typeof(ReentrantModel).GetProperty(nameof(ReentrantModel.Value));
            Editor.TransitionPreview.Begin(by, t => root.Apply(target, t), new[] { ((object)target, member) }, new object[] { root });
            var writes = 0;
            try {
                Editor.TransitionPreview.Apply(by, .5f);
                Assert.That(target.Value, Is.EqualTo(12.5f));
                target.onWrite = () => {
                    writes++;
                    if (selectionChanged) UnityEditor.Selection.selectionChanged?.Invoke();
                    else Editor.TransitionPreview.End(by);
                };
                Assert.DoesNotThrow(() => Editor.TransitionPreview.End(by));
                Assert.That(writes, Is.EqualTo(2));
                Assert.That(target.Value, Is.EqualTo(15f));
                Editor.TransitionPreview.End(by);
                Assert.That(writes, Is.EqualTo(2));
                LogAssert.NoUnexpectedReceived();
            } finally {
                target.onWrite = null;
                Editor.TransitionPreview.End(by);
            }

            TransitionMixer.Release(root);
            Assert.That(target.Value, Is.EqualTo(10f));
        }

        [Test]
        public void NoApplyKeepsContributionsAndPreviewSweepsOnlyAppliedSlots() {
            var a = new Model { Value = 10f };
            var b = new Model { Value = 10f };
            var root = new object();
            var node = new TransitionProperty<Model, float>(nameof(Model.Value), new ProgressModifier());
            var context = TransitionMixer.BeginApply(root);
            node.Apply(a, 0f, context);
            node.Apply(b, 0f, context);
            TransitionMixer.EndApply(context);
            TransitionMixer.Sweep();
            Assert.That(a.Value, Is.EqualTo(30f));
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)a, member) }, new[] { root });
            snapshot.Apply(_ => {
                var preview = TransitionMixer.BeginApply(root);
                node.Apply(a, 1f, preview);
                TransitionMixer.EndApply(preview);
            }, 1f);
            Assert.That(a.Value, Is.EqualTo(10f));
            Assert.That(b.Value, Is.EqualTo(30f));
            snapshot.Restore();
            Assert.That(a.Value, Is.EqualTo(30f));
            Assert.That(b.Value, Is.EqualTo(30f));
            GC.KeepAlive(root);
        }

        [Test]
        public void PreviewRestoresIndexAfterRemovingAndAddingOwners() {
            var target = new IntegerModel { Value = 10 };
            System.Reflection.MemberInfo member = typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value));
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, member);
            var root = new object();
            var previewRoot = new object();
            var node = new object();
            slot.Submit(target, node, root, TransitionMix.Affine(1, 5));
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { root });
            snapshot.Apply(_ => {
                TransitionMixer.GetProperty<IntegerModel, int>(target, member);
                TransitionMixer.EndApply(TransitionMixer.BeginApply(root));
                slot.Submit(target, node, previewRoot, TransitionMix.Affine(1, 20));
            }, 0f);
            snapshot.Restore();
            TransitionMixer.Release(previewRoot);
            TransitionMixer.Release(root);
            Assert.That(target.Value, Is.EqualTo(10));
        }

        [Test]
        public void EndingPreviewAfterDestroyAndSweepDoesNotRestoreDeadTarget() {
            var target = EditorResourcesAttribute.Keep(UnityEngine.ScriptableObject.CreateInstance<ModelAsset>());
            var root = new TransitionUnboundTarget<ModelAsset>();
            root.Add(x => x.Value, new AdditionModifier<ModelAsset, float>(new ConstantSource<float>(20f), LitMotion.Ease.Linear));
            target.Value = 10f;
            root.Apply(target, 0f);
            System.Reflection.MemberInfo member = typeof(ModelAsset).GetProperty(nameof(ModelAsset.Value));
            var slot = TransitionMixer.GetProperty<ModelAsset, float>(target, member);
            var owned = slot.contributions[0].owned;
            var by = new object();
            Editor.TransitionPreview.Begin(by, t => root.Apply(target, t), new[] { ((object)target, member) }, new object[] { root });
            try {
                Editor.TransitionPreview.Apply(by, .5f);
                UnityEngine.Object.DestroyImmediate(target);
                TransitionMixer.Sweep();
                Assert.That(TransitionMixer.RowCount, Is.EqualTo(0));
                Assert.That(owned.all.slots, Is.Empty);
            } finally {
                Editor.TransitionPreview.End(by);
                if (target) UnityEngine.Object.DestroyImmediate(target);
            }

            Assert.That(TransitionMixer.RowCount, Is.EqualTo(0));
            Assert.That(slot.contributions, Is.Empty);
            Assert.That(owned.all.slots, Is.Empty);
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, target));
            TransitionMixer.Release(root);
        }

        [Test]
        public void PreviewRestoresScopeBucketsAfterMovingAContribution() {
            var target = new IntegerModel { Value = 10 };
            var root = new object();
            var node = new object();
            var first = new object();
            var second = new object();
            System.Reflection.MemberInfo member = typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value));
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, member);
            var velocity = TransitionMix.Affine(1, 5);
            slot.Submit(target, node, root, velocity, first);
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { root });
            snapshot.Apply(_ => slot.Submit(target, node, root, velocity, second), 0f);
            snapshot.Restore();
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, second));
            Assert.That(target.Value, Is.EqualTo(15));
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, first));
            Assert.That(target.Value, Is.EqualTo(10));
            TransitionMixer.Release(root);
        }

        [Test]
        public void PreviewRestoresRestAndEveryContributionExactly() {
            var target = new Model { Value = 10f };
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var slot = TransitionMixer.GetProperty<Model, float>(target, member);
            var first = new object();
            var second = new object();
            var a = new object();
            var b = new object();
            slot.Submit(target, a, first, TransitionMix.Affine(1f, 20f));
            slot.Submit(target, b, second, TransitionMix.Affine(1f, 5f));
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { first });
            snapshot.Apply(_ => {
                slot.SetRest(target, 100f);
                slot.Submit(target, a, first, TransitionMix.Affine(1f, 50f));
            }, 0f);
            snapshot.Restore();

            Assert.That(target.Value, Is.EqualTo(35f));
            Assert.That(slot.Rest, Is.EqualTo(10f));
            TransitionMixer.Release(first);
            Assert.That(target.Value, Is.EqualTo(15f));
            TransitionMixer.Release(second);
            Assert.That(target.Value, Is.EqualTo(10f));
        }

        [Test]
        public void PreviewRemovesOnlyItsNewSlotsAndKeepsUnrelatedState() {
            var target = new Model { Integer = 3, Value = 10f };
            var unrelated = new Model { Integer = 7 };
            TransitionRest.Set(target, x => x.Integer, 3);
            TransitionRest.Set(unrelated, x => x.Integer, 7);
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var owner = new object();
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { owner });
            snapshot.Apply(_ => {
                var slot = TransitionMixer.GetProperty<Model, float>(target, member);
                slot.Submit(target, new object(), owner, TransitionMix.Affine(1f, 20f));
                TransitionMixer.Follow(target, typeof(Model).GetProperty(nameof(Model.Child)));
            }, 0f);
            snapshot.Restore();
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out _), Is.False);
            Assert.That(TransitionRest.TryGet(target, x => x.Integer, out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(3));
            Assert.That(TransitionRest.TryGet(unrelated, x => x.Integer, out rest), Is.True);
            Assert.That(rest, Is.EqualTo(7));
        }

        [Test]
        public void EndingPreviewKeepsRuntimeSlotsCreatedBetweenSamples() {
            var first = new Model { Value = 10f };
            var second = new Model { Value = 10f };
            var parent = new Model { Child = first };
            var runtime = new TransitionUnboundTarget<Model>();
            runtime.Add(x => x.Value, new AdditionModifier<Model, float>(new ConstantSource<float>(5f), LitMotion.Ease.Linear));
            var preview = new TransitionUnboundTarget<Model>();
            preview.Branch(x => x.Child).Add(x => x.Value, new ProgressModifier());
            var by = new object();
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            Editor.TransitionPreview.Begin(by, t => preview.Apply(parent, t), new[] { ((object)first, member) }, new object[] { preview });
            TransitionMixer.PropertySlot<float> runtimeSlot;
            try {
                Editor.TransitionPreview.Apply(by, 0f);
                runtime.Apply(second, 0f);
                Assert.That(second.Value, Is.EqualTo(15f));
                runtimeSlot = TransitionMixer.GetProperty<Model, float>(second, member);
                parent.Child = second;
                Editor.TransitionPreview.Apply(by, .5f);
                Assert.That(second.Value, Is.EqualTo(25f));
            } finally {
                Editor.TransitionPreview.End(by);
            }

            Assert.That(second.Value, Is.EqualTo(15f));
            Assert.That(TransitionRest.TryGet(second, x => x.Value, out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(10f));
            Assert.That(TransitionMixer.GetProperty<Model, float>(second, member), Is.SameAs(runtimeSlot));
            Assert.That(TransitionRest.TryGet(first, x => x.Value, out _), Is.False);
            TransitionMixer.Release(preview);
            for (var i = 0; i is < 2; i++) {
                runtime.Apply(second, 0f);
                Assert.That(second.Value, Is.EqualTo(15f));
            }

            TransitionMixer.EndApply(TransitionMixer.BeginApply(runtime, second));
            Assert.That(second.Value, Is.EqualTo(10f));
            runtime.Apply(second, 0f);
            TransitionMixer.Release(runtime);
            Assert.That(second.Value, Is.EqualTo(10f));
        }

        [Test]
        public void PreviewRetargetsAChildAndSweepsEarlierSamplesBackToRest() {
            var first = new Model { Value = 10f };
            var second = new Model { Value = 50f };
            var target = new Model { Child = first };
            var root = new TransitionUnboundTarget<Model>();
            root.Branch(x => x.Child).Add(x => x.Value, new ProgressModifier());
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)first, member) }, new[] { root });
            try {
                snapshot.Apply(t => root.Apply(target, t), 0f);
                Assert.That(first.Value, Is.EqualTo(30f));
                target.Child = second;
                snapshot.Apply(t => root.Apply(target, t), .5f);
                Assert.That(first.Value, Is.EqualTo(10f));
                Assert.That(second.Value, Is.EqualTo(60f));
            } finally {
                snapshot.Restore();
            }

            Assert.That(first.Value, Is.EqualTo(10f));
            Assert.That(second.Value, Is.EqualTo(50f));
        }

        [Test]
        public void PreviewUsesExistingRestAndRestoresTheValueReadAtPressTime() {
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new ProgressModifier());
            root.Apply(target, 0f);
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { root });
            snapshot.Apply(t => root.Apply(target, t), .5f);
            Assert.That(target.Value, Is.EqualTo(20f));
            snapshot.Restore();
            Assert.That(target.Value, Is.EqualTo(30f));
            TransitionMixer.Release(root);
            Assert.That(target.Value, Is.EqualTo(10f));
        }
        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void EndingPreviewDoesNotRestoreReleasedRoot(bool cancel, bool shared) {
            var target = new Model { Value = 10f };
            using var cancellation = new System.Threading.CancellationTokenSource();
            var root = new TransitionUnboundTarget<Model>();
            root.Link(cancellation.Token);
            root.Add(x => x.Value, new ProgressModifier());
            root.Apply(target, 0f);
            var other = new object();
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var slot = TransitionMixer.GetProperty<Model, float>(target, member);
            if (shared) slot.Submit(target, new object(), other, TransitionMix.Affine(1f, 5f));
            var saved = target.Value;
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new object[] { root });
            snapshot.Apply(t => root.Apply(target, t), .5f);
            if (cancel) cancellation.Cancel();
            else TransitionMixer.Release(root);
            Assert.That(target.Value, Is.EqualTo(shared ? 15f : 10f));
            snapshot.Restore(() => target.Value = saved);
            if (cancel) root.Apply(target, 1f);
            TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(shared ? 15f : 10f));
            Assert.That(slot.contributions.Count, Is.EqualTo(shared ? 1 : 0));
            GC.KeepAlive(other);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CentralPreviewEndDoesNotRestoreReleasedRoot(bool cancel) {
            var target = new Model { Value = 10f };
            using var cancellation = new System.Threading.CancellationTokenSource();
            var root = new TransitionUnboundTarget<Model>();
            root.Link(cancellation.Token);
            root.Add(x => x.Value, new ProgressModifier());
            root.Apply(target, 0f);
            var by = new object();
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            Editor.TransitionPreview.Begin(by, t => root.Apply(target, t), new[] { ((object)target, member) }, new object[] { root });
            try {
                Editor.TransitionPreview.Apply(by, .5f);
                Assert.That(target.Value, Is.EqualTo(20f));
                if (cancel) cancellation.Cancel();
                else TransitionMixer.Release(root);
                Assert.That(target.Value, Is.EqualTo(10f));
            } finally {
                Editor.TransitionPreview.End(by);
            }

            if (cancel) root.Apply(target, 1f);
            TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(10f));
        }

    }
}