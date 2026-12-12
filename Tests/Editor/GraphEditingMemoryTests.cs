using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.NoPackFixtures;
using RiseOn.Transitions.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class GraphEditingMemoryTests {
        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void OpaqueSdkOwnerStillProtectsStoredManagedReferenceAliases(int depth) {
            var owner = new GameObject("Selected").AddComponent<DrawerAuditHost>();
            var outside = ScriptableObject.CreateInstance<UnrelatedSdkState>();
            owner.assigned.Source = TransitionSource.Custom; owner.assigned.Custom.Add(owner.transform);
            outside.value = depth is 0 ? owner.assigned : depth is 1 ? owner.assigned.Custom : owner.assigned.Custom.Targets[0];
            var before = EditorJsonUtility.ToJson(outside);
            try {
                using var serialized = new SerializedObject(owner);
                using var tree = PropertyTree.Create(serialized);
                Assert.That(TransitionGraphEditing.Separate(new Object[] { owner }, tree), Does.Contain(owner));
                var selected = depth is 0 ? (object)owner.assigned : depth is 1 ? owner.assigned.Custom : owner.assigned.Custom.Targets[0];
                Assert.That(selected, Is.Not.SameAs(outside.value));
                Assert.That(EditorJsonUtility.ToJson(outside), Is.EqualTo(before), "A dependency-free owner can still store a pack graph through SerializeReference object.");
            } finally { Object.DestroyImmediate(owner.gameObject); Object.DestroyImmediate(outside); }
        }

        [Test] public void OpaqueSelectionDoesNotEmitTreesForOtherSdkOwners() {
            var selected = ScriptableObject.CreateInstance<UnrelatedSdkState>();
            var outside = ScriptableObject.CreateInstance<UnrelatedSdkState>();
            selected.entries = new[] { new UnrelatedSdkState.Entry() }; outside.entries = new[] { new UnrelatedSdkState.Entry() };
            selected.value = new AssignedTransition { Source = TransitionSource.Custom };
            var inspected = 0;
            try {
                TransitionGraphEditing.treeCreated = (value, _) => { if (value == outside) inspected++; };
                using var serialized = new SerializedObject(selected);
                using var tree = PropertyTree.Create(serialized);
                Assert.That(TransitionGraphEditing.Separate(new Object[] { selected }, tree), Is.Empty);
                Assert.That(inspected, Is.Zero, "Sharing an SDK assembly does not make its unrelated generic state part of a pack write.");
            } finally { TransitionGraphEditing.treeCreated = null; Object.DestroyImmediate(selected); Object.DestroyImmediate(outside); }
        }

        [UnityTest] public IEnumerator RepeatedGraphPreparationReleasesTreesAndSkipsUnrelatedSdkState() {
            var owner = new GameObject("Memory owner").AddComponent<DrawerAuditHost>();
            var unrelated = ScriptableObject.CreateInstance<UnrelatedSdkState>();
            unrelated.entries = Enumerable.Range(0, 256).Select(_ => new UnrelatedSdkState.Entry()).ToArray();
            var references = new List<WeakReference>();
            var inspected = new List<Type>();
            try {
                Assert.That(OperationRegistry.Reaches(typeof(UnrelatedSdkState).Assembly, typeof(Transition).Assembly), Is.False,
                    "The control fixture must remain independent of the pack.");
                TransitionGraphEditing.treeCreated = (value, tree) => { references.Add(new WeakReference(tree)); inspected.Add(value.GetType()); };
                Prepare(owner, 2);
                yield return null;
                Collect(); references.Clear(); inspected.Clear();
                var first = GC.GetTotalMemory(true);
                Prepare(owner, 8);
                yield return null;
                Collect();
                var afterFirst = GC.GetTotalMemory(true);
                Assert.That(references.Count, Is.GreaterThan(0), "Observe actual pack-created trees.");
                Assert.That(references.Count(reference => reference.IsAlive), Is.Zero, "Every temporary tree must be released after a fixture batch.");
                Assert.That(inspected.Contains(typeof(UnrelatedSdkState)), Is.False, "Unrelated SDK graphs must not emit Odin inspectors or their cached property metadata.");
                references.Clear(); inspected.Clear();
                Prepare(owner, 8);
                yield return null;
                Collect();
                var afterSecond = GC.GetTotalMemory(true);
                TestContext.WriteLine($"GRAPH_MEMORY_RESULT first={first} afterFirst={afterFirst} afterSecond={afterSecond} temporaryTrees={references.Count}");
                Assert.That(references.Count(reference => reference.IsAlive), Is.Zero);
                Assert.That(inspected.Contains(typeof(UnrelatedSdkState)), Is.False);
                Assert.That(afterSecond - afterFirst, Is.LessThan(32L * 1024 * 1024), "A repeated fixture keeps bounded managed memory after owned temporary trees are disposed.");
            } finally {
                TransitionGraphEditing.treeCreated = null;
                Object.DestroyImmediate(owner.gameObject); Object.DestroyImmediate(unrelated);
            }

            [MethodImpl(MethodImplOptions.NoInlining)] static void Prepare(DrawerAuditHost owner, int count) {
                for (var repeat = 0; repeat < count; repeat++) TransitionGraphEditing.Separate(new Object[] { owner });
            }
            static void Collect() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        }
    }
}