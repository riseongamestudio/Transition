using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using LitMotion;
using NUnit.Framework;
using RiseOn.Utils.LitMotion;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class TransitionMixTests {
        private readonly List<ModelAsset> assets = new();

        public sealed class Model {
            public float Value { get; set; }
            public Vector2 Position { get; set; }
            public Quaternion Rotation { get; set; } = Quaternion.identity;
            public Model Child { get; set; }
        }

        [SetUp]
        public void SetUp() {
            TransitionMixer.Clear();
        }

        [TearDown]
        public void TearDown() {
            TransitionMixer.Clear();
            foreach (var asset in assets) Object.DestroyImmediate(asset);
            assets.Clear();
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AdditionsSumFromRest() {
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Addition(100f)).Add(x => x.Value, Addition(20f));

            transition.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(130f).Within(1e-4f));
        }

        [Test]
        public void MultiplicationsMultiplyRest() {
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Multiplication(.5f)).Add(x => x.Value, Multiplication(.8f));

            transition.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(4f).Within(1e-4f));
        }

        [TestCase(0f, 72.1348f)]
        [TestCase(10f, 77.1348f)]
        public void MixedEffectsUseSimultaneousLogSpace(float rest, float expected) {
            var target = new Model { Value = rest };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Multiplication(.5f)).Add(x => x.Value, Addition(100f));

            transition.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(expected).Within(1e-3f));
        }

        [Test]
        public void OrderAndClockHistoryDoNotChangeTheMix() {
            var first = new Model { Value = 10f };
            var second = new Model { Value = 10f };
            var a = new TransitionUnboundTarget<Model>();
            var b = new TransitionUnboundTarget<Model>();
            a.Add(x => x.Value, Addition(100f)).Add(x => x.Value, Multiplication(.5f));
            b.Add(x => x.Value, Multiplication(.5f)).Add(x => x.Value, Addition(100f));

            a.Apply(first, 0f);
            b.Apply(second, .7f);
            b.Apply(second, .2f);
            b.Apply(second, 0f);

            Assert.That(second.Value, Is.EqualTo(first.Value).Within(1e-4f));
        }

        [Test]
        public void ZeroFactorApproachesZero() {
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Multiplication(0f));

            transition.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(0f).Within(2e-5f));
        }

        [Test]
        public void ZeroFactorWithOffsetInOneAffineEffectPreservesOffset() {
            var velocity = TransitionMix.Affine(0f, 5f);

            Assert.That(TransitionMix.Apply(10f, velocity), Is.EqualTo(5f).Within(2e-5f));
        }

        [Test]
        public void SeparateZeroFactorAndAdditionFollowTheSameLogSpaceRule() {
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Multiplication(0f)).Add(x => x.Value, Addition(5f));

            transition.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(.361922f).Within(1e-4f));
        }

        [Test]
        public void NegativeFactorFlipsOnlyRest() {
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Multiplication(-.5f));

            transition.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(-5f).Within(1e-4f));
            Assert.That(TransitionMix.Apply(10f, TransitionMix.Affine(-.5f, 3f)), Is.EqualTo(-2f).Within(1e-4f));
        }

        [Test]
        public void TwoNegativeFactorsCancelTheirFlips() {
            var sum = TransitionMix.Affine(-.5f, 0f) + TransitionMix.Affine(-.8f, 0f);

            Assert.That(TransitionMix.Apply(10f, sum), Is.EqualTo(4f).Within(1e-4f));
            Assert.That(default(TransitionVelocity).IsZero, Is.True);
        }

        [Test]
        public void IdentityRemovesContributionAndReturnsExactRest() {
            const float Rest = 13.123456f;
            var target = new Model { Value = Rest };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, Addition(100f));

            transition.Apply(target, 0f);
            transition.Apply(target, 1f);

            Assert.That(target.Value, Is.EqualTo(Rest));
        }

        [Test]
        public void IndependentTransitionsKeepTheirOwnContributions() {
            var target = CreateAsset(10f);
            var first = new Transition();
            var second = new TransitionUnboundTarget<ModelAsset>();
            first.Add(target).Add(x => x.Value, Addition(100f));
            second.Add(x => x.Value, Addition(20f));

            first.Apply(0f);
            second.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(130f).Within(1e-4f));
            first.Apply(1f);
            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
            second.Apply(target, 1f);
            Assert.That(target.Value, Is.EqualTo(10f));
        }

        [Test]
        public void RestSetWritesImmediatelyAndUpdatesActiveMix() {
            var target = CreateAsset(0f);
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out _), Is.False);
            TransitionRest.Set(target, x => x.Value, 10f);
            Assert.That(target.Value, Is.EqualTo(10f));

            var transition = new Transition();
            transition.Add(target).Add(x => x.Value, Multiplication(.5f));
            transition.Apply(0f);
            Assert.That(target.Value, Is.EqualTo(5f).Within(1e-4f));
            TransitionRest.Set(target, x => x.Value, 20f);

            Assert.That(target.Value, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(TransitionRest.TryGet(target, x => x.Value, out var rest), Is.True);
            Assert.That(rest, Is.EqualTo(20f));

            transition.Apply(1f);
            Assert.That(target.Value, Is.EqualTo(20f));
        }

        [Test]
        public void ExternalWriteReportsOncePerSlot() {
            var target = CreateAsset(10f);
            var transition = new Transition();
            transition.Add(target).Add(x => x.Value, Addition(20f));
            transition.Apply(0f);

            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
            target.Value = 99f;
            LogAssert.Expect(LogType.Error, new Regex(@"ModelAsset\.Value on .* was changed outside RiseOn Transitions.*Use TransitionRest\.Set"));
            transition.Apply(0f);
            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
            target.Value = 88f;
            transition.Apply(0f);

            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
        }

        [Test]
        public void BranchChangingObjectReleasesPreviousObject() {
            var oldChild = new Model { Value = 10f };
            var newChild = new Model { Value = 20f };
            var target = new Model { Child = oldChild };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Branch(x => x.Child).Add(x => x.Value, Addition(100f));
            transition.Apply(target, 0f);

            target.Child = newChild;
            transition.Apply(target, 0f);

            Assert.That(oldChild.Value, Is.EqualTo(10f));
            Assert.That(newChild.Value, Is.EqualTo(120f).Within(1e-4f));
        }

        [Test]
        public void TargetChangingObjectReleasesPreviousObject() {
            var first = CreateAsset(10f);
            var second = CreateAsset(20f);
            var transition = new Transition();
            var entry = transition.Add(first).Add(x => x.Value, Addition(100f));
            transition.Apply(0f);
            Assert.That(first.Value, Is.EqualTo(110f).Within(1e-4f));

            entry.Target = second;
            Assert.That(first.Value, Is.EqualTo(110f).Within(1e-4f));
            transition.Apply(0f);
            Assert.That(first.Value, Is.EqualTo(10f));
            Assert.That(second.Value, Is.EqualTo(120f).Within(1e-4f));
        }

        [Test]
        public void VectorChannelsAndAxisMixIndependently() {
            var target = new Model { Position = new Vector2(10f, 20f) };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Position, new AdditionModifier<Model, Vector2>(new ConstantSource<Vector2>(new Vector2(100f, 30f)), Ease.Linear))
                .Add(x => x.Position, new AxisModifier<Model, Vector2>("x", Multiplication(.5f)));

            transition.Apply(target, 0f);

            Assert.That(target.Position.x, Is.EqualTo(77.1348f).Within(1e-3f));
            Assert.That(target.Position.y, Is.EqualTo(50f).Within(1e-4f));
        }

        [Test]
        public void CancellationReleasesOnlyLinkedRoot() {
            using var cancellation = new CancellationTokenSource();
            var target = CreateAsset(10f);
            var first = new Transition();
            var second = new TransitionUnboundTarget<ModelAsset>();
            first.Add(target).Add(x => x.Value, Addition(100f));
            second.Add(x => x.Value, Addition(20f));
            first.Link(cancellation.Token);
            first.Apply(0f);
            second.Apply(target, 0f);

            Assert.That(target.Value, Is.EqualTo(130f).Within(1e-4f));
            cancellation.Cancel();

            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
        }

        [Test]
        public void RelinkingDisposesPreviousRegistration() {
            using var oldLink = new CancellationTokenSource();
            using var newLink = new CancellationTokenSource();
            var target = CreateAsset(10f);
            var transition = new Transition();
            transition.Add(target).Add(x => x.Value, Addition(20f));
            transition.Link(oldLink.Token);
            transition.Link(newLink.Token);
            transition.Apply(0f);

            oldLink.Cancel();
            Assert.That(target.Value, Is.EqualTo(30f).Within(1e-4f));
            newLink.Cancel();
            Assert.That(target.Value, Is.EqualTo(10f));
        }

        [Test]
        public void RotationReturnsToRestAndUsesPrincipalLog() {
            var rest = Quaternion.Euler(0f, 30f, 0f);
            var target = CreateAsset(0f);
            target.Rotation = rest;
            var transition = new Transition();
            transition.Add(target).Add(x => x.Rotation, new RotationModifier<ModelAsset, Quaternion>(new ConstantSource<Quaternion>(Quaternion.Euler(0f, 270f, 0f)), Ease.Linear));

            // The principal log of 270 degrees is -90 degrees, so half the offset takes 30 to -15.
            transition.Apply(.5f);
            Assert.That(Quaternion.Angle(target.Rotation, Quaternion.Euler(0f, -15f, 0f)), Is.LessThan(.01f));
            transition.Apply(1f);
            Assert.That(target.Rotation, Is.EqualTo(rest));
        }

        [TestCase(1f, 0f, 0f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(0f, 0f, 1f)]
        [TestCase(0f, .6f, -.8f)]
        [TestCase(.6f, -.8f, 0f)]
        public void ExactHalfTurnMixDoesNotDependOnQuaternionSign(float x, float y, float z) {
            var rotation = new Quaternion(x, y, z, 0f);
            var opposite = new Quaternion(-x, -y, -z, -0f);
            var operation = (IRotation<Quaternion>)new QuaternionOperations();
            Assert.That(operation.Log(rotation).Equals(operation.Log(opposite)), Is.True);
            var other = TransitionMix.Rotation(Quaternion.Euler(0f, 45f, 0f));
            var first = TransitionMix.Apply(Quaternion.identity, TransitionMix.Rotation(rotation) + other);
            var second = TransitionMix.Apply(Quaternion.identity, TransitionMix.Rotation(opposite) + other);
            Assert.That(first.Equals(second), Is.True);
        }

        [Test]
        public void BlendWithFullHiddenWeightApproachesDestination() {
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, new BlendModifier<Model, float>(new ConstantSource<float>(5f), 1f, Ease.Linear));

            transition.Apply(target, 0f);
            Assert.That(target.Value, Is.EqualTo(5f).Within(2e-5f));
            transition.Apply(target, 1f);
            Assert.That(target.Value, Is.EqualTo(10f));
        }

        [Test]
        public void BadEaseIsReportedOnceAndStillLocksToRest() {
            var modifier = Addition(100f);
            var ease = new EaseExt(Ease.CustomAnimationCurve, AnimationCurve.Linear(0f, 0f, 1f, .5f));
            modifier.ease = ease;
            var target = new Model { Value = 10f };
            var transition = new TransitionUnboundTarget<Model>();
            transition.Add(x => x.Value, modifier);

            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Addition configuration has an ease that does not end at 1; the modifier is ignored and contributes identity at every t until the ease is fixed.");
            transition.Apply(target, 0f);
            transition.Apply(target, .5f);
            transition.Apply(target, 1f);

            Assert.That(target.Value, Is.EqualTo(10f));
        }

        private ModelAsset CreateAsset(float value) {
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ModelAsset>());
            assets.Add(asset);
            asset.Value = value;
            return asset;
        }

        private static AdditionModifier<object, float> Addition(float value) {
            return new AdditionModifier<object, float>(new ConstantSource<float>(value), Ease.Linear);
        }

        private static MultiplicationModifier<object, float> Multiplication(float value) {
            return new MultiplicationModifier<object, float>(new ConstantSource<float>(value), Ease.Linear);
        }
    }

    public sealed class ModelAsset : ScriptableObject {
        private float value;

        public Quaternion Rotation { get; set; } = Quaternion.identity;

        public float Value {
            get => value;
            set => this.value = value;
        }
    }
}