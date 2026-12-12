using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class EditorResourceMemoryTests {
        [Test] public void TestActionCleansAnAbandonedIteratorIndependentlyOfItsFinally() {
            Assert.That(EditorResourcesAttribute.current, Is.Not.Null, "The real NUnit test action must own each running test.");
            var owner = ScriptableObject.CreateInstance<TransitionSingle>();
            var previous = EditorResourcesAttribute.current;
            var scope = new ResourceScope(); EditorResourcesAttribute.current = scope;
            SerializedObject serialized = null; GameObject temporary = null;
            var iterator = Abandoned(owner, (value, created) => { serialized = value; temporary = created; });
            try {
                Assert.That(iterator.MoveNext(), Is.True);
                EditorResourcesAttribute.Finish();
                Assert.That(!temporary, Is.True, "The action must clean resources even when UnityTest stops advancing its iterator.");
                Assert.Catch(() => serialized.Update());
            } finally {
                scope.Dispose(); (iterator as IDisposable)?.Dispose();
                EditorResourcesAttribute.current = previous;
                Object.DestroyImmediate(owner);
            }

            static System.Collections.IEnumerator Abandoned(Object owner, Action<SerializedObject, GameObject> capture) {
                var serialized = new SerializedObject(owner);
                using var tree = EditorResourcesAttribute.Tree(serialized);
                var temporary = EditorResourcesAttribute.Keep(new GameObject("Abandoned iterator"));
                try { capture(serialized, temporary); yield return null; }
                finally { if (temporary) Object.DestroyImmediate(temporary); }
            }
        }

        [UnityTest] public IEnumerator RepeatedFixtureDisposesBorrowedSerializedObjectsAndReleasesOwnedObjects() {
            Assert.That(EditorResourcesAttribute.current, Is.Not.Null, "The real NUnit test action must own each running test.");
            var weak = new List<WeakReference>();
            var liveOwner = ScriptableObject.CreateInstance<TransitionSingle>();
            try {
                Cycle(liveOwner);
                yield return null;
                Collect();
                var first = GC.GetTotalMemory(true);
                for (var repeat = 0; repeat < 8; repeat++) weak.AddRange(Cycle(liveOwner));
                yield return null;
                Collect(); var afterFirst = GC.GetTotalMemory(true);
                Assert.That(weak.Count(value => value.IsAlive), Is.Zero, "A completed or abandoned fixture must not pin its trees, SerializedObjects or temporary Editor objects.");
                weak.Clear();
                for (var repeat = 0; repeat < 8; repeat++) weak.AddRange(Cycle(liveOwner));
                yield return null;
                Collect(); var afterSecond = GC.GetTotalMemory(true);
                Assert.That(weak.Count(value => value.IsAlive), Is.Zero);
                Assert.That(afterSecond - afterFirst, Is.LessThan(32L * 1024 * 1024));
                TestContext.WriteLine($"RESOURCE_MEMORY_RESULT first={first} afterFirst={afterFirst} afterSecond={afterSecond}");
            } finally { Object.DestroyImmediate(liveOwner); }

            [MethodImpl(MethodImplOptions.NoInlining)] static WeakReference[] Cycle(Object owner) {
                var scope = new ResourceScope();
                var serialized = new SerializedObject(owner); scope.Own(serialized);
                var tree = PropertyTree.Create(serialized); scope.Own(tree);
                var temporary = new GameObject("Owned test object"); scope.Own(temporary);
                var weak = new[] { new WeakReference(serialized), new WeakReference(tree), new WeakReference(temporary) };
                scope.Dispose();
                Assert.That(!temporary, Is.True, "Test cleanup must destroy its own temporary object.");
                Assert.Catch(() => serialized.Update(), "The borrowed SerializedObject must be disposed while its target is still alive.");
                return weak;
            }
            static void Collect() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        }
    }
}