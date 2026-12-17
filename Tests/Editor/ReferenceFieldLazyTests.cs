using System;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Tests {
    public sealed class ReferenceFieldLazyTests {
        [Serializable] public sealed class A { public int number = 17; }
        [Serializable] public sealed class B { public string text; }
        public sealed class Fixture : ScriptableObject {
            [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public object value = new A();
            [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public object other = new A();
        }
        private Fixture asset;
        [SetUp] public void SetUp() => asset = ScriptableObject.CreateInstance<Fixture>();
        [TearDown] public void TearDown() { Undo.ClearUndo(asset); UnityEngine.Object.DestroyImmediate(asset); }
        [Test] public void SameTypeDropCopiesFieldsWithoutDestructiveConfirmation() {
            using var tree = PropertyTree.Create(asset); tree.UpdateTree(); var p = tree.GetPropertyAtPath(nameof(Fixture.value));
            var source = new A { number = 83 };
            Assert.That(new ReferenceFieldUtils.PendingDrop(p, source).Apply(p, (_, _) => throw new Exception("No loss")), Is.True);
            Assert.That(((A)asset.value).number, Is.EqualTo(83)); Assert.That(asset.value, Is.Not.SameAs(source));
        }
        [Test] public void TypeChangeAndNoneRequireConfirmationAndCancelPreservesOldValue() {
            using var tree = PropertyTree.Create(asset); tree.UpdateTree(); var p = tree.GetPropertyAtPath(nameof(Fixture.value)); var old = asset.value;
            Assert.That(new ReferenceFieldUtils.PendingDrop(p, new B()).Apply(p, (_, text) => { Assert.That(text, Does.Contain("1 values")); return false; }), Is.False);
            Assert.That(asset.value, Is.SameAs(old));
            Assert.That(new ReferenceFieldUtils.PendingDrop(p, null).Apply(p, (_, _) => true), Is.True); Assert.That(asset.value, Is.Null);
        }
        [Test] public void StaleFieldTreeAndInterveningEditCannotReceiveDrop() {
            using var tree = PropertyTree.Create(asset); tree.UpdateTree(); var p = tree.GetPropertyAtPath(nameof(Fixture.value));
            var pending = new ReferenceFieldUtils.PendingDrop(p, new A());
            Assert.That(pending.Apply(tree.GetPropertyAtPath(nameof(Fixture.other))), Is.False);
            using var another = PropertyTree.Create(asset); another.UpdateTree();
            Assert.That(pending.Apply(another.GetPropertyAtPath(nameof(Fixture.value))), Is.False);
            asset.value = new A(); tree.UpdateTree(); Assert.That(pending.Apply(p), Is.False);
        }
        [Test] public void MultiTargetDropCreatesIndependentCopiesAndOnlyAppliesOnce() {
            var second = ScriptableObject.CreateInstance<Fixture>();
            try {
                using var tree = PropertyTree.Create(new object[] { asset, second }); tree.UpdateTree(); var p = tree.GetPropertyAtPath(nameof(Fixture.value));
                var pending = new ReferenceFieldUtils.PendingDrop(p, new A { number = 39 });
                Assert.That(pending.Apply(p), Is.True); Assert.That(pending.Apply(p), Is.False);
                Assert.That(((A)asset.value).number, Is.EqualTo(39)); Assert.That(((A)second.value).number, Is.EqualTo(39));
                Assert.That(asset.value, Is.Not.SameAs(second.value));
            } finally { Undo.ClearUndo(second); UnityEngine.Object.DestroyImmediate(second); }
        }
        [Test] public void CompleteObjectUndoRedoRestoresFields() {
            using var tree = PropertyTree.Create(asset); tree.UpdateTree(); var p = tree.GetPropertyAtPath(nameof(Fixture.value));
            Assert.That(new ReferenceFieldUtils.PendingDrop(p, new B { text = "changed" }).Apply(p, (_, _) => true), Is.True);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); tree.UpdateTree();
            Assert.That(asset.value, Is.TypeOf<A>()); Assert.That(((A)asset.value).number, Is.EqualTo(17));
            Undo.PerformRedo(); tree.UpdateTree(); Assert.That(((B)asset.value).text, Is.EqualTo("changed"));
        }
    }
}