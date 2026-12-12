using System;
using System.Collections.Generic;
using System.Threading;
using LitMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class ReentrancyTests {
        private sealed class Model : IReentrantValues {
            private double value;
            internal Action onWrite;

            public double Value {
                get => value;
                set {
                    this.value = value;
                    onWrite?.Invoke();
                }
            }

            public double Other { get; set; }
            public Model Child { get; set; }
        }

        private sealed class Source : ITransitionSource<object, double> {
            internal Action onRead;

            public bool TryEvaluate(float t, object target, out double value) {
                var callback = onRead;
                onRead = null;
                callback?.Invoke();
                value = 20d;
                return true;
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
        public void CancellationDuringApplyReleasesLaterContributions(bool bound) {
            using var cancellation = new CancellationTokenSource();
            var asset = bound ? EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ReentrantAsset>()) : null;
            try {
                IReentrantValues target = bound ? asset : new Model();
                target.Value = 10d;
                target.Other = 20d;
                var transition = new Transition();
                var unbound = new TransitionUnboundTarget<IReentrantValues>();
                if (bound) {
                    transition.Link(cancellation.Token);
                    transition.Add(target)
                        .Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(5d), Ease.Linear))
                        .Add(x => x.Other, new AdditionModifier<object, double>(new ConstantSource<double>(7d), Ease.Linear));
                    asset.onWrite = cancellation.Cancel;
                    transition.Apply(0f);
                } else {
                    unbound.Link(cancellation.Token);
                    unbound.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(5d), Ease.Linear))
                        .Add(x => x.Other, new AdditionModifier<object, double>(new ConstantSource<double>(7d), Ease.Linear));
                    ((Model)target).onWrite = cancellation.Cancel;
                    unbound.Apply(target, 0f);
                }

                Assert.That(cancellation.IsCancellationRequested, Is.True);
                Assert.That(target.Value, Is.EqualTo(10d));
                Assert.That(target.Other, Is.EqualTo(20d));
                if (bound) transition.Apply(1f);
                else unbound.Apply(target, 1f);
                TransitionMixer.Sweep();
                Assert.That(target.Other, Is.EqualTo(20d));
            } finally {
                if (asset) Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void CancellationRelinkedFromAReleaseSetterDoesNotMutateTheOuterTraversal() {
            using var first = new CancellationTokenSource();
            using var second = new CancellationTokenSource();
            var root = new TransitionUnboundTarget<Model>();
            root.Link(first.Token);
            root.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(5d), Ease.Linear));
            var targets = new[] { new Model { Value = 10d }, new Model { Value = 20d }, new Model { Value = 30d } };
            foreach (var target in targets) root.Apply(target, 0f);
            targets[2].onWrite = () => {
                targets[2].onWrite = null;
                root.Link(second.Token);
                second.Cancel();
            };

            Assert.DoesNotThrow(first.Cancel);
            for (var i = 0; i < targets.Length; i++) Assert.That(targets[i].Value, Is.EqualTo((i + 1) * 10d));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NestedApplyOfTheSameRootRunsLast(bool bound) {
            var asset = bound ? EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ReentrantAsset>()) : null;
            try {
                IReentrantValues target = bound ? asset : new Model();
                target.Value = 10d;
                if (bound) {
                    var root = new Transition();
                    root.Add(target).Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(20d), Ease.Linear));
                    asset.onWrite = () => {
                        asset.onWrite = null;
                        root.Apply(.5f);
                        Assert.That(target.Value, Is.EqualTo(30d));
                    };
                    root.Apply(0f);
                } else {
                    var model = (Model)target;
                    var root = new TransitionUnboundTarget<IReentrantValues>();
                    root.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(20d), Ease.Linear));
                    model.onWrite = () => {
                        model.onWrite = null;
                        root.Apply(model, .5f);
                        Assert.That(target.Value, Is.EqualTo(30d));
                    };
                    root.Apply(model, 0f);
                }

                Assert.That(target.Value, Is.EqualTo(20d));
            } finally {
                if (asset) Object.DestroyImmediate(asset);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ApplyRestAndEveryReleaseOverloadKeepArrivalOrder(int release) {
            var target = new Model { Value = 10d };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(20d), Ease.Linear));
            var node = root.Nodes[0];
            var writes = new List<double>();
            target.onWrite = () => {
                target.onWrite = () => writes.Add(target.Value);
                writes.Add(target.Value);
                root.Apply(target, .75f);
                TransitionRest.Set(target, x => x.Value, 100d);
                if (release is 0) TransitionMixer.Release(root);
                else if (release is 1) TransitionMixer.Release(root, node, target);
                else TransitionMixer.ReleaseNode(root, node);
                root.Apply(target, .5f);
                Assert.That(target.Value, Is.EqualTo(30d));
            };

            root.Apply(target, 0f);
            Assert.That(writes, Is.EqualTo(new[] { 30d, 15d, 105d, 100d, 110d }));
            Assert.That(target.Value, Is.EqualTo(110d));
        }

        [Test]
        public void SourceReentryWaitsForTheCurrentApply() {
            var target = new Model { Value = 10d };
            var source = new Source();
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<object, double>(source, Ease.Linear));
            source.onRead = () => root.Apply(target, .5f);
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(20d));
        }

        [Test]
        public void PreviewReenteredFromASetterRunsLastAndRestoresItsSnapshot() {
            var target = new Model { Value = 10d };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(20d), Ease.Linear));
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            var snapshot = TransitionMixer.SnapshotPreview(new[] { ((object)target, member) }, new[] { root });
            target.onWrite = () => {
                target.onWrite = null;
                snapshot.Apply(t => root.Apply(target, t), .5f);
            };
            snapshot.Apply(t => root.Apply(target, t), 0f);
            Assert.That(target.Value, Is.EqualTo(20d));
            snapshot.Restore();
            Assert.That(target.Value, Is.EqualTo(10d));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OrdinaryPropertyAndBranchApplyAllocateNothing(bool branch) {
            var target = new Model { Value = 10d, Child = new Model { Value = 10d } };
            var root = new TransitionUnboundTarget<Model>();
            var modifier = new AdditionModifier<object, double>(new ConstantSource<double>(5d), Ease.Linear);
            if (branch) root.Branch(x => x.Child).Add(x => x.Value, modifier);
            else root.Add(x => x.Value, modifier);
            for (var i = 0; i is < 1000; i++) root.Apply(target, .5f);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i is < 10000; i++) root.Apply(target, .5f);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(bytes, Is.EqualTo(0L));
            GC.KeepAlive(root);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CentralPreviewEndAndCancellationFromASetterKeepQueueOrder(bool endFirst) {
            var target = new Model { Value = 10d };
            using var cancellation = new CancellationTokenSource();
            var root = new TransitionUnboundTarget<Model>();
            root.Link(cancellation.Token);
            root.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(20d), Ease.Linear));
            root.Apply(target, 0f);
            var by = new object();
            System.Reflection.MemberInfo member = typeof(Model).GetProperty(nameof(Model.Value));
            Editor.TransitionPreview.Begin(by, t => root.Apply(target, t), new[] { ((object)target, member) }, new object[] { root });
            target.onWrite = () => {
                target.onWrite = null;
                if (endFirst) Editor.TransitionPreview.End(by);
                cancellation.Cancel();
                if (!endFirst) Editor.TransitionPreview.End(by);
            };
            try {
                Editor.TransitionPreview.Apply(by, .5f);
            } finally {
                Editor.TransitionPreview.End(by);
            }

            root.Apply(target, 1f);
            TransitionMixer.Sweep();
            Assert.That(target.Value, Is.EqualTo(10d));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void QueueLogsItsExceptionsDrainsAndPreservesTheOuterException(bool outerFails) {
            var outer = new InvalidOperationException("Outer failure");
            var queued = new ArgumentException("Queued failure");
            var drained = false;
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("ArgumentException: Queued failure"));
            Exception caught = null;
            try {
                TransitionMixer.Run(0, _ => {
                    TransitionMixer.Run(0, _ => throw queued);
                    TransitionMixer.Run(0, _ => drained = true);
                    if (outerFails) throw outer;
                });
            } catch (Exception exception) {
                caught = exception;
            }

            Assert.That(drained, Is.True);
            Assert.That(caught, Is.SameAs(outerFails ? outer : null));
            Assert.That(caught?.StackTrace, outerFails ? Does.Contain(nameof(QueueLogsItsExceptionsDrainsAndPreservesTheOuterException)) : Is.Null);
            var after = false;
            TransitionMixer.Run(0, _ => after = true);
            Assert.That(after, Is.True);
        }

        [Test]
        public void CancellationReleaseCannotBeOvertakenByARelinkedApply() {
            var target = new Model { Value = 10d };
            using var cancellation = new CancellationTokenSource();
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<object, double>(new ConstantSource<double>(20d), Ease.Linear));
            root.Link(cancellation.Token);
            target.onWrite = () => {
                target.onWrite = null;
                cancellation.Cancel();
                root.Link(CancellationToken.None);
                root.Apply(target, .5f);
            };
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(20d));
        }
    }

    public interface IReentrantValues {
        double Value { get; set; }
        double Other { get; set; }
    }

    public sealed class ReentrantAsset : ScriptableObject, IReentrantValues {
        private double value;
        internal Action onWrite;

        public double Value {
            get => value;
            set {
                this.value = value;
                onWrite?.Invoke();
            }
        }

        public double Other { get; set; }
    }
}