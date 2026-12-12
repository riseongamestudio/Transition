using NUnit.Framework;
using RiseOn.Utils;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class IntegerOperationTests {
        [SetUp]
        public void SetUp() {
            TransitionMixer.Clear();
        }

        [TearDown]
        public void TearDown() {
            TransitionMixer.Clear();
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase(16777217L, 16777219L, 16777218L)]
        [TestCase(9007199254740993L, 9007199254740995L, 9007199254740994L)]
        [TestCase(9007199254740993L, 9007199254740993L, 9007199254740993L)]
        [TestCase(9007199254740993L, 9007199254740994L, 9007199254740994L)]
        [TestCase(-9007199254740993L, -9007199254740994L, -9007199254740994L)]
        [TestCase(9007199254740992L, 9007199254740993L, 9007199254740992L)]
        [TestCase(-9007199254740992L, -9007199254740993L, -9007199254740992L)]
        [TestCase(long.MinValue, long.MinValue + 1, long.MinValue)]
        [TestCase(long.MaxValue - 1, long.MaxValue, long.MaxValue - 1)]
        [TestCase(long.MaxValue, long.MinValue, 0L)]
        [TestCase(long.MinValue, long.MaxValue, 0L)]
        public void LongInterpolationHasExactEndpointsAndSaturates(long from, long to, long middle) {
            var operation = (IInterpolation<long>)new LongOperations();
            Assert.That(operation.Apply(from, to, 0f), Is.EqualTo(from));
            Assert.That(operation.Apply(from, to, 1f), Is.EqualTo(to));
            Assert.That(operation.Apply(from, to, .5f), Is.EqualTo(middle));
            Assert.That(operation.Apply(long.MinValue, long.MaxValue, -1f), Is.EqualTo(long.MinValue));
            Assert.That(operation.Apply(long.MinValue, long.MaxValue, 2f), Is.EqualTo(long.MaxValue));
            Assert.That(operation.Apply(0, 1, .5f), Is.EqualTo(0));
            Assert.That(operation.Apply(1, 2, .5f), Is.EqualTo(2));
        }

        [Test]
        public void IntegerVectorAndRectInterpolationKeepEndpointsAndClampExtrapolation() {
            var integer = (IInterpolation<int>)new IntOperations();
            Assert.That(integer.Apply(int.MinValue, int.MaxValue, 0f), Is.EqualTo(int.MinValue));
            Assert.That(integer.Apply(int.MinValue, int.MaxValue, 1f), Is.EqualTo(int.MaxValue));
            Assert.That(integer.Apply(int.MinValue, int.MaxValue, .5f), Is.EqualTo(0));
            Assert.That(integer.Apply(int.MinValue, int.MaxValue, -1f), Is.EqualTo(int.MinValue));
            Assert.That(integer.Apply(int.MinValue, int.MaxValue, 2f), Is.EqualTo(int.MaxValue));
            Assert.That(integer.Apply(16777217, 16777219, 0f), Is.EqualTo(16777217));
            Assert.That(integer.Apply(16777217, 16777219, .5f), Is.EqualTo(16777218));
            var a = new Vector2Int(int.MinValue, 16777217);
            var b = new Vector2Int(int.MaxValue, 16777219);
            var vector2 = (IInterpolation<Vector2Int>)new Vector2IntOperations();
            Assert.That(vector2.Apply(a, b, 0f), Is.EqualTo(a));
            Assert.That(vector2.Apply(a, b, 1f), Is.EqualTo(b));
            Assert.That(vector2.Apply(a, b, .5f), Is.EqualTo(new Vector2Int(0, 16777218)));
            Assert.That(vector2.Apply(a, b, 2f).x, Is.EqualTo(int.MaxValue));
            var c = new Vector3Int(a.x, a.y, int.MaxValue);
            var d = new Vector3Int(b.x, b.y, int.MinValue);
            var vector3 = (IInterpolation<Vector3Int>)new Vector3IntOperations();
            Assert.That(vector3.Apply(c, d, 0f), Is.EqualTo(c));
            Assert.That(vector3.Apply(c, d, 1f), Is.EqualTo(d));
            Assert.That(vector3.Apply(c, d, .5f), Is.EqualTo(new Vector3Int(0, 16777218, 0)));
            Assert.That(vector3.Apply(c, d, 2f).z, Is.EqualTo(int.MinValue));
            var rectA = new RectInt(int.MinValue, 16777217, int.MaxValue, int.MinValue);
            var rectB = new RectInt(int.MaxValue, 16777219, int.MinValue, int.MaxValue);
            var rect = (IInterpolation<RectInt>)new RectIntOperations();
            Assert.That(rect.Apply(rectA, rectB, 0f), Is.EqualTo(rectA));
            Assert.That(rect.Apply(rectA, rectB, 1f), Is.EqualTo(rectB));
            Assert.That(rect.Apply(rectA, rectB, .5f), Is.EqualTo(new RectInt(0, 16777218, 0, 0)));
            Assert.That(rect.Apply(rectA, rectB, 2f).width, Is.EqualTo(int.MinValue));
        }

        [Test]
        public void LongInterpolationDoesNotOverflowAndKeepsExactEndpoints() {
            var operation = (IInterpolation<long>)new LongOperations();
            Assert.That(operation.Apply(long.MinValue, long.MaxValue, 0f), Is.EqualTo(long.MinValue));
            Assert.That(operation.Apply(long.MinValue, long.MaxValue, 1f), Is.EqualTo(long.MaxValue));
            Assert.That(operation.Apply(long.MinValue, long.MaxValue, .5f), Is.EqualTo(0L));
            Assert.That(operation.Apply(long.MaxValue, long.MinValue, .5f), Is.EqualTo(0L));
            Assert.That(operation.Apply(16777217L, 16777219L, .5f), Is.EqualTo(16777218L));
        }
    }
}