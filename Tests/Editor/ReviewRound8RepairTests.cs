
using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class ReviewRound8RepairTests {
        [Test]
        public void RepairUsesExactComponentTypeWhenOwnerTypesDiffer() {
            var sourceRoot = EditorResourcesAttribute.Keep(new GameObject("Source"));
            sourceRoot.AddComponent<DrawerAuditHost>();
            var source = sourceRoot.AddComponent<DrawerAuditHost>();
            var sink = EditorResourcesAttribute.Keep(new GameObject("Sink")).AddComponent<AssetUseHost>();
            var other = sink.gameObject.AddComponent<DrawerAuditHost>();
            var counterpart = sink.gameObject.AddComponent<DrawerAuditHost>();
            var definition = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
            definition.Set(new TransitionUnboundTarget<MonoBehaviour>());
            source.assigned.Asset = definition;
            source.assigned.Target = source;
            Clipboard.Copy(source.assigned, CopyModes.CopyReference);
            sink.assigned = Clipboard.Paste<AssignedTransition>();
            try {
                Assert.That(sink.assigned.Target, Is.SameAs(source));
                Assert.That(TransitionUses.Inspect(sink).Any(issue => issue.FieldPath == nameof(AssetUseHost.assigned)), Is.True);
                var sourceBefore = EditorJsonUtility.ToJson(source);
                TransitionUses.Inspect(sink).Single(issue => issue.FieldPath == nameof(AssetUseHost.assigned)).Fix();
                TestContext.WriteLine($"R8_MIXED_REPAIR actual={sink.assigned.Target.GetType()} exact={counterpart.GetType()}");
                Assert.That(EditorJsonUtility.ToJson(source), Is.EqualTo(sourceBefore));
                Assert.That(sink.assigned.Target, Is.SameAs(counterpart), "Repair uses the exact type and ordinal of the source owner.");
                Assert.That(sink.assigned.Target, Is.Not.SameAs(other));
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(sink.assigned.Target, Is.SameAs(source));
                Undo.PerformRedo();
                Assert.That(sink.assigned.Target, Is.SameAs(counterpart));
            } finally { Clipboard.Clear(); }
        }

        [Test]
        public void RepairPickerCannotOverwriteNewValidTargetsWithSameType() {
            var old = EditorResourcesAttribute.Keep(new GameObject("Foreign")).transform;
            var a = EditorResourcesAttribute.Keep(new GameObject("A")).AddComponent<DrawerAuditHost>();
            var b = EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>();
            var child = EditorResourcesAttribute.Keep(new GameObject("Updated")).transform;
            child.SetParent(a.transform);
            var pair = EditorResourcesAttribute.Keep(new GameObject("Updated")).transform;
            pair.SetParent(b.transform);
            var definition = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
            definition.Set(new TransitionUnboundTarget<Transform>());
            a.assigned.Asset = b.assigned.Asset = definition;
            a.assigned.Target = b.assigned.Target = old;
            Action<Object> pick = null;
            TransitionUseRepair.Repair(new Object[] { a, b }, nameof(DrawerAuditHost.assigned), (_, _, action) => pick = action);
            Assert.That(pick, Is.Not.Null);
            a.assigned.Target = child;
            b.assigned.Target = pair;
            var group = Undo.GetCurrentGroup();
            pick(a.transform);
            TestContext.WriteLine($"R8_STALE_PICKER targets={a.assigned.Target.name},{b.assigned.Target.name}");
            Assert.That(a.assigned.Target, Is.SameAs(child), "The old picker must leave the new target under A intact.");
            Assert.That(b.assigned.Target, Is.SameAs(pair), "The old picker must leave the new target under B intact.");
            Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group));
        }

        [Test]
        public void RepairOfOuterCustomLeavesNestedDormantTargetsIntact() {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")).AddComponent<DrawerAuditHost>();
            var b = EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>();
            var aTarget=a.gameObject.AddComponent<AssetTarget>();
            var bTarget=b.gameObject.AddComponent<AssetTarget>();
            var active=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
            active.Set(new TransitionUnboundTarget<AssetTarget>());
            a.assigned.Source=TransitionSource.Custom;
            var rootTarget=new TransitionTarget<AssetTarget>(aTarget);
            var payload=new ActiveUseNode();
            payload.nested.Asset=active;
            payload.nested.Target=bTarget;
            payload.nested.Custom.Add(a.transform);
            rootTarget.Nodes.Add(payload);
            a.assigned.Custom.Targets.Add(rootTarget);
            Clipboard.Copy(a.assigned, CopyModes.CopyReference);
            b.assigned=Clipboard.Paste<AssignedTransition>();
            try {
                Assert.That(TransitionUses.Inspect(b).Count(issue=>issue.FieldPath==nameof(DrawerAuditHost.assigned)),Is.EqualTo(1));
                TransitionUses.Inspect(b).Single(issue=>issue.FieldPath==nameof(DrawerAuditHost.assigned)).Fix();
                var result=(TransitionTarget<AssetTarget>)b.assigned.Custom.Targets[0];
                Assert.That(result.Target,Is.SameAs(bTarget));
                var nested=((ActiveUseNode)result.Nodes[0]).nested;
                TestContext.WriteLine($"R8_DORMANT_TARGET actual={((TransitionTarget<Transform>)nested.Custom.Targets[0]).Target.name}");
                Assert.That(((TransitionTarget<Transform>)nested.Custom.Targets[0]).Target,Is.SameAs(a.transform),"Repair of the outer active field must leave the nested dormant holder as written.");
            } finally { Clipboard.Clear(); }
        }
    }
}