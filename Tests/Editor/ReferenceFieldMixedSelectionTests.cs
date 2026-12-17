using System;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    public sealed class ReferenceFieldMixedSelectionTests {
        [Serializable] public sealed class Value { public int number; }
        public sealed class Host : ScriptableObject {
            [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public object value;
            [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public object other;
        }
        private Host first;
        private Host second;
        [SetUp] public void Setup() { first = ScriptableObject.CreateInstance<Host>(); second = ScriptableObject.CreateInstance<Host>(); }
        [TearDown] public void Teardown() { Undo.ClearUndo(first); Undo.ClearUndo(second); Object.DestroyImmediate(first); Object.DestroyImmediate(second); Clipboard.Clear(); }
        private PropertyTree Tree() { var tree = PropertyTree.Create(new object[] { first, second }); tree.UpdateTree(); return tree; }

        [TestCase(false)] [TestCase(true)]
        public void MixedClearQueuesBothOrdersAndUndoRedoRestoresEveryOwner(bool reverse) {
            first.value = reverse ? new Value { number = 23 } : null;
            second.value = reverse ? null : new Value { number = 23 };
            var before = new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) };
            using var tree = Tree(); var property = tree.GetPropertyAtPath(nameof(Host.value));
            Assert.That(ReferenceFieldUtils.NeedsAssignment(property, null, true), Is.True, "Delete/Backspace intent must examine every selected owner.");
            var pending = new ReferenceFieldUtils.PendingDrop(property, null); var confirmations = 0;
            Assert.That(pending.Apply(property, (_, message) => { confirmations++; Assert.That(message, Does.Contain("1 values")); return true; }), Is.True);
            Assert.That(first.value, Is.Null); Assert.That(second.value, Is.Null); Assert.That(confirmations, Is.EqualTo(1));
            Assert.That(pending.Apply(property, (_, _) => throw new Exception("Consumed request must not confirm again.")), Is.False);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); tree.UpdateTree();
            Assert.That(new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) }, Is.EqualTo(before));
            Undo.PerformRedo(); tree.UpdateTree(); Assert.That(first.value, Is.Null); Assert.That(second.value, Is.Null);
        }

        [Test]
        public void PasteMatchingFirstReferenceStillAssignsAndCopiesEveryOwner() {
            var value = new Value { number = 31 }; first.value = value; second.value = new Value { number = 77 };
            using var tree = Tree(); var property = tree.GetPropertyAtPath(nameof(Host.value));
            Clipboard.Copy(value, CopyModes.CopyReference); Assert.That(Clipboard.CanPaste(property.ValueEntry.BaseValueType), Is.True);
            var pasted = Clipboard.Paste(); Assert.That(pasted, Is.SameAs(value), "Exercise the old same-first-reference no-op branch.");
            Assert.That(ReferenceFieldUtils.NeedsAssignment(property, pasted, true), Is.True);
            Assert.That(new ReferenceFieldUtils.PendingDrop(property, pasted).Apply(property, (_, _) => throw new Exception("Same-type paste must not lose fields.")), Is.True);
            Assert.That(((Value)first.value).number, Is.EqualTo(31)); Assert.That(((Value)second.value).number, Is.EqualTo(31));
            Assert.That(first.value, Is.Not.SameAs(second.value)); Assert.That(first.value, Is.Not.SameAs(value));
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); tree.UpdateTree();
            Assert.That(((Value)first.value).number, Is.EqualTo(31)); Assert.That(((Value)second.value).number, Is.EqualTo(77));
            Undo.PerformRedo(); tree.UpdateTree(); Assert.That(((Value)second.value).number, Is.EqualTo(31));
        }

        [Test]
        public void AllNullClearAndMixedRepaintAreNoOpsWithoutUndoOrConfirmation() {
            using var tree = Tree(); var property = tree.GetPropertyAtPath(nameof(Host.value)); var group = Undo.GetCurrentGroup();
            Assert.That(ReferenceFieldUtils.NeedsAssignment(property, null, true), Is.False);
            second.value = new Value { number = 55 }; tree.UpdateTree();
            var before = new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) };
            Assert.That(ReferenceFieldUtils.NeedsAssignment(property, property.ValueEntry.WeakSmartValue, false), Is.False, "Mixed repaint without assignment intent must not queue a clear.");
            Assert.That(new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) }, Is.EqualTo(before)); Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group));
        }

        [Test]
        public void CancelAndStaleRequestsPreserveMixedSelectionAndUndoGroup() {
            second.value = new Value { number = 12 }; using var tree = Tree(); var property = tree.GetPropertyAtPath(nameof(Host.value));
            var before = new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) }; var group = Undo.GetCurrentGroup();
            Assert.That(new ReferenceFieldUtils.PendingDrop(property, null).Apply(property, (_, _) => false), Is.False);
            Assert.That(new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) }, Is.EqualTo(before)); Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group));
            var pending = new ReferenceFieldUtils.PendingDrop(property, null);
            Assert.That(pending.Apply(tree.GetPropertyAtPath(nameof(Host.other))), Is.False);
            using var replacement = Tree(); Assert.That(pending.Apply(replacement.GetPropertyAtPath(nameof(Host.value))), Is.False);
            second.value = new Value { number = 91 }; tree.UpdateTree();
            Assert.That(pending.Apply(property, (_, _) => throw new Exception("Stale state must be rejected before confirming.")), Is.False);
            Assert.That(first.value, Is.Null); Assert.That(((Value)second.value).number, Is.EqualTo(91)); Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group));
        }

        [Test]
        public void ChangedOwnerSelectionRejectsPendingMixedClear() {
            second.value = new Value { number = 19 }; using var tree = Tree(); var property = tree.GetPropertyAtPath(nameof(Host.value));
            var pending = new ReferenceFieldUtils.PendingDrop(property, null); var third = ScriptableObject.CreateInstance<Host>();
            try {
                using var other = PropertyTree.Create(new object[] { second, third }); other.UpdateTree();
                Assert.That(pending.Apply(other.GetPropertyAtPath(nameof(Host.value))), Is.False); Assert.That(((Value)second.value).number, Is.EqualTo(19)); Assert.That(third.value, Is.Null);
            } finally { Object.DestroyImmediate(third); }
        }


    }
}