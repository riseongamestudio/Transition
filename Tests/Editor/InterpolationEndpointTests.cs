using System.Collections.Generic;
using LitMotion;
using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class InterpolationEndpointTests {
        private static IEnumerable<TestCaseData> Endpoints() {
            yield return Case(new DoubleOperations(), 1e16d, 1d);
            yield return Case(new DoubleOperations(), double.MinValue, double.MaxValue);
            yield return Case(new FloatOperations(), .1f, .3f);
            yield return Case(new FloatOperations(), float.MinValue, float.MaxValue);
            yield return Case(new Vector2Operations(), new Vector2(.1f, 1e16f), new Vector2(.3f, 1f));
            yield return Case(new Vector3Operations(), new Vector3(.1f, 1e16f, -.1f), new Vector3(.3f, 1f, -.3f));
            yield return Case(new Vector4Operations(), new Vector4(.1f, 1e16f, -.1f, -1e16f), new Vector4(.3f, 1f, -.3f, -1f));
            yield return Case(new ColorOperations(), new Color(.1f, 1e16f, -.1f, .1f), new Color(.3f, 1f, -.3f, .3f));
            yield return Case(new RectOperations(), new Rect(.1f, 1e16f, .1f, .1f), new Rect(.3f, 1f, .3f, .3f));
            yield return Case(new BoundsOperations(), new Bounds(new Vector3(.1f, 1e16f, .1f), Vector3.one * .1f), new Bounds(new Vector3(.3f, 1f, .3f), Vector3.one * .3f));
            yield return Case(new QuaternionOperations(), Quaternion.Euler(13f, 27f, 41f), new Quaternion(-1f, 0f, 0f, 0f));
            yield return Case(new IntOperations(), int.MinValue, int.MaxValue);
            yield return Case(new LongOperations(), long.MinValue, long.MaxValue);
            yield return Case(new Vector2IntOperations(), new Vector2Int(int.MinValue, 1), new Vector2Int(int.MaxValue, 3));
            yield return Case(new Vector3IntOperations(), new Vector3Int(int.MinValue, 1, int.MaxValue), new Vector3Int(int.MaxValue, 3, int.MinValue));
            yield return Case(new RectIntOperations(), new RectInt(int.MinValue, 1, int.MaxValue, 3), new RectInt(int.MaxValue, 3, int.MinValue, 1));
            yield return Case(new Color32Operations(), new Color32(0, 1, 127, 255), new Color32(255, 127, 1, 0));

            static TestCaseData Case<V>(IInterpolation<V> operation, V from, V to) {
                return new TestCaseData(operation, from, to);
            }
        }

        [TestCaseSource(nameof(Endpoints))]
        public void BuiltinInterpolationReturnsExactEndpoints<V>(IInterpolation<V> operation, V from, V to) {
            Assert.That(operation.Apply(from, to, 0f).Equals(from), Is.True);
            Assert.That(operation.Apply(from, to, 1f).Equals(to), Is.True);
            Assert.That(operation.Apply(to, from, 0f).Equals(to), Is.True);
            Assert.That(operation.Apply(to, from, 1f).Equals(from), Is.True);
        }

        [TestCase(-.5f)]
        [TestCase(1.5f)]
        public void InterpolationKeepsExtrapolating(float t) {
            Assert.That(((IInterpolation<double>)new DoubleOperations()).Apply(1d, 3d, t), Is.EqualTo(1d + 2d * t));
            Assert.That(((IInterpolation<float>)new FloatOperations()).Apply(1f, 3f, t), Is.EqualTo(1f + 2f * t));
            var a = Vector3.one;
            var b = Vector3.one * 3f;
            Assert.That(((IInterpolation<Vector2>)new Vector2Operations()).Apply(a, b, t).Equals(Vector2.LerpUnclamped(a, b, t)), Is.True);
            Assert.That(((IInterpolation<Vector3>)new Vector3Operations()).Apply(a, b, t).Equals(Vector3.LerpUnclamped(a, b, t)), Is.True);
            Assert.That(((IInterpolation<Vector4>)new Vector4Operations()).Apply(a, b, t).Equals(Vector4.LerpUnclamped(a, b, t)), Is.True);
            var colorA = new Color(1f, 2f, 3f, 4f);
            var colorB = new Color(3f, 4f, 5f, 6f);
            Assert.That(((IInterpolation<Color>)new ColorOperations()).Apply(colorA, colorB, t).Equals(Color.LerpUnclamped(colorA, colorB, t)), Is.True);
            Assert.That(((IInterpolation<Rect>)new RectOperations()).Apply(new Rect(1f, 1f, 1f, 1f), new Rect(3f, 3f, 3f, 3f), t).Equals(new Rect(1f + 2f * t, 1f + 2f * t, 1f + 2f * t, 1f + 2f * t)), Is.True);
            Assert.That(((IInterpolation<Bounds>)new BoundsOperations()).Apply(new Bounds(a, a), new Bounds(b, b), t).Equals(new Bounds(Vector3.LerpUnclamped(a, b, t), Vector3.LerpUnclamped(a, b, t))), Is.True);
            var rotation = Quaternion.Euler(0f, 60f, 0f);
            Assert.That(((IInterpolation<Quaternion>)new QuaternionOperations()).Apply(Quaternion.identity, rotation, t).Equals(Quaternion.SlerpUnclamped(Quaternion.identity, rotation, t)), Is.True);
        }

        [TestCase(.5f)]
        [TestCase(.75f)]
        [TestCase(1f)]
        public void TweenHoldsExactToAfterRange(float t) {
            var source = new TweenSource<object, double>(new ConstantSource<double>(1e16d), new ConstantSource<double>(1d), Ease.Linear, end: .5f);
            Assert.That(source.TryEvaluate(t, null, out var value), Is.True);
            Assert.That(value, Is.EqualTo(1d));
            var floatSource = new TweenSource<object, float>(new ConstantSource<float>(.1f), new ConstantSource<float>(.3f), Ease.Linear, end: .5f);
            Assert.That(floatSource.TryEvaluate(t, null, out var floatValue), Is.True);
            Assert.That(floatValue.Equals(.3f), Is.True);
        }
    }
}