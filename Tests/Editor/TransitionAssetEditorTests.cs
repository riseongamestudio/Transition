using System;
using System.Collections;
using System.Linq;
using LitMotion;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class TransitionAssetEditorTests {
        private GameObject one;
        private GameObject two;
        private TransitionSingle asset;
        private PropertyTree tree;
        private AssetTestWindow window;
        private const string PackageAsset = "Packages/com.riseon.transition/Tests/Editor/FoldoutTest.asset";

        [SetUp] public void SetUp() {
            one = EditorResourcesAttribute.Keep(new GameObject("One")); one.AddComponent<AssetTarget>(); one.AddComponent<AssetUseHost>();
            two = EditorResourcesAttribute.Keep(new GameObject("Two")); two.AddComponent<AssetTarget>(); two.AddComponent<AssetUseHost>();
            asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); asset.Set(new TransitionUnboundTarget<AssetTarget>().Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
        }
        [TearDown] public void TearDown() {
            if (window) { window.Tree = null; window.Inspector = null; window.Close(); }
            tree?.Dispose(); tree = null;
            Object.DestroyImmediate(one); Object.DestroyImmediate(two);
            if (asset && !AssetDatabase.Contains(asset)) Object.DestroyImmediate(asset);
            AssetDatabase.DeleteAsset(PackageAsset);
        }

        [UnityTest] public IEnumerator MultiObjectAssetSelectionAutoFillsEachOwnerAndUndoesTogether() {
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { one.GetComponent<AssetUseHost>(), two.GetComponent<AssetUseHost>() }));
            Open(tree); yield return Frames();
            Undo.IncrementCurrentGroup(); TransitionFieldDrawing.AssignAsset(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), asset, true);
            yield return Frames();
            var a = one.GetComponent<AssetUseHost>(); var b = two.GetComponent<AssetUseHost>();
            Assert.That(a.assigned.Asset, Is.SameAs(asset)); Assert.That(b.assigned.Asset, Is.SameAs(asset));
            Assert.That(a.assigned.Target, Is.SameAs(one.GetComponent<AssetTarget>())); Assert.That(b.assigned.Target, Is.SameAs(two.GetComponent<AssetTarget>()));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); yield return Frames();
            Assert.That(a.assigned.Asset, Is.Null); Assert.That(b.assigned.Asset, Is.Null); Assert.That(a.assigned.Target, Is.Null); Assert.That(b.assigned.Target, Is.Null);
        }

        [UnityTest] public IEnumerator MultiObjectTargetSelectionMapsTheSameChildUnderEachOwner() {
            var first = EditorResourcesAttribute.Keep(new GameObject("Content")); first.transform.SetParent(one.transform); var a = first.AddComponent<AssetTarget>();
            var second = EditorResourcesAttribute.Keep(new GameObject("Content")); second.transform.SetParent(two.transform); var b = second.AddComponent<AssetTarget>();
            var oneHost = one.GetComponent<AssetUseHost>(); var twoHost = two.GetComponent<AssetUseHost>(); oneHost.assigned.Asset = asset; twoHost.assigned.Asset = asset;
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { oneHost, twoHost })); Open(tree); yield return Frames();
            TransitionFieldDrawing.SetTarget(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), a); yield return Frames();
            Assert.That(oneHost.assigned.Target, Is.SameAs(a)); Assert.That(twoHost.assigned.Target, Is.SameAs(b));
            Assert.That(oneHost.assigned.Validate(oneHost), Is.Null); Assert.That(twoHost.assigned.Validate(twoHost), Is.Null);
        }

        [UnityTest] public IEnumerator SourceSwitchKeepsHiddenDataAndIsOneUndo() {
            var host = one.GetComponent<AssetUseHost>(); host.assigned.Asset = asset; host.assigned.Target = one.GetComponent<AssetTarget>();
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host)); Open(tree); yield return Frames();
            Undo.IncrementCurrentGroup(); TransitionFieldDrawing.SetSource(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), TransitionSource.Custom); yield return Frames();
            Assert.That(host.assigned.Source, Is.EqualTo(TransitionSource.Custom)); Assert.That(host.assigned.Asset, Is.SameAs(asset));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); yield return Frames(); Assert.That(host.assigned.Source, Is.EqualTo(TransitionSource.Asset)); Assert.That(host.assigned.Asset, Is.SameAs(asset));
        }

        [UnityTest] public IEnumerator NoneClearsEverySelectedFieldInOneUndo() {
            var a = one.GetComponent<AssetUseHost>(); var b = two.GetComponent<AssetUseHost>(); a.assigned.Asset = asset; b.assigned.Asset = asset;
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { a, b })); Open(tree); yield return Frames();
            Undo.IncrementCurrentGroup(); TransitionFieldDrawing.AssignAsset(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), null, true); yield return Frames();
            Assert.That(a.assigned.Asset, Is.Null); Assert.That(b.assigned.Asset, Is.Null);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); yield return Frames(); Assert.That(a.assigned.Asset, Is.SameAs(asset)); Assert.That(b.assigned.Asset, Is.SameAs(asset));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AssetTreeExposesManagedPayloadNodeModifierAndSource(bool priority) {
            TransitionAsset inspected = asset;
            if (priority) {
                var list = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
                list.SetTargetType<AssetTarget>();
                list.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>().Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear))));
                inspected = list;
            }
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(inspected));
            tree.UpdateTree();
            var nodes = tree.EnumerateTree(true).Where(property => property.ValueEntry?.WeakSmartValue is TransitionProperty<AssetTarget, float>).ToArray();
            Assert.That(nodes, Has.Length.EqualTo(1), "Odin must expose the serialized Single/inline payload and its managed-reference node.");
            var modifier = nodes[0].Children[nameof(TransitionProperty<object, float>.modifier)];
            Assert.That(modifier, Is.Not.Null, "The node modifier must remain inspectable.");
            Assert.That(modifier.ValueEntry.WeakSmartValue, Is.TypeOf<AdditionModifier<object, float>>());
            var from = modifier.Children["from"];
            Assert.That(from, Is.Not.Null, "The modifier's managed-reference source must remain inspectable.");
            Assert.That(from.ValueEntry.WeakSmartValue, Is.TypeOf<ConstantSource<float>>());
        }

        [UnityTest] public IEnumerator PackageAssetInspectorLocksDataButItsNodeFoldoutStillOpens() {
            EditorResourcesAttribute.CreateAsset(asset, PackageAsset);
            var inspector = EditorResourcesAttribute.Keep(UnityEditor.Editor.CreateEditor(asset)); window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Inspector = inspector;
            window.position = new Rect(40, 80, 340, 500); window.ShowUtility(); yield return Frames();
            Assert.That(TransitionAssetEditing.IsPackage(asset), Is.True);
            var testTree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(asset));
            try {
                var node = testTree.EnumerateTree(true).First(property => property.ValueEntry?.WeakSmartValue is TransitionProperty<AssetTarget, float>);
                RiseOn.Core.Editor.Section.SetExpandedRecursively(node, false);
                window.Inspector = null; window.Tree = testTree; window.ReadOnly = true; window.Focus(); yield return Frames();
                // The public drawer receives a real click with GUI disabled; it alone re-enables the foldout.
                window.FoldProperty = node; window.DrawFoldOnly = true; yield return Frames();
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, alt = true, mousePosition = new Vector2(12, 10) });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, alt = true, mousePosition = new Vector2(12, 10) }); yield return Frames();
                Assert.That(node.State.Expanded, Is.True);
                Assert.That(node.Children[nameof(TransitionProperty<object, float>.modifier)].State.Expanded, Is.True, "Alt+click must propagate through the locked package payload.");
                Assert.That(asset.TargetType, Is.EqualTo(typeof(AssetTarget)));
            } finally { window.Tree = null; window.FoldProperty = null; testTree.Dispose(); Object.DestroyImmediate(inspector); }
        }

        [UnityTest] public IEnumerator DragAndDropRejectsAnIncompatibleAssetWithoutAssigning() {
            var invalid = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); invalid.Set(new TransitionUnboundTarget<GameObject>());
            window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.position = new Rect(40, 80, 340, 200);
            TransitionAsset picked = null;
            window.ExtraDraw = () => TransitionAssetPicker.ObjectField(new Rect(8, 8, 300, 22), null, typeof(TransitionAsset), value => picked = value as TransitionAsset,
                _ => { }, value => value is TransitionAsset candidate && TransitionAssetPicker.Compatible(candidate, typeof(AssetTarget), false) ? candidate : null);
            window.ShowUtility(); yield return Frames();
            try {
                DragAndDrop.PrepareStartDrag(); DragAndDrop.objectReferences = new Object[] { invalid };
                window.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = new Vector2(40, 16) });
                Assert.That(DragAndDrop.visualMode, Is.EqualTo(DragAndDropVisualMode.Rejected));
                window.SendEvent(new Event { type = EventType.DragPerform, mousePosition = new Vector2(40, 16) });
                Assert.That(picked, Is.Null);
                DragAndDrop.objectReferences = new Object[] { asset };
                window.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = new Vector2(40, 16) });
                Assert.That(DragAndDrop.visualMode, Is.EqualTo(DragAndDropVisualMode.Link));
                window.SendEvent(new Event { type = EventType.DragPerform, mousePosition = new Vector2(40, 16) });
                Assert.That(picked, Is.SameAs(asset));
            } finally { DragAndDrop.objectReferences = Array.Empty<Object>(); window.ExtraDraw = null; Object.DestroyImmediate(invalid); }
        }

        [UnityTest] public IEnumerator PriorityInlineStartsCollapsedAndSourceSwitchKeepsBothDefinitions() {
            var list = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>()); list.SetTargetType<AssetTarget>();
            list.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            try {
                tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(list)); Open(tree); yield return Frames();
                var property = tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority) + "." + nameof(TransitionPriority.items)).Children[0];
                Assert.That(property.State.Expanded, Is.False);
                list.Priority.Items[0].Asset = asset; list.Priority.Items[0].Source = TransitionItemSource.Asset; tree.UpdateTree(); yield return Frames();
                list.Priority.Items[0].Source = TransitionItemSource.Inline; tree.UpdateTree(); yield return Frames();
                Assert.That(list.Priority.Items[0].Asset, Is.SameAs(asset)); Assert.That(list.Priority.Items[0].TargetType, Is.EqualTo(typeof(AssetTarget)));
            } finally { if (window) window.Tree = null; tree?.Dispose(); tree = null; Object.DestroyImmediate(list); }
        }

        [UnityTest] public IEnumerator PriorityAddUsesTheLastKindAndSupportsSingleStepUndo() {
            var list = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>()); list.SetTargetType<AssetTarget>();
            list.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            try {
                tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(list)); tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority)).State.Expanded = true; Open(tree); yield return Frames();
                Undo.IncrementCurrentGroup(); window.Focus();
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(328, 12) });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = new Vector2(328, 12) }); yield return Frames();
                Assert.That(list.Priority.Items.Count, Is.EqualTo(2)); Assert.That(list.Priority.Items[1].Source, Is.EqualTo(TransitionItemSource.Inline));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); yield return Frames(); Assert.That(list.Priority.Items.Count, Is.EqualTo(1));
            } finally { if (window) window.Tree = null; tree?.Dispose(); tree = null; Object.DestroyImmediate(list); }
        }

        [Test] public void DuplicateCopiesSelectsAndKeepsThePackageDefinition() {
            EditorResourcesAttribute.CreateAsset(asset, PackageAsset);
            var copy = TransitionAssetEditing.Duplicate(asset);
            try { Assert.That(Selection.activeObject, Is.SameAs(copy)); Assert.That(AssetDatabase.GetAssetPath(copy), Does.StartWith("Assets/Transition/")); Assert.That(copy.TargetType, Is.EqualTo(asset.TargetType)); Assert.That(((TransitionSingle)copy).transition, Is.Not.SameAs(asset.transition)); }
            finally { AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(copy)); }
        }

        [UnityTest] public IEnumerator NewAssetCreationAndAssignmentAreOneUndo() {
            var host = one.GetComponent<AssetUseHost>(); tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host)); Open(tree); yield return Frames();
            Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup();
            var created = TransitionAssetEditing.CreateSingle(typeof(AssetTarget)); var path = AssetDatabase.GetAssetPath(created);
            TransitionFieldDrawing.AssignAsset(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), created, true); Undo.CollapseUndoOperations(group); yield return Frames();
            try { Assert.That(host.assigned.Asset, Is.SameAs(created)); Assert.That(Selection.activeObject, Is.SameAs(created)); Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); yield return Frames(); Assert.That(host.assigned.Asset, Is.Null); }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        private void Open(PropertyTree value) { window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Tree = value; window.position = new Rect(40, 80, 340, 500); window.ShowUtility(); }
        private static IEnumerator Frames() { for (var i = 0; i is < 12; i++) yield return null; }
    }

    internal sealed class AssetTestWindow : EditorWindow {
        internal PropertyTree Tree { get; set; }
        internal UnityEditor.Editor Inspector { get; set; }
        internal InspectorProperty FoldProperty { get; set; }
        internal bool ReadOnly { get; set; }
        internal Action ExtraDraw { get; set; }
        internal bool DrawFoldOnly { get; set; }
        private void OnGUI() {
            if (ExtraDraw is not null) { ExtraDraw(); return; }
            if (Inspector) { Inspector.OnInspectorGUI(); return; }
            if (DrawFoldOnly && FoldProperty is not null) {
                // As the production Inspector draws a package asset.
                using var browsing = new TransitionAssetEditor.BrowsingScope(FoldProperty.Tree, true);
                GUI.enabled = !ReadOnly;
                TransitionHeaderUtils.Draw(FoldProperty, new Rect(0, 0, position.width, 22), new GUIContent("Value"), new GUIContent("float"), EditorStyles.label);
                GUI.enabled = true; return;
            }
            if (Tree is not null) { GUI.enabled = !ReadOnly; Tree.Draw(false); GUI.enabled = true; }
        }
    }
}