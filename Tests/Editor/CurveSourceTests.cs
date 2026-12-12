using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class CurveSourceTests {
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
        public void NullCurveReportsOnceAndFails() {
            var source = new CurveSource(null);
            LogAssert.Expect(LogType.Error, "RiseOn Transitions: The Curve source has no curve; its consuming modifier contributes identity.");
            Assert.That(source.TryEvaluate(0f, null, out _), Is.False);
            Assert.That(source.TryEvaluate(1f, null, out _), Is.False);
        }
    }
}