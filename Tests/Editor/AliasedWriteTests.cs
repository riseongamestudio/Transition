using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class AliasedWriteTests {
        [TestCase(CopyModes.CopyReference, false)] [TestCase(CopyModes.CopyReference, true)]
        [TestCase(CopyModes.ShallowCopy, false)] [TestCase(CopyModes.ShallowCopy, true)]
        public void NodeAndTargetListEditsDetachSharedAncestors(CopyModes mode, bool multi) {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")).AddComponent<DrawerAuditHost>();
            var b = EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>();
            var c = EditorResourcesAttribute.Keep(new GameObject("C")).AddComponent<DrawerAuditHost>();
            a.noneTarget = new TransitionTarget<Transform>(a.transform);
            b.noneTarget = Copy(a.noneTarget, mode); c.noneTarget = Copy(a.noneTarget, mode);
            b.transition = Copy(a.transition, mode); c.transition = Copy(a.transition, mode);
            var owners = multi ? new Object[] { b, c } : new Object[] { b };
            var source = EditorJsonUtility.ToJson(a);
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(owners));
                var node = tree.GetPropertyAtPath(nameof(DrawerAuditHost.noneTarget));
                Undo.IncrementCurrentGroup();
                NodeUtils.Add(node, value => (IUntypedNodes)value, () => new TransitionProperty<Transform, Vector3>(nameof(Transform.localPosition), new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one))));
                tree.ApplyChanges();
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(((TransitionTarget<Transform>)owner.noneTarget).Nodes.Count, Is.EqualTo(1));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(((TransitionTarget<Transform>)owner.noneTarget).Nodes.Count, Is.EqualTo(0));
                Undo.PerformRedo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(((TransitionTarget<Transform>)owner.noneTarget).Nodes.Count, Is.EqualTo(1));
                tree.UpdateTree();
                b.transition = Copy(a.transition, mode); c.transition = Copy(a.transition, mode); tree.UpdateTree();
                var transition = new TransitionDrawer(); transition.Initialize(tree.GetPropertyAtPath(nameof(DrawerAuditHost.transition)));
                Undo.IncrementCurrentGroup(); TransitionDrawer.Add(transition, b.transform, typeof(Transform)); tree.ApplyChanges();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.transition.Targets.Count, Is.EqualTo(1));
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.transition.Targets, Is.Empty);
                Undo.PerformRedo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(((IUntypedTarget)owner.transition.Targets.Single()).Object, Is.SameAs(owner.transform));
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
            } finally { Clipboard.Clear(); Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); Object.DestroyImmediate(c.gameObject); }
        }

        [TestCase(CopyModes.CopyReference, false)] [TestCase(CopyModes.CopyReference, true)]
        [TestCase(CopyModes.ShallowCopy, false)] [TestCase(CopyModes.ShallowCopy, true)]
        public void FieldPickersAndNestedReplacementKeepTheUnselectedSource(CopyModes mode, bool multi) {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")).AddComponent<DrawerAuditHost>();
            var b = EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>();
            var c = EditorResourcesAttribute.Keep(new GameObject("C")).AddComponent<DrawerAuditHost>();
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); asset.Set(new TransitionUnboundTarget<Transform>());
            var otherAsset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); otherAsset.Set(new TransitionUnboundTarget<Transform>());
            a.assigned.Asset = asset; a.assigned.Target = a.transform;
            b.assigned = Copy(a.assigned, mode); c.assigned = Copy(a.assigned, mode);
            b.property = Copy(a.property, mode); c.property = Copy(a.property, mode);
            var owners = multi ? new Object[] { b, c } : new Object[] { b };
            var source = EditorJsonUtility.ToJson(a);
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(owners));
                var field = tree.GetPropertyAtPath(nameof(DrawerAuditHost.assigned));
                TransitionFieldDrawing.AssignAsset(field, otherAsset, true);
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.assigned.Asset, Is.SameAs(otherAsset));
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.assigned.Asset, Is.SameAs(asset));
                Undo.PerformRedo();
                b.assigned = Copy(a.assigned, mode); c.assigned = Copy(a.assigned, mode); tree.UpdateTree();
                TransitionFieldDrawing.SetTarget(field, b.transform);
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.assigned.Target, Is.SameAs(owner.transform));
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.assigned.Target, Is.SameAs(a.transform));
                Undo.PerformRedo(); tree.UpdateTree();
                b.assigned = Copy(a.assigned, mode); c.assigned = Copy(a.assigned, mode); tree.UpdateTree();
                TransitionFieldDrawing.SetSource(field, TransitionSource.Custom);
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.assigned.Source, Is.EqualTo(TransitionSource.Custom));
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.assigned.Source, Is.EqualTo(TransitionSource.Asset));
                Undo.PerformRedo(); tree.UpdateTree();
                b.property = Copy(a.property, mode); c.property = Copy(a.property, mode); tree.UpdateTree();
                var modifier = tree.GetPropertyAtPath(nameof(DrawerAuditHost.property)).Children[nameof(TransitionProperty<Transform, Vector3>.modifier)];
                TransitionAssetEditing.AssignValues(modifier, "Change Transition Value", _ => new BlendModifier<object, Vector3>());
                foreach (var owner in owners.Cast<DrawerAuditHost>()) using (var serialized = EditorResourcesAttribute.Serialized(owner)) Assert.That(serialized.FindProperty(nameof(DrawerAuditHost.property) + "." + nameof(TransitionProperty<Transform, Vector3>.modifier)).managedReferenceValue, Is.TypeOf<BlendModifier<object, Vector3>>());
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.property.modifier, Is.TypeOf<AdditionModifier<object, Vector3>>());
                Undo.PerformRedo();
                foreach (var owner in owners.Cast<DrawerAuditHost>()) Assert.That(owner.property.modifier, Is.TypeOf<BlendModifier<object, Vector3>>());
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(source));
            } finally { Clipboard.Clear(); Object.DestroyImmediate(otherAsset); Object.DestroyImmediate(asset); Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); Object.DestroyImmediate(c.gameObject); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator PriorityEditsDetachSharedItemsAndUndoExactly() {
            var a = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            var b = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            var c = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            a.SetTargetType<AssetTarget>(); b.SetTargetType<AssetTarget>(); c.SetTargetType<AssetTarget>();
            a.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            b.priority = Copy(a.priority, CopyModes.CopyReference); c.priority = Copy(a.priority, CopyModes.ShallowCopy);
            var before = EditorJsonUtility.ToJson(a);
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { b, c }));
            var property = tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority));
            var drawer = property.GetActiveDrawerChain().BakedDrawerArray.OfType<TransitionPriorityDrawer>().Single();
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Tree = tree; window.position = new Rect(40, 80, 340, 500); window.ShowUtility();
            try {
                property.State.Expanded = true;
                for (var tick = 0; tick < 12; tick++) { window.Repaint(); yield return null; }
                TransitionPriorityDrawer.AddItem(drawer);
                for (var tick = 0; tick < 12; tick++) { window.Repaint(); yield return null; }
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(before));
                Assert.That(b.Priority.Items.Count, Is.EqualTo(2)); Assert.That(c.Priority.Items.Count, Is.EqualTo(2));
                Assert.That(b.priority, Is.Not.SameAs(c.priority));
                Assert.That(b.Priority.Items[0], Is.Not.SameAs(c.Priority.Items[0]));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(b.Priority.Items.Count, Is.EqualTo(1)); Assert.That(c.Priority.Items.Count, Is.EqualTo(1));
                Undo.PerformRedo();
                Assert.That(b.Priority.Items.Count, Is.EqualTo(2)); Assert.That(c.Priority.Items.Count, Is.EqualTo(2));
                Assert.That(EditorJsonUtility.ToJson(a), Is.EqualTo(before));
            } finally { window.Tree = null; window.Close(); Clipboard.Clear(); Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(c); }
        }
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator ReferenceDragSingle() => DragSharedTarget(CopyModes.CopyReference, false);
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator ReferenceDragMulti() => DragSharedTarget(CopyModes.CopyReference, true);
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator ShallowDragSingle() => DragSharedTarget(CopyModes.ShallowCopy, false);
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator ShallowDragMulti() => DragSharedTarget(CopyModes.ShallowCopy, true);

        private static System.Collections.IEnumerator DragSharedTarget(CopyModes mode, bool multi) {
            var source = EditorResourcesAttribute.Keep(new GameObject("Unselected source")).AddComponent<DrawerAuditHost>();
            var a = EditorResourcesAttribute.Keep(new GameObject("A")).AddComponent<DrawerAuditHost>(); var at = a.gameObject.AddComponent<MeshRenderer>();
            var b = EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>(); var bt = b.gameObject.AddComponent<SkinnedMeshRenderer>();
            source.noneTarget = new TransitionTarget<Renderer>(null);
            a.noneTarget = Copy(source.noneTarget, mode); b.noneTarget = Copy(source.noneTarget, mode);
            var before = EditorJsonUtility.ToJson(source);
            var owners = multi ? new Object[] { a, b } : new Object[] { a };
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(owners));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<Round4TreeWindow>()); window.Tree = tree; window.Path = nameof(DrawerAuditHost.noneTarget); window.ShowUtility();
            try {
                for (var tick = 0; tick < 16; tick++) { window.Repaint(); yield return null; }
                tree.GetPropertyAtPath(nameof(DrawerAuditHost.noneTarget)).State.Expanded = false;
                for (var tick = 0; tick < 8; tick++) { window.Repaint(); yield return null; }
                DragAndDrop.PrepareStartDrag(); DragAndDrop.objectReferences = new Object[] { a.gameObject };
                var point = new Vector2(280, window.Last.y + 9); Undo.IncrementCurrentGroup();
                window.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = point });
                Assert.That(DragAndDrop.visualMode, Is.EqualTo(DragAndDropVisualMode.Copy));
                window.SendEvent(new Event { type = EventType.DragPerform, mousePosition = point });
                for (var tick = 0; tick < 12; tick++) { window.Repaint(); yield return null; }
                Assert.That(((IUntypedTarget)a.noneTarget).Object, Is.SameAs(at));
                if (multi) Assert.That(((IUntypedTarget)b.noneTarget).Object, Is.SameAs(bt));
                Assert.That(EditorJsonUtility.ToJson(source), Is.EqualTo(before));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); tree.UpdateTree();
                Assert.That(((IUntypedTarget)a.noneTarget).Object, Is.Null);
                if (multi) Assert.That(((IUntypedTarget)b.noneTarget).Object, Is.Null);
                Undo.PerformRedo(); tree.UpdateTree();
                Assert.That(((IUntypedTarget)a.noneTarget).Object, Is.SameAs(at));
                if (multi) Assert.That(((IUntypedTarget)b.noneTarget).Object, Is.SameAs(bt));
                Assert.That(EditorJsonUtility.ToJson(source), Is.EqualTo(before));
            } finally { DragAndDrop.objectReferences = Array.Empty<Object>(); window.Tree = null; window.Close(); Clipboard.Clear(); Object.DestroyImmediate(source.gameObject); Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject); }
        }
        private static T Copy<T>(T value, CopyModes mode) { Clipboard.Copy(value, mode); return Clipboard.Paste<T>(); }
    }
}