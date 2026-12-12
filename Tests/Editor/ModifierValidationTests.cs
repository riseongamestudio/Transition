using LitMotion;
using NUnit.Framework;
using RiseOn.Utils.LitMotion;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class ModifierValidationTests {
        [SetUp]
        public void SetUp() {
            TransitionMixer.Clear();
        }

        [TearDown]
        public void TearDown() {
            TransitionMixer.Clear();
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase("Addition", .5f)]
        [TestCase("Multiplication", .5f)]
        [TestCase("Blend", .5f)]
        [TestCase("Addition", float.NaN)]
        [TestCase("Multiplication", float.PositiveInfinity)]
        [TestCase("Blend", float.NegativeInfinity)]
        public void InvalidEaseReportsOnceWhenFirstEvaluatedAtRest(string kind, float end) {
            var ease = new EaseExt(Ease.CustomAnimationCurve, AnimationCurve.Linear(0f, 0f, 1f, end));
            object modifier = kind switch {
                "Addition" => new AdditionModifier<object, float> { ease = ease },
                "Multiplication" => new MultiplicationModifier<object, float> { ease = ease },
                _ => new BlendModifier<object, float> { ease = ease }
            };
            LogAssert.Expect(LogType.Error, $"RiseOn Transitions: The {kind} configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
            Assert.That(((ITransitionModifier<object, float>)modifier).Evaluate(1f, null).IsZero, Is.True);
        }

        [TestCase("Addition", .5f)]
        [TestCase("Multiplication", .5f)]
        [TestCase("Blend", .5f)]
        [TestCase("Addition", float.NaN)]
        [TestCase("Multiplication", float.PositiveInfinity)]
        [TestCase("Blend", float.NegativeInfinity)]
        public void InvalidEaseReportsOnceAndContributesIdentityAcrossProgress(string kind, float end) {
            var ease = new EaseExt(Ease.CustomAnimationCurve, AnimationCurve.Linear(0f, 0f, 1f, end));
            object modifier = kind switch {
                "Addition" => new AdditionModifier<object, float> { ease = ease },
                "Multiplication" => new MultiplicationModifier<object, float> { ease = ease },
                _ => new BlendModifier<object, float> { ease = ease }
            };
            LogAssert.Expect(LogType.Error, $"RiseOn Transitions: The {kind} configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
            Assert.That(((ITransitionModifier<object, float>)modifier).Evaluate(0f, null).IsZero, Is.True);
            Assert.That(((ITransitionModifier<object, float>)modifier).Evaluate(.5f, null).IsZero, Is.True);
            Assert.That(((ITransitionModifier<object, float>)modifier).Evaluate(1f, null).IsZero, Is.True);
            Assert.That(((ITransitionModifier<object, float>)modifier).Evaluate(1f, null).IsZero, Is.True);
        }

        [TestCase(.5f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void RotationReportsInvalidEaseWhenFirstEvaluatedAtRest(float end) {
            var modifier = new RotationModifier<object, Quaternion>();
            var ease = new EaseExt(Ease.CustomAnimationCurve, AnimationCurve.Linear(0f, 0f, 1f, end));
            modifier.ease = ease;
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Rotation configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
            Assert.That(modifier.Evaluate(1f, null).IsZero, Is.True);
        }
        [TestCase(.5f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void RotationReportsInvalidEaseAndContributesIdentityAcrossProgress(float end) {
            var modifier = new RotationModifier<object, Quaternion>();
            var ease = new EaseExt(Ease.CustomAnimationCurve, AnimationCurve.Linear(0f, 0f, 1f, end));
            modifier.ease = ease;
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Rotation configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
            Assert.That(modifier.Evaluate(0f, null).IsZero, Is.True);
            Assert.That(modifier.Evaluate(.5f, null).IsZero, Is.True);
            Assert.That(modifier.Evaluate(1f, null).IsZero, Is.True);
        }
        private sealed class Model {
            public float Value { get; set; }
            public Vector2 Vector { get; set; }
            public Quaternion Rotation { get; set; }
        }

        private sealed class NonEndingModifier : ITransitionModifier<object, float> {
            public int Calls { get; private set; }

            public TransitionVelocity Evaluate(float t, object target) {
                Calls++;
                return TransitionMix.Affine(1f, 20f);
            }
        }

        [TestCase(1f)]
        [TestCase(1.25f)]
        public void AxisReturnsIdentityWithoutCallingItsInnerModifierAtCompletedProgress(float t) {
            var inner = new NonEndingModifier();
            var modifier = new AxisModifier<object, Vector2>(nameof(Vector2.x), inner);
            Assert.That(modifier.Evaluate(t, null).IsZero, Is.True);
            Assert.That(inner.Calls, Is.EqualTo(0));
            Assert.That(modifier.Evaluate(.5f, null).IsZero, Is.False);
            Assert.That(inner.Calls, Is.EqualTo(1));
            Assert.That(modifier.Evaluate(t, null).IsZero, Is.True);
            Assert.That(inner.Calls, Is.EqualTo(1));
        }

        [TestCase(1f)]
        [TestCase(1.25f)]
        public void CompletedProgressSkipsCustomModifiersAndClearsTheirContributions(float t) {
            var target = new Model { Value = 10f, Vector = new Vector2(10f, 30f) };
            var modifier = new NonEndingModifier();
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, modifier);
            root.Add(x => x.Vector, new AxisModifier<object, Vector2>(nameof(Vector2.x), modifier));

            root.Apply(target, .5f);
            Assert.That(modifier.Calls, Is.EqualTo(2));
            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
            Assert.That(target.Vector, Is.EqualTo(new Vector2(30f, 30f)));

            root.Apply(target, t);
            Assert.That(modifier.Calls, Is.EqualTo(2));
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(target.Vector, Is.EqualTo(new Vector2(10f, 30f)));
            var slot = TransitionMixer.GetProperty<Model, float>(target, typeof(Model).GetProperty(nameof(Model.Value)));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            Assert.That(slot.contributions[0].velocity.IsZero, Is.True);
        }

        [TestCase(1f)]
        [TestCase(1.25f)]
        public void FirstApplyAtCompletedProgressCapturesRestWithoutCallingModifiers(float t) {
            var target = new Model { Value = 10f, Vector = new Vector2(10f, 30f) };
            var modifier = new NonEndingModifier();
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, modifier);
            root.Add(x => x.Vector, new AxisModifier<object, Vector2>(nameof(Vector2.x), modifier));
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out _), Is.False);
            Assert.That(TransitionRest.TryGet(target, x => x.Vector, out _), Is.False);

            root.Apply(target, t);
            Assert.That(modifier.Calls, Is.EqualTo(0));
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(target.Vector, Is.EqualTo(new Vector2(10f, 30f)));
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(10f));
            Assert.That(TransitionRest.TryGet(target, x => x.Vector, out var vectorRest), Is.True);
            Assert.That(vectorRest, Is.EqualTo(new Vector2(10f, 30f)));
        }

        [Test]
        public void MissingModifierReportsOnceAndKeepsAnIdentityContributionTouched() {
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<object, float>(new ConstantSource<float>(20f), Ease.Linear));
            root.Apply(target, 0f);
            var node = (TransitionProperty<Model, float>)root.Nodes[0];
            var slot = TransitionMixer.GetProperty<Model, float>(target, typeof(Model).GetProperty(nameof(Model.Value)));
            var original = slot.contributions[0];
            node.Modifier = null;
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Model.Value node has no modifier; its contribution is identity.");
            root.Apply(target, .5f);
            root.Apply(target, 1f);
            Assert.That(target.Value, Is.EqualTo(10f));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            Assert.That(slot.contributions[0], Is.SameAs(original));
        }

        [TestCase("Addition", "from")]
        [TestCase("Multiplication", "from")]
        [TestCase("Blend", "to")]
        public void MissingScalarSourceReportsOnceAndReturnsToRest(string kind, string source) {
            var target = new Model { Value = 10f };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Value, new AdditionModifier<object, float>(new ConstantSource<float>(20f), Ease.Linear));
            root.Apply(target, 0f);
            var node = (TransitionProperty<Model, float>)root.Nodes[0];
            node.Modifier = kind switch {
                "Addition" => new AdditionModifier<object, float>(null),
                "Multiplication" => new MultiplicationModifier<object, float>(null),
                _ => new BlendModifier<object, float>(null)
            };
            LogAssert.Expect(LogType.Error, $"RiseOn Transitions: The {kind} configuration has no {source} source; its contribution is identity.");
            root.Apply(target, 1f);
            root.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(10f));
            var slot = TransitionMixer.GetProperty<Model, float>(target, typeof(Model).GetProperty(nameof(Model.Value)));
            Assert.That(slot.contributions.Count, Is.EqualTo(1));
            Assert.That(slot.contributions[0].velocity.IsZero, Is.True);
        }

        [Test]
        public void MissingRotationSourceReportsOnceAndReturnsToRest() {
            var rest = Quaternion.Euler(0f, 0f, 30f);
            var target = new Model { Rotation = rest };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Rotation, new RotationModifier<object, Quaternion>(new ConstantSource<Quaternion>(Quaternion.Euler(0f, 0f, 90f)), Ease.Linear));
            root.Apply(target, 0f);
            ((TransitionProperty<Model, Quaternion>)root.Nodes[0]).Modifier = new RotationModifier<object, Quaternion>(null);
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Rotation configuration has no from source; its contribution is identity.");
            root.Apply(target, 1f);
            root.Apply(target, 0f);
            Assert.That(target.Rotation, Is.EqualTo(rest));
        }

        [Test]
        public void MissingAxisModifierReportsOnceAndReturnsToRest() {
            var target = new Model { Vector = Vector2.one };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Vector, new AxisModifier<object, Vector2>(nameof(Vector2.x), new AdditionModifier<object, float>(new ConstantSource<float>(20f), Ease.Linear)));
            root.Apply(target, 0f);
            ((TransitionProperty<Model, Vector2>)root.Nodes[0]).Modifier = new AxisModifier<object, Vector2>(nameof(Vector2.x), null);
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Axis configuration has no inner modifier; its contribution is identity.");
            root.Apply(target, 1f);
            root.Apply(target, 0f);
            Assert.That(target.Vector, Is.EqualTo(Vector2.one));
        }

        [Test]
        public void AxisValidatesItsInnerEaseWhenProgressBecomesActive() {
            var inner = new MultiplicationModifier<object, float> {
                ease = new EaseExt(Ease.CustomAnimationCurve, AnimationCurve.Linear(0f, 0f, 1f, .5f))
            };
            var target = new Model { Vector = Vector2.one };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Vector, new AxisModifier<object, Vector2>(nameof(Vector2.x), inner));
            root.Apply(target, 1f);
            root.Apply(target, 1f);
            LogAssert.NoUnexpectedReceived();
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Multiplication configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
            root.Apply(target, .5f);
            root.Apply(target, .5f);
            Assert.That(target.Vector, Is.EqualTo(Vector2.one));
        }
    }
}