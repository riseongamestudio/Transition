using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using RiseOn.Serialization;
using RiseOn.Transition.TestFixtures;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class RunValidityTests {
        private readonly List<Object> owned = new();
        private T Keep<T>(T value) where T : Object { owned.Add(value); return value; }
        private AssetTarget Target() => Keep(EditorResourcesAttribute.Keep(new GameObject("Validity"))).AddComponent<AssetTarget>();
        private TransitionSingle Single() { var asset = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>())); asset.Set(new TransitionUnboundTarget<AssetTarget>()); return asset; }
        [TearDown] public void TearDown() { foreach (var value in owned) if (value) Object.DestroyImmediate(value); owned.Clear(); }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void NonFiniteProgressIsRejected(float progress) {
            Assert.Throws<ArgumentException>(() => new Transition().Apply(progress));
            Assert.Throws<ArgumentException>(() => new TransitionUnboundTarget<GameObject>().Apply(null, progress));
        }

        [TestCase("missing-asset", "Missing Single asset")]
        [TestCase("missing-type", "cannot be resolved")]
        [TestCase("missing-payload", "payload does not match")]
        [TestCase("wrong-payload", "payload does not match")]
        [TestCase("missing-target", "Missing assigned target")]
        [TestCase("wrong-target", "Assigned target is not")]
        [TestCase("outside-target", "outside its owner")]
        [TestCase("missing-custom", "Missing Custom transition")]
        [TestCase("missing-custom-target", "Missing Custom target")]
        [TestCase("wrong-custom-target", "Custom target is not")]
        [TestCase("outside-custom-target", "outside its owner")]
        public void AssignedBrokenUsesAreInvalidAndLogOnce(string kind, string message) {
            var target = Target(); var field = new AssignedTransition { Asset = Single(), Target = target };
            switch (kind) {
                case "missing-asset": field.Asset = null; break;
                case "missing-type": field.Asset.targetType = default; break;
                case "missing-payload": field.Asset.transition = null; break;
                case "wrong-payload": field.Asset.transition = new TransitionUnboundTarget<GameObject>(); break;
                case "missing-target": field.Target = null; break;
                case "wrong-target": field.Target = target.gameObject; break;
                case "outside-target": field.Target = Target(); break;
                case "missing-custom": field.Source = TransitionSource.Custom; field.custom = null; break;
                case "missing-custom-target": field.Source = TransitionSource.Custom; field.Custom.Add<AssetTarget>(null); break;
                case "wrong-custom-target": field.Source = TransitionSource.Custom; field.Custom.Targets.Add(new WrongTarget { Object = target.gameObject }); break;
                case "outside-custom-target": field.Source = TransitionSource.Custom; field.Custom.Add(Target()); break;
            }
            LogAssert.Expect(LogType.Error, new Regex(message));
            using var one = field.Begin(target); using var two = field.Begin(target);
            Assert.That(one.IsValid, Is.False); Assert.That(two.IsValid, Is.False);
            one.Apply(0); two.Apply(1); LogAssert.NoUnexpectedReceived();
        }

        [TestCase("missing-asset", "Missing transition asset")]
        [TestCase("missing-type", "cannot be resolved")]
        [TestCase("missing-payload", "payload does not match")]
        [TestCase("incompatible-type", "cannot accept")]
        [TestCase("missing-custom", "Missing Custom transition")]
        [TestCase("missing-item", "Missing priority item")]
        [TestCase("custom-missing-item", "Missing priority item")]
        [TestCase("missing-item-asset", "Missing Single asset")]
        [TestCase("custom-missing-item-asset", "Missing Single asset")]
        [TestCase("missing-inline-type", "cannot be resolved")]
        [TestCase("custom-missing-inline-type", "cannot be resolved")]
        [TestCase("missing-inline-payload", "Inline payload does not match")]
        [TestCase("custom-missing-inline-payload", "Inline payload does not match")]
        [TestCase("wrong-inline-payload", "Inline payload does not match")]
        [TestCase("custom-wrong-inline-payload", "Inline payload does not match")]
        [TestCase("missing-targets", "Missing supplied targets")]
        [TestCase("null-target", "not a live Unity object")]
        [TestCase("destroyed-target", "not a live Unity object")]
        [TestCase("managed-target", "not a live Unity object")]
        public void SuppliedBrokenUsesAreInvalidAndLogOnce(string kind, string message) {
            var target = Target(); var single = Single(); var field = new SuppliedTransition<object> { Asset = single };
            // Object accepts this field's broad target type; its items can still be narrower.
            var list = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>())); list.SetTargetType<object>();
            list.Priority.Items.Add(TransitionPriorityItem.FromAsset(single)); field.Asset = list;
            IEnumerable<object> targets = new object[] { target };
            if (kind.StartsWith("custom-", StringComparison.Ordinal)) { field.Source = TransitionSource.Custom; field.custom = list.Priority; kind = kind[7..]; }
            switch (kind) {
                case "missing-asset": field.Asset = null; break;
                case "missing-type": list.targetType = default; break;
                case "missing-payload": list.Priority.Items[0].Asset.transition = null; break;
                case "incompatible-type": field.Asset = Single(); break;
                case "missing-custom": field.Source = TransitionSource.Custom; field.custom = null; break;
                case "missing-item": list.Priority.Items.Add(null); break;
                case "missing-item-asset": list.Priority.Items.Add(TransitionPriorityItem.FromAsset(null)); break;
                case "missing-inline-type": list.Priority.Items.Add(new TransitionPriorityItem { source = TransitionItemSource.Inline }); break;
                case "missing-inline-payload": list.Priority.Items.Add(new TransitionPriorityItem { source = TransitionItemSource.Inline, targetType = new SerType(typeof(AssetTarget)) }); break;
                case "wrong-inline-payload": list.Priority.Items.Add(new TransitionPriorityItem { source = TransitionItemSource.Inline, targetType = new SerType(typeof(AssetTarget)), transition = new TransitionUnboundTarget<GameObject>() }); break;
                case "missing-targets": targets = null; break;
                case "null-target": targets = new object[] { target, null }; break;
                case "destroyed-target": var dead = Target(); Object.DestroyImmediate(dead.gameObject); targets = new object[] { target, dead }; break;
                case "managed-target": targets = new object[] { target, new object() }; break;
            }
            LogAssert.Expect(LogType.Error, new Regex(message));
            using var one = field.Begin(targets); using var two = field.Begin(targets);
            Assert.That(one.IsValid, Is.False); Assert.That(two.IsValid, Is.False);
            one.Apply(0); two.Apply(1); LogAssert.NoUnexpectedReceived();
        }

        [TestCase(TransitionSource.Asset)] [TestCase(TransitionSource.Custom)]
        public void ValidDefinitionsStayValidAfterCancellationAndDisposal(TransitionSource source) {
            var target = Target(); var assigned = new AssignedTransition { Source = source, Asset = Single(), Target = target };
            var supplied = new SuppliedTransition<AssetTarget> { Source = source, Asset = assigned.Asset };
            using var cancel = new CancellationTokenSource();
            using var one = assigned.Begin(target, cancel.Token); using var two = supplied.Begin(new[] { target }, cancel.Token);
            Assert.That(one.IsValid && two.IsValid, Is.True, "Empty Custom is a valid definition.");
            cancel.Cancel(); one.Dispose(); two.Dispose(); Assert.That(one.IsValid && two.IsValid, Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase(TransitionSource.Asset)] [TestCase(TransitionSource.Custom)]
        public void UnmatchedAndEmptySuppliedCollectionsAreValid(TransitionSource source) {
            var list = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>())); list.SetTargetType<Object>();
            list.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            var field = new SuppliedTransition<Object> { Source = source, Asset = list };
            field.Custom.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            using var unmatched = field.Begin(new Object[] { Keep(EditorResourcesAttribute.Keep(new GameObject("Unmatched"))) });
            using var empty = field.Begin(Array.Empty<Object>());
            Assert.That(unmatched.IsValid && empty.IsValid, Is.True); LogAssert.NoUnexpectedReceived();
        }

        [Serializable] private sealed class WrongTarget : ITransitionTarget, IUntypedTarget {
            public string Label { get; set; }
            public Type TargetType => typeof(AssetTarget);
            public Object Object { get; set; }
            public Type NodeTarget => TargetType;
            public IEnumerable Nodes => Array.Empty<object>();
            public bool TryAdd(object node) => false;
            public void Apply(float progress, TransitionContext context) { }
            public void ListWrites(ICollection<(object Instance, MemberInfo Member)> writes) { }
        }
    }
}