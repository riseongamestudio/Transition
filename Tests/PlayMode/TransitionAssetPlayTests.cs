using System.Collections;
using System.Threading;
using LitMotion;
using NUnit.Framework;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    public sealed class TransitionAssetPlayTests {
        private GameObject one;
        private GameObject two;
        private TransitionSingle asset;

        [SetUp] public void SetUp() {
            one = new GameObject("One"); one.AddComponent<AssetTarget>(); two = new GameObject("Two"); two.AddComponent<AssetTarget>();
            asset = ScriptableObject.CreateInstance<TransitionSingle>(); asset.Set(Payload(4));
        }
        [TearDown] public void TearDown() { Object.DestroyImmediate(one); Object.DestroyImmediate(two); Object.DestroyImmediate(asset); }
        private static TransitionUnboundTarget<AssetTarget> Payload(float amount) => new TransitionUnboundTarget<AssetTarget>().Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(amount), Ease.Linear));

        [UnityTest] public IEnumerator EditingAndSwitchingSourcesTakeEffectOnNextRun() {
            var target = one.GetComponent<AssetTarget>(); var field = new SuppliedTransition<AssetTarget> { Asset = asset };
            field.Custom.Items.Add(TransitionPriorityItem.Inline(Payload(8)));
            using (var old = field.Begin(new[] { target })) { old.Apply(0); Assert.That(target.Value, Is.EqualTo(14)); asset.Set(Payload(6)); old.Apply(.5f); Assert.That(target.Value, Is.EqualTo(12)); yield return null; }
            using (var next = field.Begin(new[] { target })) { next.Apply(0); Assert.That(target.Value, Is.EqualTo(16)); }
            field.Source = TransitionSource.Custom;
            using var custom = field.Begin(new[] { target }); custom.Apply(0); Assert.That(target.Value, Is.EqualTo(18)); yield return null;
        }

        [UnityTest] public IEnumerator TwoTargetsOverlapReverseAndCancelWithoutSharingLinks() {
            var a = one.GetComponent<AssetTarget>(); var b = two.GetComponent<AssetTarget>(); var field = new SuppliedTransition<AssetTarget> { Asset = asset };
            using var cancellation = new CancellationTokenSource(); using var first = field.Begin(new[] { a }, cancellation.Token); using var second = field.Begin(new[] { b });
            first.Apply(0); second.Apply(.5f); yield return null;
            first.Apply(.75f); second.Apply(.25f); Assert.That(a.Value, Is.EqualTo(11)); Assert.That(b.Value, Is.EqualTo(13));
            cancellation.Cancel(); yield return null; Assert.That(a.Value, Is.EqualTo(10)); Assert.That(b.Value, Is.EqualTo(13));
            second.Apply(1); Assert.That(b.Value, Is.EqualTo(10));
        }

        [UnityTest] public IEnumerator AssignedAndSuppliedUseTheSameProgressInBothDirections() {
            var a = one.GetComponent<AssetTarget>(); var b = two.GetComponent<AssetTarget>();
            var assigned = new AssignedTransition { Asset = asset, Target = a }; var supplied = new SuppliedTransition<AssetTarget> { Asset = asset };
            using var first = assigned.Begin(a); using var second = supplied.Begin(new[] { b });
            foreach (var progress in new[] { 0f, .5f, .8f, .4f, 0f, 1f }) { first.Apply(progress); second.Apply(progress); Assert.That(a.Value, Is.EqualTo(b.Value).Within(.00001f)); yield return null; }
        }

        [UnityTest] public IEnumerator PriorityFirstMatchLeavesUnmatchedObjectsUntouched() {
            var a = one.GetComponent<AssetTarget>(); var field = new SuppliedTransition<Object> { Source = TransitionSource.Custom };
            field.Custom.Items.Add(TransitionPriorityItem.FromAsset(asset)); field.Custom.Items.Add(TransitionPriorityItem.Inline(Payload(8)));
            using var run = field.Begin(new Object[] { a, two }); run.Apply(0); Assert.That(a.Value, Is.EqualTo(14)); Assert.That(two.GetComponent<AssetTarget>().Value, Is.EqualTo(10)); yield return null;
        }
    }
}