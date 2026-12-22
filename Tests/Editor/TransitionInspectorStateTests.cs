using System;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    public sealed class TransitionInspectorStateTests {
        private TransitionPriorityList first;
        private TransitionPriorityList second;
        [SetUp] public void Setup() { first = ScriptableObject.CreateInstance<TransitionPriorityList>(); second = ScriptableObject.CreateInstance<TransitionPriorityList>(); }
        [TearDown] public void Teardown() { Object.DestroyImmediate(first); Object.DestroyImmediate(second); }

        [TestCase(false)] [TestCase(true)]
        public void InspectorBrowsingContextIsScopedToItsOwnTree(bool enabled) {
            using var a = PropertyTree.Create(first); using var b = PropertyTree.Create(second); a.UpdateTree(); b.UpdateTree();
            var original = GUI.enabled;
            try {
                GUI.enabled = true;
                Assert.That(TransitionAssetEditor.BrowsingEnabled(a.RootProperty), Is.True);
                using (new TransitionAssetEditor.BrowsingScope(a, enabled)) {
                    Assert.That(TransitionAssetEditor.BrowsingEnabled(a.GetPropertyAtPath(nameof(TransitionPriorityList.priority))), Is.EqualTo(enabled));
                    Assert.That(TransitionAssetEditor.BrowsingEnabled(b.RootProperty), Is.True, "Another inspector/tree must not inherit mutable global state.");
                    using (new TransitionAssetEditor.BrowsingScope(b, false)) {
                        Assert.That(TransitionAssetEditor.BrowsingEnabled(b.RootProperty), Is.False);
                        Assert.That(TransitionAssetEditor.BrowsingEnabled(a.RootProperty), Is.EqualTo(enabled));
                    }
                    Assert.That(TransitionAssetEditor.BrowsingEnabled(b.RootProperty), Is.True);
                }
                Assert.That(TransitionAssetEditor.BrowsingEnabled(a.RootProperty), Is.True);
            } finally { GUI.enabled = original; }
        }

        [TestCase(false, false)] [TestCase(false, true)] [TestCase(true, false)] [TestCase(true, true)]
        public void NestedScopesCannotRaiseTheSameTreePermissionAndUnwindOnException(bool outer, bool inner) {
            using var tree = PropertyTree.Create(first); tree.UpdateTree(); var original = GUI.enabled;
            try {
                GUI.enabled = true;
                using (new TransitionAssetEditor.BrowsingScope(tree, outer)) {
                    Assert.Throws<InvalidOperationException>(() => {
                        using var scope = new TransitionAssetEditor.BrowsingScope(tree, inner);
                        Assert.That(TransitionAssetEditor.BrowsingEnabled(tree.RootProperty), Is.EqualTo(outer && inner));
                        throw new InvalidOperationException("owned-context-unwind");
                    });
                    Assert.That(TransitionAssetEditor.BrowsingEnabled(tree.RootProperty), Is.EqualTo(outer));
                }
                Assert.That(TransitionAssetEditor.BrowsingEnabled(tree.RootProperty), Is.True);
            } finally { GUI.enabled = original; }
        }

        [TestCase(0, false)] [TestCase(1, true)] [TestCase(3, true)]
        public void EmptyPriorityArrowPolicyDoesNotAlterSerializedListOrFoldState(int count, bool arrow) {
            for (var index = 0; index < count; index++) first.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<GameObject>()));
            using var tree = PropertyTree.Create(first); tree.UpdateTree(); var property = tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority));
            var before = EditorJsonUtility.ToJson(first); var old = property.State.Expanded;
            try {
                foreach (var expanded in new[] { false, true }) {
                    property.State.Expanded = expanded;
                    Assert.That(TransitionPriorityDrawer.ShowFoldoutArrow(count), Is.EqualTo(arrow));
                    Assert.That(property.State.Expanded, Is.EqualTo(expanded));
                    Assert.That(first.Priority.Items.Count, Is.EqualTo(count));
                    Assert.That(EditorJsonUtility.ToJson(first), Is.EqualTo(before));
                }
            } finally { property.State.Expanded = old; }
        }
    }
}