using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Utils;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class OffsetSourceTests {
        private readonly List<Object> objects = new();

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

        [TestCase(300f, 100f, 1f, 0f, 0f)]
        [TestCase(100f, 300f, 10f, 0f, 0f)]
        [TestCase(400f, 80f, 10f, 35f, 70f)]
        [TestCase(80f, 400f, 2f, -20f, -15f)]
        public void OutOfParentAt45DegreesSeparatesProjectedRects(float width, float height, float scale, float rotation, float restX) {
            var parent = EditorResourcesAttribute.Keep(new GameObject("Parent", typeof(RectTransform)));
            var child = EditorResourcesAttribute.Keep(new GameObject("Child", typeof(RectTransform)));
            try {
                var container = (RectTransform)parent.transform;
                var rect = (RectTransform)child.transform;
                container.sizeDelta = new Vector2(width, height);
                rect.SetParent(container, false);
                rect.anchorMin = rect.anchorMax = new Vector2(.3f, .7f);
                rect.pivot = new Vector2(.2f, .8f);
                rect.sizeDelta = new Vector2(120f, 40f);
                rect.localScale = new Vector3(scale, scale * .7f, 1f);
                rect.localRotation = Quaternion.Euler(0f, 0f, rotation);
                rect.anchoredPosition = new Vector2(restX, 17f);
                var direction = new DirectionExt(45f);
                var source = new OffsetSource(Direction.Custom);
                source.from = direction;
                Assert.That(source.TryEvaluate(0f, rect, out var offset), Is.True);
                Assert.That(Vector2.Angle(offset, Vector2.one), Is.LessThan(.01f));
                TransitionRest.Set(rect, x => x.anchoredPosition, rect.anchoredPosition);
                rect.anchoredPosition += new Vector2(33f, -20f);
                Assert.That(source.TryEvaluate(0f, rect, out var repeated), Is.True);
                Assert.That((repeated - offset).magnitude, Is.LessThan(.001f));
                TransitionRest.TryGet(rect, x => x.anchoredPosition, out Vector2 rest);
                rect.anchoredPosition = rest + offset;
                var corners = new Vector3[4];
                rect.GetWorldCorners(corners);
                var projected = corners.Select(point => container.InverseTransformPoint(point)).ToArray();
                Assert.That(projected.Min(point => point.x) >= container.rect.xMax - .001f || projected.Min(point => point.y) >= container.rect.yMax - .001f, Is.True);
            } finally {
                Object.DestroyImmediate(child);
                Object.DestroyImmediate(parent);
            }
        }

        [TestCase(OffsetSource.Distance.Self, 300f, 100f, 15f)]
        [TestCase(OffsetSource.Distance.Self, 100f, 300f, 45f)]
        [TestCase(OffsetSource.Distance.Self, 600f, 50f, 75f)]
        [TestCase(OffsetSource.Distance.Parent, 300f, 100f, 15f)]
        [TestCase(OffsetSource.Distance.Parent, 100f, 300f, 45f)]
        [TestCase(OffsetSource.Distance.Parent, 600f, 50f, 75f)]
        public void SelfAndParentKeepCustomAngleAcrossAspectRatios(OffsetSource.Distance distance, float width, float height, float angle) {
            var parent = EditorResourcesAttribute.Keep(new GameObject("Parent", typeof(RectTransform)));
            var child = EditorResourcesAttribute.Keep(new GameObject("Child", typeof(RectTransform)));
            try {
                var rect = (RectTransform)child.transform;
                rect.SetParent(parent.transform, false);
                ((RectTransform)parent.transform).sizeDelta = new Vector2(width, height);
                rect.sizeDelta = new Vector2(height, width);
                var direction = new DirectionExt(angle);
                var source = new OffsetSource(Direction.Custom, distance);
                source.from = direction;
                Assert.That(source.TryEvaluate(0f, rect, out var offset), Is.True);
                var unit = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                Assert.That(Vector2.Angle(offset, unit), Is.LessThan(.01f));
                var size = distance is OffsetSource.Distance.Self ? rect.rect.size : ((RectTransform)parent.transform).rect.size;
                Assert.That(Mathf.Max(Mathf.Abs(offset.x) / size.x, Mathf.Abs(offset.y) / size.y), Is.EqualTo(1f).Within(.001f));
            } finally {
                Object.DestroyImmediate(child);
                Object.DestroyImmediate(parent);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OutOfParentEvaluationAllocatesNothingAfterWarmUp(bool hasRest) {
            TransitionMixer.Clear();
            var parent = EditorResourcesAttribute.Keep(new GameObject("Parent", typeof(RectTransform)));
            var child = EditorResourcesAttribute.Keep(new GameObject("Child", typeof(RectTransform)));
            try {
                var container = (RectTransform)parent.transform;
                var rect = (RectTransform)child.transform;
                container.sizeDelta = new Vector2(300f, 200f);
                rect.SetParent(container, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = new Vector2(100f, 50f);
                rect.anchoredPosition = new Vector2(10f, 0f);
                var source = new OffsetSource(Direction.Right, OffsetSource.Distance.OutOfParent);
                var expected = new Vector2(190f, 0f);
                var geometry = new TransitionUnboundTarget<RectTransform>();
                if (hasRest) {
                    geometry.Add(x => x.localRotation, new RotationModifier<object, Quaternion>(new ConstantSource<Quaternion>(Quaternion.identity), LitMotion.Ease.Linear));
                    geometry.Add(x => x.localScale, new MultiplicationModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), LitMotion.Ease.Linear));
                    geometry.Add(x => x.sizeDelta, new AdditionModifier<object, Vector2>(new ConstantSource<Vector2>(Vector2.zero), LitMotion.Ease.Linear));
                    geometry.Apply(rect, 0f);
                    TransitionRest.Set(rect, x => x.anchoredPosition, rect.anchoredPosition);
                    rect.anchoredPosition += new Vector2(30f, 20f);
                }

                var result = Vector2.zero;
                for (var i = 0; i < 1000; i++) source.TryEvaluate(.5f, rect, out result);
                Assert.That(result, Is.EqualTo(expected));
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 10000; i++) source.TryEvaluate(.5f, rect, out result);
                var delta = GC.GetAllocatedBytesForCurrentThread() - allocated;
                Assert.That(delta, Is.EqualTo(0L));
                Assert.That(result, Is.EqualTo(expected));
                GC.KeepAlive(geometry);
            } finally {
                TransitionMixer.Clear();
                Object.DestroyImmediate(child);
                Object.DestroyImmediate(parent);
            }
        }

        [TestCase(OffsetSource.Distance.Self)]
        [TestCase(OffsetSource.Distance.Parent)]
        [TestCase(OffsetSource.Distance.OutOfParent)]
        public void OffsetKeepsCustomAngleOnNonSquareRects(OffsetSource.Distance distance) {
            var parent = EditorResourcesAttribute.Keep(new GameObject("Offset parent", typeof(RectTransform)));
            var child = EditorResourcesAttribute.Keep(new GameObject("Offset child", typeof(RectTransform)));
            objects.Add(parent);
            objects.Add(child);
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent.transform, false);
            ((RectTransform)parent.transform).sizeDelta = new Vector2(300f, 100f);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(120f, 40f);
            var direction = new DirectionExt(30f);
            var source = new OffsetSource(Direction.Custom, distance);
            source.from = direction;

            Assert.That(source.TryEvaluate(0f, rect, out var offset), Is.True);
            Assert.That(offset.magnitude, Is.GreaterThan(0f));
            Assert.That(Vector2.Angle(offset, new Vector2(Mathf.Cos(30f * Mathf.Deg2Rad), Mathf.Sin(30f * Mathf.Deg2Rad))), Is.LessThan(.01f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RepeatedApplyUsesRestPositionScaleRotationAndSize(bool otherGeometry) {
            var parent = EditorResourcesAttribute.Keep(new GameObject("Parent", typeof(RectTransform)));
            var child = EditorResourcesAttribute.Keep(new GameObject("Child", typeof(RectTransform)));
            objects.Add(parent);
            objects.Add(child);
            var container = (RectTransform)parent.transform;
            var rect = (RectTransform)child.transform;
            container.sizeDelta = new Vector2(100f, 100f);
            rect.SetParent(container, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(20f, 20f);
            var root = new TransitionUnboundTarget<RectTransform>();
            root.Add(x => x.anchoredPosition, new AdditionModifier<Component, Vector2>(new OffsetSource(Direction.Right), LitMotion.Ease.Linear));
            root.Add(x => x.localScale, new MultiplicationModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.zero), LitMotion.Ease.Linear));
            if (otherGeometry) {
                root.Add(x => x.localRotation, new RotationModifier<object, Quaternion>(new ConstantSource<Quaternion>(Quaternion.Euler(0f, 0f, 90f)), LitMotion.Ease.Linear));
                root.Add(x => x.sizeDelta, new MultiplicationModifier<object, Vector2>(new ConstantSource<Vector2>(Vector2.zero), LitMotion.Ease.Linear));
            }

            root.Apply(rect, .5f);
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(30f).Within(.001f));
            for (var i = 0; i < 5; i++) {
                root.Apply(rect, .5f);
                Assert.That(rect.anchoredPosition.x, Is.EqualTo(30f).Within(.001f));
            }

            TransitionMixer.Release(root);
            rect.localScale = new Vector3(2f, 1f, 1f);
            rect.localRotation = Quaternion.identity;
            rect.sizeDelta = new Vector2(40f, 20f);
            Assert.That(new OffsetSource(Direction.Right).TryEvaluate(.5f, rect, out var offset), Is.True);
            Assert.That(offset.x, Is.EqualTo(90f).Within(.001f));
        }
    }
}