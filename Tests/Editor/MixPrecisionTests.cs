using System;
using System.Threading;
using LitMotion;
using NUnit.Framework;
using RiseOn.Utils;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = NUnit.Framework.Is;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class MixPrecisionTests {
        private sealed class Model {
            public int Integer { get; set; }
            public long Long { get; set; }
            public float Value { get; set; }
            public Model Child { get; set; }
        }

        public readonly struct AffineValue {
            internal readonly double x;
            internal readonly double y;

            public AffineValue(double x, double y) {
                this.x = x;
                this.y = y;
            }
        }

        public sealed class AffineValueOperations : IAffine<AffineValue> {
            public int Channels { get { return 2; } }

            public double Read(AffineValue value, int channel) {
                return channel == 0 ? value.x : value.y;
            }

            public AffineValue Offset(AffineValue value, int channel, double delta) {
                return channel == 0 ? new AffineValue(value.x + delta, value.y) : new AffineValue(value.x, value.y + delta);
            }
        }

        private sealed class AffineModel {
            public AffineValue Value { get; set; }
        }

        private sealed class AffineModifier : ITransitionModifier<AffineModel, AffineValue> {
            public TransitionVelocity Evaluate(float t, AffineModel target) {
                return TransitionMix.Affine(new AffineValue(1d, 1d), new AffineValue(5d, 7d));
            }
        }

        public readonly struct RotationValue {
            internal readonly double angle;

            public RotationValue(double angle) {
                this.angle = angle;
            }
        }

        public sealed class RotationValueOperations : IRotation<RotationValue> {
            public Vector3 Log(RotationValue value) {
                return new Vector3(0f, 0f, (float)value.angle);
            }

            public RotationValue Exp(Vector3 value) {
                return new RotationValue(value.z);
            }

            public RotationValue Rotate(RotationValue rest, RotationValue rotation) {
                return new RotationValue(rest.angle + rotation.angle);
            }
        }

        private sealed class RotationModel {
            public RotationValue Value { get; set; }
        }

        private sealed class RotationModifier : ITransitionModifier<RotationModel, RotationValue> {
            public TransitionVelocity Evaluate(float t, RotationModel target) {
                return TransitionMix.Rotation(new RotationValue(.5d * (1d - t)));
            }
        }

        [Test]
        public void CustomRotationStructWithoutEqualityAppliesWithoutAllocating() {
            var target = new RotationModel { Value = new RotationValue(1d) };
            var root = new TransitionUnboundTarget<RotationModel>();
            root.Add(x => x.Value, new RotationModifier());
            for (var i = 0; i < 1000; i++) root.Apply(target, .5f);
            Assert.That((TestDelegate)(() => {
                for (var i = 0; i < 10000; i++) root.Apply(target, .5f);
            }), Is.Not.AllocatingGCMemory());
            Assert.That(target.Value.angle, Is.EqualTo(1.25d));
            GC.KeepAlive(root);
        }

        [Test]
        public void CustomRotationExternalChangeIsReportedOnce() {
            var target = new RotationModel { Value = new RotationValue(1d) };
            var root = new TransitionUnboundTarget<RotationModel>();
            root.Add(x => x.Value, new RotationModifier());
            root.Apply(target, .5f);
            target.Value = new RotationValue(2d);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(@"RotationModel\.Value on .* was changed outside RiseOn Transitions.*Use TransitionRest\.Set"));
            root.Apply(target, .5f);
            Assert.That(target.Value.angle, Is.EqualTo(1.25d));
            root.Apply(target, .5f);
            GC.KeepAlive(root);
        }

        [Test]
        public void LongExternalChangeDetectsLowBitsBeyondDoubleIntegerPrecision() {
            var target = new Model { Long = 9007199254740992L };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Long, new AdditionModifier<Model, long>(new ConstantSource<long>(4L), Ease.Linear));
            root.Apply(target, 0f);
            Assert.That(target.Long, Is.EqualTo(9007199254740996L));
            target.Long = 9007199254740997L;
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(@"Model\.Long on .* was changed outside RiseOn Transitions.*Use TransitionRest\.Set"));
            root.Apply(target, 0f);
            Assert.That(target.Long, Is.EqualTo(9007199254740996L));
            root.Apply(target, 0f);
            GC.KeepAlive(root);
        }

        [Test]
        public void CustomAffineStructWithoutEqualityAppliesWithoutAllocating() {
            var target = new AffineModel { Value = new AffineValue(10d, 20d) };
            var root = new TransitionUnboundTarget<AffineModel>();
            root.Add(x => x.Value, new AffineModifier());
            for (var i = 0; i < 1000; i++) root.Apply(target, .5f);
            Assert.That((TestDelegate)(() => {
                for (var i = 0; i < 10000; i++) root.Apply(target, .5f);
            }), Is.Not.AllocatingGCMemory());
            Assert.That(target.Value.x, Is.EqualTo(15d));
            Assert.That(target.Value.y, Is.EqualTo(27d));
            GC.KeepAlive(root);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void CustomAffineExternalChangeChecksEveryChannel(int channel) {
            var target = new AffineModel { Value = new AffineValue(10d, 20d) };
            var root = new TransitionUnboundTarget<AffineModel>();
            root.Add(x => x.Value, new AffineModifier());
            root.Apply(target, 0f);
            target.Value = channel == 0 ? new AffineValue(99d, 27d) : new AffineValue(15d, 99d);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(@"AffineModel\.Value on .* was changed outside RiseOn Transitions.*Use TransitionRest\.Set"));
            root.Apply(target, .5f);
            Assert.That(target.Value.x, Is.EqualTo(15d));
            Assert.That(target.Value.y, Is.EqualTo(27d));
            root.Apply(target, .5f);
            LogAssert.NoUnexpectedReceived();
            GC.KeepAlive(root);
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
        public void Color32UsesNormalizedAffineChannelsAndExactRest() {
            var affine = (IAffine<Color32>)new Color32Operations();
            var rest = new Color32(10, 20, 30, 40);
            var white = new Color32(255, 255, 255, 255);
            Assert.That(affine.Read(rest, 0), Is.EqualTo(10d / 255d));
            Assert.That(TransitionMix.Apply(rest, TransitionMix.Affine(white, new Color32())), Is.EqualTo(rest));
            var half = new Color32(128, 128, 128, 128);
            Assert.That(TransitionMix.Apply(rest, TransitionMix.Affine(half, new Color32())), Is.EqualTo(new Color32(5, 10, 15, 20)));
            Assert.That(TransitionMix.Apply(new Color32(), TransitionMix.Affine(white, rest)), Is.EqualTo(rest));
            Assert.That(TransitionMix.Apply(new Color32(0, 20, 0, 40), TransitionMix.Affine(half, new Color32())), Is.EqualTo(new Color32(0, 10, 0, 20)));
            Assert.That(affine.Offset(rest, 0, .5d - affine.Read(rest, 0)).r, Is.EqualTo(128));
            Assert.That(affine.Offset(rest, 1, 1d), Is.EqualTo(new Color32(10, 255, 30, 40)));
            Assert.That(affine.Offset(rest, 2, -1d), Is.EqualTo(new Color32(10, 20, 0, 40)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Color32OffsetRoundsByteTiesToEvenOnEveryChannel(int channel) {
            var affine = (IAffine<Color32>)new Color32Operations();
            var rest = new Color32(33, 33, 33, 33);
            var lower = rest;
            var upper = rest;
            lower[channel] = 32;
            upper[channel] = 34;
            Assert.That(affine.Offset(rest, channel, -.5d / 255d), Is.EqualTo(lower));
            Assert.That(affine.Offset(rest, channel, 1.5d / 255d), Is.EqualTo(upper));
            var offset = new Color32();
            offset[channel] = 3;
            var modifier = new AdditionModifier<object, Color32>(new ConstantSource<Color32>(offset), Ease.Linear);
            Assert.That(TransitionMix.Apply(rest, modifier.Evaluate(.5f, null)), Is.EqualTo(upper));
        }

        [Test]
        public void Color32MultiplicationPreservesIdentityAndRestoresExactBytes() {
            var rest = new Color32(10, 20, 30, 40);
            var white = new Color32(255, 255, 255, 255);
            var modifier = new MultiplicationModifier<object, Color32>(new ConstantSource<Color32>(white), Ease.Linear);
            Assert.That(TransitionMix.Apply(rest, modifier.Evaluate(0f, null)), Is.EqualTo(rest));
            Assert.That(TransitionMix.Apply(rest, modifier.Evaluate(1f, null)), Is.EqualTo(rest));
            var fade = new MultiplicationModifier<object, Color32>(new ConstantSource<Color32>(new Color32()), Ease.Linear);
            Assert.That(TransitionMix.Apply(rest, fade.Evaluate(.5f, null)), Is.EqualTo(new Color32(5, 10, 15, 20)));
            Assert.That(TransitionMix.Apply(rest, fade.Evaluate(1f, null)), Is.EqualTo(rest));
        }

        [TestCase(-.2f, 249, 6, 255, 0)]
        [TestCase(1.2f, 255, 0, 0, 255)]
        public void Color32InterpolationClampsOvershootInEveryChannel(float t, int red, int green, int blue, int alpha) {
            var interpolation = (IInterpolation<Color32>)new Color32Operations();
            var from = new Color32(250, 5, 255, 0);
            var to = new Color32(255, 0, 0, 255);
            var expected = new Color32((byte)red, (byte)green, (byte)blue, (byte)alpha);
            Assert.That(interpolation.Apply(from, to, t), Is.EqualTo(expected));
        }

        [Test]
        public void Color32InterpolationKeepsExactEndpointsAndRoundsIntermediateChannels() {
            var interpolation = (IInterpolation<Color32>)new Color32Operations();
            var from = new Color32(250, 5, 255, 0);
            var to = new Color32(255, 0, 0, 255);
            Assert.That(interpolation.Apply(from, to, 0f), Is.EqualTo(from));
            Assert.That(interpolation.Apply(from, to, 1f), Is.EqualTo(to));
            Assert.That(interpolation.Apply(from, to, .5f), Is.EqualTo(new Color32(252, 2, 128, 128)));
        }

        [Test]
        public void LongMixAddsSmallOffsetsToExactRestBeyondDoubleIntegerPrecision() {
            const long Rest = 9007199254740993L;
            var first = TransitionMix.Affine(1L, 1L);
            var second = TransitionMix.Affine(1L, 2L);
            Assert.That(TransitionMix.Apply(Rest, first), Is.EqualTo(9007199254740994L));
            Assert.That(TransitionMix.Apply(Rest, first + second), Is.EqualTo(9007199254740996L));
            Assert.That(TransitionMix.Apply(-Rest, first), Is.EqualTo(-9007199254740992L));
            Assert.That(TransitionMix.Apply(long.MaxValue, first), Is.EqualTo(long.MaxValue));
            Assert.That(TransitionMix.Apply(long.MinValue, TransitionMix.Affine(1L, -1L)), Is.EqualTo(long.MinValue));
        }

        [Test]
        public void LongRootsAddOffsetsBeyondDoubleIntegerPrecision() {
            const long Rest = 9007199254740993L;
            var target = new Model { Long = Rest };
            var first = new TransitionUnboundTarget<Model>();
            var second = new TransitionUnboundTarget<Model>();
            first.Add(x => x.Long, new AdditionModifier<Model, long>(new ConstantSource<long>(1L), Ease.Linear));
            second.Add(x => x.Long, new AdditionModifier<Model, long>(new ConstantSource<long>(2L), Ease.Linear));
            first.Apply(target, 0f);
            Assert.That(target.Long, Is.EqualTo(9007199254740994L));
            second.Apply(target, 0f);
            Assert.That(target.Long, Is.EqualTo(9007199254740996L));
            first.Apply(target, 1f);
            Assert.That(target.Long, Is.EqualTo(9007199254740995L));
            second.Apply(target, 1f);
            Assert.That(target.Long, Is.EqualTo(Rest));
        }

        [Test]
        public void IntegerOffsetsRoundDeltaAndSaturateWithoutLosingRestBits() {
            var affine = (IAffine<long>)new LongOperations();
            const long Rest = 9007199254740993L;
            Assert.That(affine.Offset(Rest, 0, .5d), Is.EqualTo(Rest));
            Assert.That(affine.Offset(Rest, 0, 1.5d), Is.EqualTo(Rest + 2L));
            Assert.That(affine.Offset(-Rest, 0, -1.5d), Is.EqualTo(-Rest - 2L));
            Assert.That(affine.Offset(long.MaxValue, 0, 1d), Is.EqualTo(long.MaxValue));
            Assert.That(affine.Offset(long.MinValue, 0, -1d), Is.EqualTo(long.MinValue));
            Assert.That(affine.Offset(long.MinValue, 0, 9223372036854775808d), Is.EqualTo(0L));
            Assert.That(affine.Offset(0L, 0, 9007199254740992d), Is.EqualTo(9007199254740992L));
            Assert.That(TransitionMix.Apply(Rest, default), Is.EqualTo(Rest));
            Assert.That(TransitionMix.Apply(7, TransitionMix.Affine(2, 0)), Is.EqualTo(14));
            var integer = (IAffine<int>)new IntOperations();
            Assert.That(integer.Offset(int.MaxValue, 0, 1d), Is.EqualTo(int.MaxValue));
            Assert.That(integer.Offset(int.MinValue, 0, -1d), Is.EqualTo(int.MinValue));
            var vector2 = (IAffine<Vector2Int>)new Vector2IntOperations();
            Assert.That(vector2.Offset(new Vector2Int(int.MaxValue, 3), 0, 1d), Is.EqualTo(new Vector2Int(int.MaxValue, 3)));
            var vector3 = (IAffine<Vector3Int>)new Vector3IntOperations();
            Assert.That(vector3.Offset(new Vector3Int(1, 2, int.MinValue), 2, -1d), Is.EqualTo(new Vector3Int(1, 2, int.MinValue)));
            var rect = (IAffine<RectInt>)new RectIntOperations();
            Assert.That(rect.Offset(new RectInt(1, 2, int.MaxValue, 4), 2, 1d), Is.EqualTo(new RectInt(1, 2, int.MaxValue, 4)));
        }

        [Test]
        public void IntegerAndDoubleMixPreserveValuesBeyondFloatPrecision() {
            var target = new Model { Integer = 16777217 };
            var root = new TransitionUnboundTarget<Model>();
            root.Add(x => x.Integer, new AdditionModifier<Model, int>(new ConstantSource<int>(1), Ease.Linear));
            root.Apply(target, 0f);
            Assert.That(target.Integer, Is.EqualTo(16777218));
            Assert.That(TransitionMix.Apply(16777217L, TransitionMix.Affine(1L, 1L)), Is.EqualTo(16777218L));
            Assert.That(TransitionMix.Apply(16777217d, TransitionMix.Affine(1d, .25d)), Is.EqualTo(16777217.25d));
            var vector = new Vector2Int(16777217, 16777219);
            Assert.That(TransitionMix.Apply(vector, TransitionMix.Affine(Vector2Int.one, Vector2Int.one)), Is.EqualTo(new Vector2Int(16777218, 16777220)));
            root.Apply(target, 1f);
            Assert.That(target.Integer, Is.EqualTo(16777217));
        }

        [Test]
        public void LargeFiniteAffineDoesNotOverflowDuringLogOrExp() {
            var result = TransitionMix.Apply(0d, TransitionMix.Affine(1e100d, 1e307d));
            Assert.That(result, Is.EqualTo(1e307d).Within(1e294d));
            var combined = TransitionMix.Affine(System.Math.Exp(709d), 0d) + TransitionMix.Affine(1d, 100d);
            var expected = 100d * ((System.Math.Exp(709d) - 1d) / 709d);
            Assert.That(TransitionMix.Apply(0d, combined), Is.EqualTo(expected).Within(expected * 1e-13d));
        }
    }
}