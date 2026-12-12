using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class RestStateTests {
        private sealed class Model {
            public int Integer { get; set; }
            public float Value { get; set; }
            public Model Child { get; set; }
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
        public void IdentitySkipsExternalWritesUntilAnActiveContributionReturns() {
            var target = new Model { Value = 10f };
            var slot = TransitionMixer.GetProperty<Model, float>(target, typeof(Model).GetProperty(nameof(Model.Value)));
            var owner = new object();
            var node = new object();
            slot.Submit(target, node, owner, TransitionMix.Affine(1f, 5f));
            TransitionMixer.Release(owner);
            target.Value = 99f;
            slot.Submit(target, node, owner, default);
            Assert.That(target.Value, Is.EqualTo(99f));
            Assert.That(slot.HasContribution, Is.False);
            LogAssert.NoUnexpectedReceived();
            LogAssert.Expect(LogType.Error, new Regex(@"was changed outside RiseOn Transitions after a transition wrote it; the next write of the mix overwrites it\. Use TransitionRest\.Set"));
            slot.Submit(target, node, owner, TransitionMix.Affine(1f, 5f));
            Assert.That(target.Value, Is.EqualTo(15f));
            target.Value = 88f;
            slot.Submit(target, node, owner, TransitionMix.Affine(1f, 5f));
            Assert.That(target.Value, Is.EqualTo(15f));
        }
    }
}