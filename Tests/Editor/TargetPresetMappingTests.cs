using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class TargetPresetMappingTests {
        [TestCase(false)]
        [TestCase(true)]
        public void PresetPayloadsMapNestedTargetsAndKeepEachOwnersLink(bool unbound) {
            var first = EditorResourcesAttribute.Keep(new GameObject("First")); var a = first.AddComponent<DrawerAuditHost>(); var at = first.AddComponent<AssetTarget>();
            var second = EditorResourcesAttribute.Keep(new GameObject("Second")); var b = second.AddComponent<DrawerAuditHost>(); var bt = second.AddComponent<AssetTarget>();
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); asset.Set(new TransitionUnboundTarget<AssetTarget>());
            var node = new ActiveUseNode(); node.nested.Asset = asset; node.nested.Target = at;
            var roles = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPreset>()); roles.transition.Targets.Add(new TransitionTarget<AssetTarget>(null));
            ((TransitionTarget<AssetTarget>)roles.transition.Targets[0]).Nodes.Add(node);
            var targetPreset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionTargetPreset>()); targetPreset.target = roles.transition.Targets[0];
            a.transition.link = a; b.transition.link = b; a.unbound.link = a; b.unbound.link = b;
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { a, b }));
                Undo.IncrementCurrentGroup();
                if (unbound) {
                    var drawer = new TransitionUnboundTargetDrawer<AssetTarget>(); drawer.Initialize(tree.GetPropertyAtPath(nameof(RiseOn.Transitions.TestFixtures.DrawerAuditHost.unbound)));
                    TransitionUnboundTargetDrawer<AssetTarget>.Apply(drawer, targetPreset);
                    Assert.That(((ActiveUseNode)a.unbound.Nodes[0]).nested.Target, Is.SameAs(at));
                    Assert.That(((ActiveUseNode)b.unbound.Nodes[0]).nested.Target, Is.SameAs(bt));
                    Assert.That(a.unbound.link, Is.SameAs(a)); Assert.That(b.unbound.link, Is.SameAs(b));
                } else {
                    var drawer = new TransitionDrawer(); drawer.Initialize(tree.GetPropertyAtPath(nameof(RiseOn.Transitions.TestFixtures.DrawerAuditHost.transition)));
                    TransitionDrawer.Apply(drawer, roles);
                    Assert.That(((ActiveUseNode)((TransitionTarget<AssetTarget>)a.transition.Targets[0]).Nodes[0]).nested.Target, Is.SameAs(at));
                    Assert.That(((ActiveUseNode)((TransitionTarget<AssetTarget>)b.transition.Targets[0]).Nodes[0]).nested.Target, Is.SameAs(bt));
                    Assert.That(a.transition.link, Is.SameAs(a)); Assert.That(b.transition.link, Is.SameAs(b));
                }
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); tree.UpdateTree();
                Assert.That(a.transition.Targets, Is.Empty); Assert.That(b.transition.Targets, Is.Empty);
                Assert.That(a.unbound.Nodes, Is.Empty); Assert.That(b.unbound.Nodes, Is.Empty);
            } finally {
                Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(asset); Object.DestroyImmediate(roles); Object.DestroyImmediate(targetPreset);
            }

        }

        [Test] public void UnboundPresetRefusesAMissingNestedCounterpartBeforeUndo() {
            var first = EditorResourcesAttribute.Keep(new GameObject("First")); var a = first.AddComponent<DrawerAuditHost>(); var at = first.AddComponent<AssetTarget>();
            var second = EditorResourcesAttribute.Keep(new GameObject("Second")); var b = second.AddComponent<DrawerAuditHost>();
            var preset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionTargetPreset>());
            var node = new ActiveUseNode(); node.nested.Target = at;
            var payload = new TransitionTarget<AssetTarget>(null); payload.Nodes.Add(node); preset.target = payload;
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { a, b }));
                var drawer = new TransitionUnboundTargetDrawer<AssetTarget>(); drawer.Initialize(tree.GetPropertyAtPath(nameof(RiseOn.Transitions.TestFixtures.DrawerAuditHost.unbound)));
                var group = Undo.GetCurrentGroup();
                LogAssert.Expect(LogType.Warning, "Cannot assign transition target: no exact hierarchy and component counterpart under every selected owner. Selection was not changed.");
                TransitionUnboundTargetDrawer<AssetTarget>.Apply(drawer, preset);
                Assert.That(a.unbound.Nodes, Is.Empty); Assert.That(b.unbound.Nodes, Is.Empty); Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group));
            } finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(preset); }
        }
    }
}