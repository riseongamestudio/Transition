using System;
using System.Text.RegularExpressions;
using LitMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class SourceValidationTests {
        private sealed class Model {
            public float Value { get; set; }
            public Quaternion Rotation { get; set; }
        }

        private sealed class FailedSource<V> : ITransitionSource<object, V> {
            private readonly V sentinel;

            public FailedSource(V sentinel) {
                this.sentinel = sentinel;
            }

            public bool TryEvaluate(float t, object target, out V value) {
                value = sentinel;
                return false;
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

        [Test]
        public void MissingAxisMultiplicationKeepsRestAndTheContributionTouched() {
            var target = new Model { Value = 10f };
            var source = new AxisSource<object, Vector2>(new ConstantSource<Vector2>(Vector2.one), "Missing");
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new MultiplicationModifier<object, float>(source, Ease.Linear));
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: Vector2 has no registered axis \"Missing\"; its consuming modifier contributes identity.");
            root.Apply(target, 0f);
            root.Apply(target, .5f);
            root.Apply(target, 1f);
            Assert.That(target.Value, Is.EqualTo(10f));
            var slot = TransitionMixer.GetProperty<Model, float>(target, typeof(Model).GetProperty(nameof(Model.Value)));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            Assert.That(slot.contributions[0].velocity.IsZero, Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ScalarModifiersIgnoreFailedSourceValues(int kind) {
            var target = new Model { Value = 10f };
            var source = new FailedSource<float>(100f);
            ITransitionModifier<object, float> modifier = kind switch {
                0 => new AdditionModifier<object, float>(source, Ease.Linear),
                1 => new MultiplicationModifier<object, float>(source, Ease.Linear),
                _ => new BlendModifier<object, float>(source, 1f, Ease.Linear)
            };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, modifier);
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(modifier.Evaluate(.5f, target).IsZero, Is.True);
        }

        [Test]
        public void RotationIgnoresFailedSourceValues() {
            var modifier = new RotationModifier<object, Quaternion>(new FailedSource<Quaternion>(new Quaternion(0f, 0f, .70710677f, .70710677f)), Ease.Linear);
            Assert.That(modifier.Evaluate(0f, null).IsZero, Is.True);
            Assert.That(modifier.Evaluate(.5f, null).IsZero, Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void NullChildReportsOnceAndFailsTheWholeComposite(int kind) {
            ITransitionSource<object, float> source = kind switch {
                0 => new AxisSource<object, Vector2>(null, nameof(Vector2.x)),
                1 => new RetimingSource<object, float>(null),
                2 => new TweenSource<object, float>(null, new ConstantSource<float>(2f)),
                3 => new SumSource<object, float>(new ConstantSource<float>(2f), null),
                4 => new ProductSource<object, float>(new ConstantSource<float>(2f), null),
                _ => new AxisSource<object, Vector2>(new VectorSource<object, Vector2>(new ConstantSource<float>(2f), null), nameof(Vector2.x))
            };
            LogAssert.Expect(LogType.Error, new Regex("^RiseOn Transitions: The .* source .*identity\\.$"));
            Assert.That(source.TryEvaluate(0f, null, out _), Is.False);
            Assert.That(source.TryEvaluate(.5f, null, out _), Is.False);
            var root = new TransitionUnboundTarget<Model>();
            var target = new Model { Value = 10f };
            root.Add(x => x.Value, new MultiplicationModifier<object, float>(source, Ease.Linear));
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(10f));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void CompositesPropagateChildFailure(int kind) {
            var failed = new FailedSource<float>(100f);
            ITransitionSource<object, float> source = kind switch {
                0 => new RetimingSource<object, float>(failed),
                1 => new TweenSource<object, float>(failed, new ConstantSource<float>(2f)),
                2 => new TweenSource<object, float>(new ConstantSource<float>(2f), failed),
                3 => new SumSource<object, float>(new ConstantSource<float>(2f), failed),
                4 => new ProductSource<object, float>(new ConstantSource<float>(2f), failed),
                _ => new AxisSource<object, Vector2>(new VectorSource<object, Vector2>(new ConstantSource<float>(2f), failed), nameof(Vector2.x))
            };
            Assert.That(source.TryEvaluate(0f, null, out _), Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void EmptyOrIncompleteCompositeReportsOnceAndFails(int kind) {
            ITransitionSource<object, float> source = kind switch {
                0 => new SumSource<object, float>(),
                1 => new ProductSource<object, float>(),
                2 => new AxisSource<object, Vector2>(new VectorSource<object, Vector2>(), nameof(Vector2.x)),
                _ => new AxisSource<object, Vector2>(new VectorSource<object, Vector2>(new ConstantSource<float>(2f)), nameof(Vector2.x))
            };
            LogAssert.Expect(LogType.Error, new Regex("^RiseOn Transitions: The .* source .*identity\\.$"));
            Assert.That(source.TryEvaluate(0f, null, out _), Is.False);
            Assert.That(source.TryEvaluate(1f, null, out _), Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void MissingOperationReportsOnceAndFails(int kind) {
            var child = new ConstantSource<string>("value");
            ITransitionSource<object, string> source = kind switch {
                0 => new SumSource<object, string>(child),
                1 => new ProductSource<object, string>(child),
                _ => new TweenSource<object, string>(child, child)
            };
            LogAssert.Expect(LogType.Error, new Regex("^RiseOn Transitions: The .* source .*identity\\.$"));
            Assert.That(source.TryEvaluate(0f, null, out _), Is.False);
            Assert.That(source.TryEvaluate(1f, null, out _), Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void InvalidMeasurementReportsOnceAndContributesIdentity(int kind) {
            var gameObject = EditorResourcesAttribute.Keep(new GameObject("NonRect"));
            try {
                ITransitionSource<Component, Vector2> source = kind switch {
                    0 => new OffsetSource(),
                    1 => new SelfSizeSource(),
                    _ => new ParentSizeSource()
                };
                var modifier = new AdditionModifier<Component, Vector2>(source, Ease.Linear);
                LogAssert.Expect(LogType.Error, new Regex("^RiseOn Transitions: The .* source .*identity\\.$"));
                var rest = new Vector2(10f, 10f);
                var velocity = modifier.Evaluate(0f, gameObject.transform);
                Assert.That(velocity.IsZero, Is.True);
                Assert.That(TransitionMix.Apply(rest, velocity), Is.EqualTo(rest));
                Assert.That(source.TryEvaluate(.5f, gameObject.transform, out _), Is.False);
            } finally {
                Object.DestroyImmediate(gameObject);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void ReportedConfigurationErrorsAllocateNothingDuringApply(int kind) {
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            ITransitionModifier<object, float> modifier = kind switch {
                0 => null,
                1 => new MultiplicationModifier<object, float>(new AxisSource<object, Vector2>(new ConstantSource<Vector2>(Vector2.one), "Missing"), Ease.Linear),
                2 => new MultiplicationModifier<object, float>(new AxisSource<object, Vector2>(null, nameof(Vector2.x)), Ease.Linear),
                _ => new MultiplicationModifier<object, float>(new CurveSource(null), Ease.Linear)
            };
            root.Add(x => x.Value, modifier);
            LogAssert.Expect(LogType.Error, new Regex("^RiseOn Transitions: .*identity\\.$"));
            for (var i = 0; i < 1000; i++) root.Apply(target, .5f);
            var bytes = Measure(root, target);
            Assert.That(bytes, Is.EqualTo(0L));
            Assert.That(target.Value, Is.EqualTo(10f));
            GC.KeepAlive(root);

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            static long Measure(TransitionUnboundTarget<Model> root, Model target) {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 10000; i++) root.Apply(target, .5f);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }
    }
}