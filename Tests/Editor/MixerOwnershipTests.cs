using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LitMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class MixerOwnershipTests {
        private readonly List<Object> objects = new();

        private sealed class Model {
            public int Integer { get; set; }
            public float Value { get; set; }
            public Model Child { get; set; }
        }

        private sealed class IntegerModel {
            private int value;
            internal int Writes { get; set; }
            public int Value { get => value; set { this.value = value; Writes++; } }
        }

        private sealed class Modifier : ITransitionModifier<IntegerModel, int> {
            public TransitionVelocity Evaluate(float t, IntegerModel target) {
                return TransitionMix.Affine(1, 5);
            }
        }

        private sealed class BackReferenceModifier : ITransitionModifier<IntegerModel, int> {
            private readonly object root;

            public BackReferenceModifier(object root) {
                this.root = root;
            }

            public TransitionVelocity Evaluate(float t, IntegerModel target) {
                GC.KeepAlive(root);
                return TransitionMix.Affine(1, 5);
            }
        }

        private sealed class ProgressModifier : ITransitionModifier<Model, float> {
            public TransitionVelocity Evaluate(float t, Model target) {
                return t is >= 1f ? default : TransitionMix.Affine(1f, 20f * (1f - t));
            }
        }

        private sealed class FailingModel {
            private float value;
            internal bool fail;
            internal int lastThread;

            public float Value {
                get => value;
                set {
                    lastThread = Thread.CurrentThread.ManagedThreadId;
                    if (fail) throw new InvalidOperationException("Test setter failure");

                    this.value = value;
                }
            }

            public float Other { get; set; }
        }

        [SetUp]
        public void SetUp() {
            TransitionMixer.Clear();
        }

        [TearDown]
        public void TearDown() {
            TransitionMixer.Clear();
            foreach (var instance in objects) Object.DestroyImmediate(instance);
            objects.Clear();
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTearDown]
        public IEnumerator ExitPlayMode() {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator DestroyedFieldLinkBlocksBoundAndUnboundRootsUntilRelinked() {
            yield return new EnterPlayMode();
            var owner = EditorResourcesAttribute.Keep(new GameObject(nameof(MixerLinkOwner)));
            var replacement = EditorResourcesAttribute.Keep(new GameObject("Replacement"));
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ModelAsset>());
            try {
                var field = owner.AddComponent<MixerLinkOwner>();
                var valid = replacement.AddComponent<MixerLinkOwner>();
                asset.Value = 10f;
                var target = new Model { Value = 10f };
                var bound = new Transition { link = field };
                bound.Add(asset).Add(x => x.Value, new AdditionModifier<ModelAsset, float>(new ConstantSource<float>(5f), Ease.Linear));
                var unbound = new TransitionUnboundTarget<Model> { link = field };
                unbound.Add(x => x.Value, new AdditionModifier<Model, float>(new ConstantSource<float>(5f), Ease.Linear));
                Object.DestroyImmediate(owner);
                Assert.That(ReferenceEquals(field, null), Is.False);
                Assert.That(!field, Is.True);
                for (var i = 0; i is < 3; i++) {
                    bound.Apply(0f);
                    unbound.Apply(target, 0f);
                    Assert.That(asset.Value, Is.EqualTo(10f));
                    Assert.That(target.Value, Is.EqualTo(10f));
                }

                Assert.That(TransitionRest.TryGet(asset, x => x.Value, out _), Is.False);
                Assert.That(TransitionRest.TryGet(target, x => x.Value, out _), Is.False);
                bound.Link(valid);
                unbound.Link(valid);
                bound.Apply(0f);
                unbound.Apply(target, 0f);
                Assert.That(asset.Value, Is.EqualTo(15f));
                Assert.That(target.Value, Is.EqualTo(15f));
                Object.DestroyImmediate(replacement);
                TransitionMixer.Sweep();
                Assert.That(asset.Value, Is.EqualTo(10f));
                Assert.That(target.Value, Is.EqualTo(10f));
            } finally {
                if (owner) Object.DestroyImmediate(owner);
                if (replacement) Object.DestroyImmediate(replacement);
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void NodeBackReferenceDoesNotKeepUnlinkedRootAlive() {
            var target = new IntegerModel { Value = 10 };
            System.Reflection.MemberInfo member = typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value));
            var weak = Apply(target);
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, member);
            Assert.That(target.Value, Is.EqualTo(15));
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(weak.TryGetTarget(out _), Is.False);
            TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(10));
            Assert.That(slot.contributions, Is.Empty);

            [MethodImpl(MethodImplOptions.NoInlining)]
            static WeakReference<object> Apply(IntegerModel target) {
                var root = new TransitionUnboundTarget<IntegerModel>();
                root.Add(x => x.Value, new BackReferenceModifier(root));
                root.Apply(target, 0f);
                return new WeakReference<object>(root);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CollectedNodeKeepsContributionUntilNextApplyAfterSweepOrPreviewRestore(bool preview) {
            var target = new IntegerModel { Value = 10 };
            var root = new TransitionUnboundTarget<IntegerModel>();
            System.Reflection.MemberInfo member = typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value));
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, member);
            var weak = ApplyAndRemoveNode(root, target);
            Assert.That(target.Value, Is.EqualTo(15));
            var snapshot = preview ? TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { (object)root }) : null;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(weak.TryGetTarget(out _), Is.False);
            if (preview) snapshot.Restore();
            else TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(15));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(10));
            Assert.That(slot.contributions, Is.Empty);
            GC.KeepAlive(root);

            [MethodImpl(MethodImplOptions.NoInlining)]
            static WeakReference<object> ApplyAndRemoveNode(TransitionUnboundTarget<IntegerModel> root, IntegerModel target) {
                root.Add(x => x.Value, new Modifier());
                root.Apply(target, 0f);
                var weak = new WeakReference<object>(root.Nodes[0]);
                root.Nodes.Clear();
                return weak;
            }
        }

        [Test]
        public void SharedNodeKeepsRootIdentityAndRootSpecificRelease() {
            var model = new Model { Value = 10f };
            var node = new TransitionProperty<Model, float>(nameof(Model.Value), new ProgressModifier());
            var a = new TransitionUnboundTarget<Model>();
            a.Link(CancellationToken.None);
            var b = new TransitionUnboundTarget<Model>();
            b.Link(CancellationToken.None);
            a.Nodes.Add(node);
            b.Nodes.Add(node);
            a.Apply(model, 0f);
            b.Apply(model, 0f);
            Assert.That(model.Value, Is.EqualTo(50f));
            a.Apply(model, 1f);
            Assert.That(model.Value, Is.EqualTo(30f));
            a.Apply(model, 0f);
            TransitionMixer.Release(a, node, model);
            Assert.That(model.Value, Is.EqualTo(30f));
            a.Apply(model, 0f);
            TransitionMixer.ReleaseNode(a, node);
            Assert.That(model.Value, Is.EqualTo(30f));
            TransitionMixer.Release(b);
            Assert.That(model.Value, Is.EqualTo(10f));
        }

        [TestCase(1f, 10f)]
        [TestCase(.5f, 20f)]
        public void RemovedNodesReturnToRestWhileOtherRootsStillMix(float t, float expected) {
            var model = new Model { Value = 10f };
            var a = new TransitionUnboundTarget<Model>();
            a.Link(CancellationToken.None);
            var b = new TransitionUnboundTarget<Model>();
            b.Link(CancellationToken.None);
            a.Add(x => x.Value, new ProgressModifier());
            b.Add(x => x.Value, new ProgressModifier());
            a.Apply(model, 0f);
            b.Apply(model, 0f);
            a.Nodes.Clear();
            a.Apply(model, t);
            Assert.That(model.Value, Is.EqualTo(30f));
            b.Apply(model, t);
            Assert.That(model.Value, Is.EqualTo(expected));
        }

        [Test]
        public void PartialApplySweepsOnlyItsObjectIncludingBranchDestinations() {
            var first = new Model { Child = new Model { Value = 10f } };
            var second = new Model { Child = new Model { Value = 10f } };
            var root = new TransitionUnboundTarget<Model>();
            root.Link(CancellationToken.None);
            root.Branch(x => x.Child).Add(x => x.Value, new ProgressModifier());
            root.Apply(first, 0f);
            root.Apply(second, .5f);
            Assert.That(first.Child.Value, Is.EqualTo(30f));
            Assert.That(second.Child.Value, Is.EqualTo(20f));
            root.Nodes.Clear();
            root.Apply(first, 1f);
            Assert.That(first.Child.Value, Is.EqualTo(10f));
            Assert.That(second.Child.Value, Is.EqualTo(20f));
            root.Apply(second, .5f);
            Assert.That(second.Child.Value, Is.EqualTo(10f));
        }

        [Test]
        public void BranchReplacementSweepsOldDestination() {
            var previous = new Model { Value = 10f };
            var next = new Model { Value = 50f };
            var target = new Model { Child = previous };
            var root = new TransitionUnboundTarget<Model>();
            root.Link(CancellationToken.None);
            root.Branch(x => x.Child).Add(x => x.Value, new ProgressModifier());
            root.Apply(target, 0f);
            target.Child = next;
            root.Apply(target, .5f);
            Assert.That(previous.Value, Is.EqualTo(10f));
            Assert.That(next.Value, Is.EqualTo(60f));
        }

        [Test]
        public void BoundTargetRemovalAndReferenceReplacementAreSweptOnApply() {
            var first = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ModelAsset>());
            var second = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ModelAsset>());
            try {
                first.Value = second.Value = 10f;
                var root = new Transition();
                var target = root.Add(first);
                target.Add(x => x.Value, new AdditionModifier<ModelAsset, float>(new ConstantSource<float>(20f), Ease.Linear));
                root.Apply(0f);
                target.Target = second;
                root.Apply(.5f);
                Assert.That(first.Value, Is.EqualTo(10f));
                Assert.That(second.Value, Is.EqualTo(20f));
                root.Targets.Clear();
                root.Apply(1f);
                Assert.That(second.Value, Is.EqualTo(10f));
            } finally {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void RestAndUnchangedNodesStayTouchedWithoutContributionChurn() {
            var model = new Model { Value = 10f };
            var root = new object();
            var node = new TransitionProperty<Model, float>(nameof(Model.Value), new ProgressModifier());
            var first = TransitionMixer.BeginApply(root, model);
            node.Apply(model, 1f, first);
            TransitionMixer.EndApply(first);
            var slot = TransitionMixer.GetProperty<Model, float>(model, typeof(Model).GetProperty(nameof(Model.Value)));
            var contributions = slot.contributions;
            Assert.That(contributions.Count, Is.EqualTo(1));
            var contribution = contributions[0];
            var second = TransitionMixer.BeginApply(root, model);
            node.Apply(model, 1f, second);
            TransitionMixer.EndApply(second);
            Assert.That(contributions.Count, Is.EqualTo(1));
            Assert.That(contributions[0], Is.SameAs(contribution));
            Assert.That(model.Value, Is.EqualTo(10f));
            GC.KeepAlive(root);
        }

        [TestCase(0, false)]
        [TestCase(1, false)]
        [TestCase(2, false)]
        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        public void InactiveContributionCleanupDoesNotWriteTheMember(int cleanup, bool modifierIdentity) {
            using var canceled = new CancellationTokenSource();
            var target = new Model { Value = 10f };
            var (root, weak) = Apply(target, canceled.Token, cleanup, modifierIdentity);
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var slot = TransitionMixer.GetProperty<Model, float>(target, member);
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            Assert.That(slot.contributions[0].IsActive, Is.False);
            Assert.That(slot.HasContribution, Is.False);
            Assert.That(TransitionMixer.TryGetRest<float>(target, member, out _, true), Is.False);
            target.Value = 99f;
            if (cleanup is 0) canceled.Cancel();
            else if (cleanup is 1) {
                root.Nodes.Clear();
                root.Apply(target, 1f);
            } else {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Assert.That(weak.TryGetTarget(out _), Is.False);
                TransitionMixer.Sweep();
            }

            Assert.That(slot.contributions.Count, Is.EqualTo(0));
            Assert.That(target.Value, Is.EqualTo(99f));
            LogAssert.NoUnexpectedReceived();
            GC.KeepAlive(root);

            [MethodImpl(MethodImplOptions.NoInlining)]
            static (TransitionUnboundTarget<Model> Root, WeakReference<object> Weak) Apply(Model target, CancellationToken token, int cleanup, bool modifierIdentity) {
                var root = new TransitionUnboundTarget<Model>();
                if (cleanup is 0) root.Link(token);
                else if (cleanup is 1) root.Link(CancellationToken.None);

                var node = new TransitionProperty<Model, float>(nameof(Model.Value), new ProgressModifier());
                root.Nodes.Add(node);
                root.Apply(target, 0f);
                if (modifierIdentity) node.Modifier = new AdditionModifier<Model, float>(new ConstantSource<float>(0f), Ease.Linear);
                root.Apply(target, modifierIdentity ? .5f : 1f);
                return (cleanup is 2 ? null : root, new WeakReference<object>(root));
            }
        }

        [Test]
        public void RepeatedIdentityCrossingsReuseTheInactiveRecordWithoutAllocating() {
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Link(CancellationToken.None);
            root.Add(x => x.Value, new ProgressModifier());
            for (var i = 0; i is < 1000; i++) {
                root.Apply(target, 0f);
                root.Apply(target, 1f);
            }

            var slot = TransitionMixer.GetProperty<Model, float>(target, typeof(Model).GetProperty(nameof(Model.Value)));
            var record = slot.contributions[0];
            var bytes = Measure(root, target);
            Assert.That(bytes, Is.EqualTo(0L));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            Assert.That(slot.contributions[0], Is.SameAs(record));
            Assert.That(record.IsActive, Is.False);
            Assert.That(slot.HasContribution, Is.False);
            Assert.That(target.Value, Is.EqualTo(10f));
            target.Value = 99f;
            root.Apply(target, 1f);
            Assert.That(target.Value, Is.EqualTo(99f));

            [MethodImpl(MethodImplOptions.NoInlining)]
            static long Measure(TransitionUnboundTarget<Model> root, Model target) {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i is < 10000; i++) {
                    root.Apply(target, 0f);
                    root.Apply(target, 1f);
                }

                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }

        [Test]
        public void TwoHundredRootsApplyAndReleaseOnlyTheirOwnSlots() {
            var roots = new TransitionUnboundTarget<IntegerModel>[200];
            var targets = new IntegerModel[roots.Length];
            for (var i = 0; i < roots.Length; i++) {
                targets[i] = new IntegerModel { Value = 10 };
                roots[i] = new TransitionUnboundTarget<IntegerModel>();
                roots[i].Link(CancellationToken.None);
                roots[i].Add(x => x.Value, new Modifier());
                roots[i].Apply(targets[i], 0f);
            }

            for (var i = 0; i < roots.Length; i++) {
                foreach (var target in targets) target.Writes = 0;
                roots[i].Apply(targets[i], .5f);
                Assert.That(targets.Sum(target => target.Writes), Is.EqualTo(1), "Applying one root writes only its fixture.");
                Assert.That(targets[i].Value, Is.EqualTo(15));
            }

            for (var i = 0; i < roots.Length; i++) {
                roots[i].Nodes.Clear();
                roots[i].Apply(targets[i], 1f);
                Assert.That(targets[i].Value, Is.EqualTo(10));
                roots[i].Apply(targets[i], 1f);
                roots[i].Add(x => x.Value, new Modifier());
                roots[i].Apply(targets[i], 0f);
            }

            for (var i = 0; i < roots.Length; i++) {
                foreach (var target in targets) target.Writes = 0;
                TransitionMixer.Release(roots[i]);
                Assert.That(targets.Sum(target => target.Writes), Is.EqualTo(1), "Releasing one root writes only its fixture.");
                Assert.That(targets[i].Value, Is.EqualTo(10));
            }
        }

        [Test]
        public void OneUnboundRootVisitsOnlyEachTargetsSlots() {
            var root = new TransitionUnboundTarget<Model>();
            root.Link(CancellationToken.None);
            root.Add(x => x.Value, new ProgressModifier());
            root.Branch(x => x.Child).Add(x => x.Value, new ProgressModifier());
            var targets = new Model[200];
            for (var i = 0; i < targets.Length; i++) {
                targets[i] = new Model { Value = 10f, Child = new Model { Value = 20f } };
                root.Apply(targets[i], 0f);
            }

            foreach (var target in targets) {
                var previous = target.Child;
                target.Child = new Model { Value = 50f };
                root.Apply(target, .5f);
                Assert.That(previous.Value, Is.EqualTo(20f));
                Assert.That(target.Value, Is.EqualTo(20f));
                Assert.That(target.Child.Value, Is.EqualTo(60f));
                root.Apply(target, 1f);
            }

            Assert.That(targets.All(target => target.Value is 10f && target.Child.Value is 50f), Is.True);
            TransitionMixer.Release(root);
        }

        [Test]
        public void ScopeBucketsKeepSharedSlotsUntilTheirLastNodeLeaves() {
            var target = new IntegerModel { Value = 10 };
            var root = new object();
            var first = new object();
            var second = new object();
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value)));
            var velocity = TransitionMix.Affine(1, 5);
            slot.Submit(target, first, root, velocity, target);
            slot.Submit(target, second, root, velocity, target);
            TransitionMixer.Release(root, first, target);
            var context = TransitionMixer.BeginApply(root, target);
            slot.Submit(target, second, root, velocity, target, context.Generation);
            TransitionMixer.EndApply(context);
            Assert.That(target.Value, Is.EqualTo(15));
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, target));
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, target));
            Assert.That(target.Value, Is.EqualTo(10));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MovingContributionUpdatesBothScopeBuckets(bool unscoped) {
            var target = new IntegerModel { Value = 10 };
            var root = new object();
            var node = new object();
            var first = new object();
            var second = unscoped ? null : new object();
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value)));
            var velocity = TransitionMix.Affine(1, 5);
            slot.Submit(target, node, root, velocity, first);
            slot.Submit(target, node, root, velocity, second);
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, first));
            Assert.That(target.Value, Is.EqualTo(15));
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, second));
            Assert.That(target.Value, Is.EqualTo(10));
            TransitionMixer.Release(root);
        }

        [Test]
        public void ScopeIndexDoesNotKeepCollectedScopesAlive() {
            var target = new IntegerModel { Value = 10 };
            var root = new object();
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value)));
            var weak = Submit(slot, target, root);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(weak.TryGetTarget(out _), Is.False);
            TransitionMixer.Release(root);
            Assert.That(target.Value, Is.EqualTo(10));

            [MethodImpl(MethodImplOptions.NoInlining)]
            static WeakReference<object> Submit(TransitionMixer.PropertySlot<int> slot, IntegerModel target, object root) {
                var scope = new object();
                slot.Submit(target, new object(), root, TransitionMix.Affine(1, 5), scope);
                return new WeakReference<object>(scope);
            }
        }

        [Test]
        public void IndexKeepsOtherNodesAndScopesUntilTheirLastContributionLeaves() {
            var first = new IntegerModel { Value = 10 };
            var second = new IntegerModel { Value = 20 };
            System.Reflection.MemberInfo member = typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value));
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(first, member);
            var other = TransitionMixer.GetProperty<IntegerModel, int>(second, member);
            var root = new object();
            var a = new object();
            var b = new object();
            var velocity = TransitionMix.Affine(1, 5);
            slot.Submit(first, a, root, velocity, first);
            slot.Submit(first, b, root, velocity, second);
            other.Submit(second, a, root, velocity, second);
            TransitionMixer.Release(root, a, first);
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, first));
            Assert.That(first.Value, Is.EqualTo(15));
            var current = TransitionMixer.BeginApply(root, second);
            other.Submit(second, a, root, velocity, second, current.Generation);
            TransitionMixer.EndApply(current);
            Assert.That(first.Value, Is.EqualTo(10));
            slot.Submit(first, b, root, velocity, second);
            TransitionMixer.ReleaseNode(root, b);
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, first));
            Assert.That(first.Value, Is.EqualTo(10));
            TransitionMixer.EndApply(TransitionMixer.BeginApply(root, second));
            Assert.That(second.Value, Is.EqualTo(20));
            TransitionMixer.Release(root);
            GC.KeepAlive(root);
        }

        [Test]
        public void SweepDropsCollectedTargetWithoutLosingTheOwnersOtherSlots() {
            var root = new object();
            var weak = Submit(root);
            var target = new IntegerModel { Value = 20 };
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value)));
            var node = new object();
            slot.Submit(target, node, root, TransitionMix.Affine(1, 5));
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(weak.TryGetTarget(out _), Is.False);
            TransitionMixer.Sweep();
            TransitionMixer.Release(root);
            Assert.That(target.Value, Is.EqualTo(20));
            GC.KeepAlive(node);

            [MethodImpl(MethodImplOptions.NoInlining)]
            static WeakReference<object> Submit(object root) {
                var target = new IntegerModel { Value = 10 };
                var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value)));
                slot.Submit(target, new object(), root, TransitionMix.Affine(1, 5));
                return new WeakReference<object>(target);
            }
        }

        [Test]
        public void SweepDropsCollectedOwnerFromItsSlotIndex() {
            var target = new IntegerModel { Value = 10 };
            var slot = TransitionMixer.GetProperty<IntegerModel, int>(target, typeof(IntegerModel).GetProperty(nameof(IntegerModel.Value)));
            var (weak, owned) = Submit(slot, target);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(weak.TryGetTarget(out _), Is.False);
            TransitionMixer.Sweep();
            var slots = owned.all.slots;
            Assert.That(slots.Count, Is.EqualTo(0));
            Assert.That(target.Value, Is.EqualTo(10));

            [MethodImpl(MethodImplOptions.NoInlining)]
            static (WeakReference<object> Weak, TransitionMixer.OwnerSlots Owned) Submit(TransitionMixer.PropertySlot<int> slot, IntegerModel target) {
                var root = new object();
                slot.Submit(target, new object(), root, TransitionMix.Affine(1, 5));
                var contributions = slot.contributions;
                var owned = contributions[0].owned;
                return (new WeakReference<object>(root), owned);
            }
        }

        [Test]
        public void CanceledRootStaysCanceledUntilRelinked() {
            using var canceled = new CancellationTokenSource();
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<Model, float>(new ConstantSource<float>(20f), Ease.Linear));
            root.Link(canceled.Token);
            root.Apply(target, 0f);
            canceled.Cancel();
            TransitionMixer.Sweep();
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(10f));

            root.Link(CancellationToken.None);
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(30f));
        }

        [Test]
        public void AlreadyCanceledBoundAndUnboundRootsSubmitNothing() {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var target = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ModelAsset>());
            objects.Add(target);
            target.Value = 10f;
            var bound = new Transition();
            bound.Add(target).Add(x => x.Value, new AdditionModifier<ModelAsset, float>(new ConstantSource<float>(20f), Ease.Linear));
            bound.Link(cancellation.Token);
            bound.Apply(0f);
            bound.Apply(1f);
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out _), Is.False);

            var unbound = new TransitionUnboundTarget<ModelAsset>();
            unbound.Add(x => x.Value, new AdditionModifier<ModelAsset, float>(new ConstantSource<float>(20f), Ease.Linear));
            unbound.Link(cancellation.Token);
            unbound.Apply(target, 0f);
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out _), Is.False);
        }

        [Test]
        public void WorkerCancellationWaitsForMainThreadAndBlocksFurtherApply() {
            using var cancellation = new CancellationTokenSource();
            var target = new FailingModel { Value = 10f };
            var root = new TransitionUnboundTarget<FailingModel>();
            root.Add(x => x.Value, new AdditionModifier<FailingModel, float>(new ConstantSource<float>(20f), Ease.Linear));
            root.Link(cancellation.Token);
            root.Apply(target, 0f);
            Task.Run(cancellation.Cancel).Wait();

            Assert.That(target.Value, Is.EqualTo(30f));
            root.Apply(target, .5f);
            Assert.That(target.Value, Is.EqualTo(30f));
            TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(target.lastThread, Is.EqualTo(Thread.CurrentThread.ManagedThreadId));
        }

        [Test]
        public void OldQueuedCancellationCannotReleaseNewLink() {
            using var cancellation = new CancellationTokenSource();
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<Model, float>(new ConstantSource<float>(20f), Ease.Linear));
            root.Link(cancellation.Token);
            root.Apply(target, 0f);
            Task.Run(cancellation.Cancel).Wait();
            root.Link(CancellationToken.None);
            root.Apply(target, 0f);
            TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(30f));
        }

        [Test]
        public void ReleaseContinuesAfterASetterThrowsAndReportsOncePerSlot() {
            var target = new FailingModel { Value = 10f, Other = 20f };
            var owner = new object();
            var bad = TransitionMixer.GetProperty<FailingModel, float>(target, typeof(FailingModel).GetProperty(nameof(FailingModel.Value)));
            var good = TransitionMixer.GetProperty<FailingModel, float>(target, typeof(FailingModel).GetProperty(nameof(FailingModel.Other)));
            var velocity = TransitionMix.Affine(1f, 5f);
            bad.Submit(target, new object(), owner, velocity);
            good.Submit(target, new object(), owner, velocity);
            target.fail = true;

            LogAssert.Expect(LogType.Error, "RiseOn Transitions: Mixer cleanup could not write a slot: Test setter failure");
            Assert.DoesNotThrow(() => TransitionMixer.Release(owner));
            Assert.That(target.Other, Is.EqualTo(20f));
            target.fail = false;
            bad.Submit(target, new object(), owner, velocity);
            target.fail = true;
            Assert.DoesNotThrow(() => TransitionMixer.Release(owner));
            GC.KeepAlive(owner);
        }

        [Test]
        public void SweepContinuesAfterASetterThrows() {
            var target = new FailingModel { Value = 10f, Other = 20f };
            var weak = Submit(target);
            target.fail = true;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(weak.TryGetTarget(out _), Is.False);

            LogAssert.Expect(LogType.Error, "RiseOn Transitions: Mixer cleanup could not write a slot: Test setter failure");
            Assert.DoesNotThrow(TransitionMixer.Sweep);
            Assert.That(target.Other, Is.EqualTo(20f));
            Assert.DoesNotThrow(TransitionMixer.Sweep);

            [MethodImpl(MethodImplOptions.NoInlining)]
            static WeakReference<object> Submit(FailingModel target) {
                var owner = new object();
                var velocity = TransitionMix.Affine(1f, 5f);
                TransitionMixer.GetProperty<FailingModel, float>(target, typeof(FailingModel).GetProperty(nameof(FailingModel.Value))).Submit(target, new object(), owner, velocity);
                TransitionMixer.GetProperty<FailingModel, float>(target, typeof(FailingModel).GetProperty(nameof(FailingModel.Other))).Submit(target, new object(), owner, velocity);
                return new WeakReference<object>(owner);
            }
        }
    }

    public sealed class MixerLinkOwner : MonoBehaviour { }
}