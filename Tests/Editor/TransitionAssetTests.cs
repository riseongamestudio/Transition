using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using LitMotion;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class TransitionAssetTests {
        private readonly List<Object> owned = new();
        private const string Folder = "Assets/TransitionAssetTests";

        [SetUp] public void SetUp() { TransitionMixer.Clear(); if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "TransitionAssetTests"); }
        [TearDown] public void TearDown() { TransitionMixer.Clear(); foreach (var value in owned.Where(value => value)) Object.DestroyImmediate(value); owned.Clear(); AssetDatabase.DeleteAsset(Folder); }

        private T Keep<T>(T value) where T : Object { owned.Add(value); return value; }
        private AssetTarget Target(string name = "Target") => Keep(EditorResourcesAttribute.Keep(new GameObject(name))).AddComponent<AssetTarget>();
        private TransitionSingle Single(float amount = 4) {
            var asset = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()));
            asset.name = "Fade";
            asset.Set(Payload<AssetTarget>(amount));
            return asset;
        }
        private static TransitionUnboundTarget<T> Payload<T>(float amount) where T : class => new TransitionUnboundTarget<T>().Add<float>(value => ((IAssetTarget)value).Value, new AdditionModifier<object, float>(new ConstantSource<float>(amount), Ease.Linear));

        [Test] public void SerializedWalkSkipsBulkScalarsButKeepsNestedAndCyclicTransitionFields() {
            var host = Keep(ScriptableObject.CreateInstance<SerializedWalkHost>());
            host.bytes = new byte[100000]; host.samples = new float[10000]; host.labels = new[] { "one", "two" };
            host.boxes = new[] { new SerializedWalkHost.Box() };
            var node = new SerializedWalkHost.Node(); node.next = node; host.nodes = new[] { node, node };
            var paths = TransitionUses.Fields(host).Select(field => field.Path).ToArray();
            Assert.That(paths.Length, Is.EqualTo(2));
            Assert.That(paths, Does.Contain("boxes.Array.data[0].field").And.Contain("nodes.Array.data[0].field"));
            using var serialized = new SerializedObject(host);
            using var property = serialized.GetIterator();
            var visits = 0; var enter = true;
            while (property.Next(enter)) {
                enter = PlayerGraph.EnterChildren(property);
                if (property.propertyType is SerializedPropertyType.ManagedReference) enter = false;
                Assert.That(++visits, Is.LessThan(100), "Scalar payload size must not determine graph visits.");
            }
        }

        [Test] [RequiresFixtureProject] public void ScalarPruningKeepsObjectReferenceArraysAndLinkerMemberDiscovery() {
            var host = Keep(ScriptableObject.CreateInstance<SerializedWalkHost>());
            var linked = Keep(ScriptableObject.CreateInstance<SerializedWalkHost>());
            host.bytes = new byte[100000]; host.linkedObjects = new Object[] { linked }; linked.linkedObjects = new Object[] { host };
            linked.payload = new TransitionProperty<Transform, Vector3>("localPosition", new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), Ease.Linear));
            Assert.That(PlayerGraph.Objects(new[] { host }, true).ToArray(), Is.EquivalentTo(new[] { host, linked }));
            EditorResourcesAttribute.CreateAsset(host, Folder + "/Bulk.asset"); owned.Remove(host);
            AssetDatabase.AddObjectToAsset(linked, host); owned.Remove(linked); AssetDatabase.SaveAssets();
            var members = LinkerAssets.ReadMembers(new[] { Folder + "/Bulk.asset" });
            Assert.That(members.Any(member => member.Name == "localPosition" && member.DeclaringType == typeof(Transform)), Is.True);
        }

        [TestCase(TransitionSource.Asset, 14)]
        [TestCase(TransitionSource.Custom, 18)]
        public void AssignedReadsOnlyTheSelectedSource(TransitionSource source, float expected) {
            var target = Target();
            var field = new AssignedTransition { Asset = Single(), Target = target, Source = source };
            field.Custom.Add(target).Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(8), Ease.Linear));
            using var run = field.Begin(target); run.Apply(0);
            Assert.That(target.Value, Is.EqualTo(expected));
            run.Apply(1); Assert.That(target.Value, Is.EqualTo(10));
        }

        [TestCase(TransitionSource.Asset, 14)]
        [TestCase(TransitionSource.Custom, 18)]
        public void SuppliedReadsOnlyTheSelectedSource(TransitionSource source, float expected) {
            var target = Target();
            var field = new SuppliedTransition<AssetTarget> { Asset = Single(), Source = source };
            field.Custom.Items.Add(TransitionPriorityItem.Inline(Payload<AssetTarget>(8)));
            using var run = field.Begin(new[] { target }); run.Apply(0);
            Assert.That(target.Value, Is.EqualTo(expected));
        }

        [Test] public void EditingAnAssetChangesEveryUseOnTheNextRun() {
            var a = Target("A"); var b = Target("B"); var asset = Single();
            var first = new SuppliedTransition<AssetTarget> { Asset = asset }; var second = new SuppliedTransition<AssetTarget> { Asset = asset };
            using (var old = first.Begin(new[] { a })) {
                asset.Set(Payload<AssetTarget>(8));
                old.Apply(0); Assert.That(a.Value, Is.EqualTo(14), "A run keeps its initial definition.");
            }
            using var one = first.Begin(new[] { a }); using var two = second.Begin(new[] { b });
            one.Apply(0); two.Apply(0);
            Assert.That(a.Value, Is.EqualTo(18)); Assert.That(b.Value, Is.EqualTo(18));
        }

        [Test] public void SharedAssetRunsOverlapReverseAndCancelIndependently() {
            var a = Target("A"); var b = Target("B"); var asset = Single();
            var field = new SuppliedTransition<AssetTarget> { Asset = asset };
            using var cancellation = new CancellationTokenSource();
            using var one = field.Begin(new[] { a }, cancellation.Token); using var two = field.Begin(new[] { b });
            one.Apply(0); two.Apply(.5f); Assert.That(a.Value, Is.EqualTo(14)); Assert.That(b.Value, Is.EqualTo(12));
            one.Apply(.75f); two.Apply(.25f); Assert.That(a.Value, Is.EqualTo(11)); Assert.That(b.Value, Is.EqualTo(13));
            cancellation.Cancel(); Assert.That(a.Value, Is.EqualTo(10)); Assert.That(b.Value, Is.EqualTo(13));
            two.Apply(1); Assert.That(b.Value, Is.EqualTo(10));
            using var overlap = field.Begin(new[] { a }); using var overlap2 = field.Begin(new[] { a });
            overlap.Apply(.5f); overlap2.Apply(.5f); Assert.That(a.Value, Is.EqualTo(14));
            overlap.Dispose(); Assert.That(a.Value, Is.EqualTo(12));
        }

        [Test] public void PriorityUsesTheFirstMatchingTypeAndLeavesUnmatchedObjectsAlone() {
            var target = Target(); var unmatched = Keep(EditorResourcesAttribute.Keep(new GameObject("Unmatched")));
            var list = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>())); list.SetTargetType<Object>();
            list.Priority.Items.Add(TransitionPriorityItem.Inline(Payload<IAssetTarget>(4)));
            list.Priority.Items.Add(TransitionPriorityItem.Inline(Payload<AssetTarget>(8)));
            var field = new SuppliedTransition<Object> { Asset = list };
            using var run = field.Begin(new Object[] { target, unmatched }); run.Apply(0);
            Assert.That(target.Value, Is.EqualTo(14)); Assert.That(unmatched.name, Is.EqualTo("Unmatched"));
            Assert.That(TransitionAssetEditing.ItemWarning(list.Priority, 1, typeof(Object)), Does.Contain("shadowed"));
            Assert.That(TransitionAssetEditing.ItemWarning(list.Priority, 0, typeof(AssetTarget)), Does.Contain("never apply"));
        }

        [Test] public void PriorityAssetItemFollowsItsSingleAndSwitchingRetainsBothDefinitions() {
            var target = Target(); var single = Single();
            var list = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>())); list.SetTargetType<AssetTarget>();
            var item = TransitionPriorityItem.Inline(Payload<AssetTarget>(8)); item.Asset = single; item.Source = TransitionItemSource.Asset; list.Priority.Items.Add(item);
            var field = new SuppliedTransition<AssetTarget> { Asset = list };
            using (var run = field.Begin(new[] { target })) { run.Apply(0); Assert.That(target.Value, Is.EqualTo(14)); }
            single.Set(Payload<AssetTarget>(6));
            using (var run = field.Begin(new[] { target })) { run.Apply(0); Assert.That(target.Value, Is.EqualTo(16)); }
            item.Source = TransitionItemSource.Inline;
            using var inline = field.Begin(new[] { target }); inline.Apply(0); Assert.That(target.Value, Is.EqualTo(18));
        }

        [Test] public void BrokenUseNeverSubstitutesCustomAndReportsOnce() {
            var target = Target(); var field = new AssignedTransition { Source = TransitionSource.Asset, Target = target };
            field.Custom.Add(target).Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(8), Ease.Linear));
            LogAssert.Expect(LogType.Error, new Regex("Missing Single asset"));
            using var one = field.Begin(target); using var two = field.Begin(target); one.Apply(0); two.Apply(0);
            Assert.That(target.Value, Is.EqualTo(10)); LogAssert.NoUnexpectedReceived();
        }

        [Test] public void ValidationRejectsWrongMissingAndOutsideTargets() {
            var target = Target(); var other = Target("Other"); var field = new AssignedTransition { Asset = Single() };
            Assert.That(field.Validate(target), Does.Contain("Missing assigned"));
            field.Target = target.gameObject; Assert.That(field.Validate(target), Does.Contain("not AssetTarget"));
            field.Target = other; Assert.That(field.Validate(target), Does.Contain("outside"));
            field.Target = target; Assert.That(field.Validate(target), Is.Null);
            field.Asset.targetType = default; Assert.That(field.Validate(target), Does.Contain("cannot be resolved"));
        }

        private static bool InspectorChangeType(TransitionSingle single, Type type, Func<string, string, bool> confirm) {
            var inspector = (TransitionAssetEditor)EditorResourcesAttribute.Keep(UnityEditor.Editor.CreateEditor(single));
            try { return inspector.ChangeType(type, confirm); }
            finally { Object.DestroyImmediate(inspector); }
        }

        [Test] public void TypeChangeKeepsNodesWithoutDialogAndLossyChangeCanBeCanceled() {
            var single = Single(); var asks = 0;
            Assert.That(InspectorChangeType(single, typeof(IAssetTarget), (_, _) => { asks++; return false; }), Is.True);
            Assert.That(asks, Is.Zero); Assert.That(single.transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
            Assert.That(InspectorChangeType(single, typeof(GameObject), (title, message) => { asks++; Assert.That(title, Does.Contain("IAssetTarget → GameObject")); Assert.That(message, Does.Contain("1 nodes")); return false; }), Is.False);
            Assert.That(asks, Is.EqualTo(1)); Assert.That(single.TargetType, Is.EqualTo(typeof(IAssetTarget)));
            Assert.That(InspectorChangeType(single, typeof(GameObject), (_, _) => true), Is.True);
            Assert.That(single.transition.Nodes.Cast<object>(), Is.Empty);
            var field = new AssignedTransition { Asset = single, Target = Target() }; Assert.That(field.Validate(field.Target), Does.Contain("not GameObject"));
        }

        [Serializable] private sealed class ExternalNode : ITransitionNode<Component> {
            public int value = 17;
            public void Apply(Component target, float progress, TransitionContext context) { }
        }

        [Test] public void AssetTypeChangeKeepsCompatibleExternalNodesAndConfirmsIncompatibleOnes() {
            var asset = Single(); var node = new ExternalNode();
            var original = new TransitionUnboundTarget<AssetTarget>(); original.Nodes.Add(node); original.Nodes.Add(null); asset.Set(original);
            var confirms = 0;
            Assert.That(InspectorChangeType(asset, typeof(Component), (_, _) => { confirms++; return false; }), Is.True);
            Assert.That(confirms, Is.Zero); Assert.That(asset.transition.Nodes.Cast<object>().First(), Is.SameAs(node)); Assert.That(node.value, Is.EqualTo(17));
            Assert.That(InspectorChangeType(asset, typeof(GameObject), (_, _) => { confirms++; return false; }), Is.False);
            Assert.That(confirms, Is.EqualTo(1)); Assert.That(asset.TargetType, Is.EqualTo(typeof(Component)));
        }

        [Test] public void TypeChangeIsOneUndoStep() {
            var single = Single(); Undo.IncrementCurrentGroup();
            InspectorChangeType(single, typeof(GameObject), (_, _) => true); Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
            Assert.That(single.TargetType, Is.EqualTo(typeof(AssetTarget))); Assert.That(single.transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
        }

        [Test] public void AssetPickerRejectsWrongKindAndWrongTypeInEveryEntryPoint() {
            var single = Single(); var list = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>())); list.SetTargetType<AssetTarget>();
            Assert.That(TransitionAssetPicker.Compatible(list, typeof(AssetTarget), true), Is.False);
            Assert.That(TransitionAssetPicker.Compatible(single, typeof(GameObject), false), Is.False);
            Assert.That(TransitionAssetPicker.Compatible(single, typeof(AssetTarget), false), Is.True);
            Assert.That(TransitionAssetPicker.Compatible(list, typeof(AssetTarget), false), Is.True);
            EditorResourcesAttribute.CreateAsset(single, Folder + "/Single.asset"); owned.Remove(single);
            Assert.That(TransitionAssetPicker.Choices(typeof(GameObject), false).Any(choice => choice.Value == single), Is.False);
            Assert.That(TransitionAssetPicker.Choices(typeof(AssetTarget), false).Any(choice => choice.Value == single), Is.True);
            Assert.That(TransitionAssetPicker.Choices(typeof(AssetTarget), true).First().Path, Is.EqualTo("None"));
            AssetDatabase.DeleteAsset(Folder + "/Single.asset");
            Assert.That(TransitionAssetPicker.Choices(typeof(AssetTarget), true).All(choice => choice.IsNone || !ReferenceEquals(choice.Value, single)), Is.True, "A cached entry deleted before projectChanged must not be offered.");
        }

        [Test] [RequiresFixtureProject] public void TypePickerExcludesOpenGenericsEditorTypesAndUnusedInterfaces() {
            var types = TransitionAssetEditing.TargetTypes();
            Assert.That(types, Has.Member(typeof(AssetTarget)).And.Member(typeof(IAssetTarget)).And.Member(typeof(IAbstractAssetTarget)));
            Assert.That(types.Any(type => type.ContainsGenericParameters), Is.False);
            Assert.That(types, Has.No.Member(typeof(TransitionAssetTests)).And.No.Member(typeof(IUnusedTransitionContract)));
        }

        [Test] public void TargetPickerIsOwnerFirstAndDropsRequireOneMatchingComponent() {
            var target = Target(); var child = Target("Child"); child.transform.SetParent(target.transform);
            var choices = TransitionAssetPicker.Targets(target, typeof(IAssetTarget)).Where(choice => !choice.IsNone).ToArray();
            Assert.That(choices.Select(choice => choice.Value), Is.EqualTo(new Object[] { target, child }));
            Assert.That(choices[1].Path, Does.Contain("Child").And.Contain("AssetTarget"));
            Assert.That(TransitionFieldDrawing.Preflight(new Object[] { target }, target.gameObject, _ => typeof(IAssetTarget))[0], Is.SameAs(target));
            Assert.That(TransitionFieldDrawing.Preflight(new Object[] { target }, target.gameObject, _ => typeof(Canvas), report: false), Is.Null);
        }

        [Test] public void SerializedScanFindsTheOwnerAndInactiveSourceIsIgnored() {
            var target = Target(); var host = target.gameObject.AddComponent<AssetUseHost>();
            Assert.That(TransitionUses.Inspect(host).Length, Is.EqualTo(2));
            host.assigned.Source = TransitionSource.Custom; host.supplied.Source = TransitionSource.Custom;
            Assert.That(TransitionUses.Inspect(host), Is.Empty);
        }

        [Test] [RequiresFixtureProject] public void MissingAssetIsVisibleToInspectorBuildAndRuntime() {
            var target = Target(); var host = target.gameObject.AddComponent<AssetUseHost>(); var single = Single();
            EditorResourcesAttribute.CreateAsset(single, Folder + "/Deleted.asset"); owned.Remove(single);
            host.assigned.Asset = single; host.assigned.Target = target; host.supplied.Source = TransitionSource.Custom;
            PrefabUtility.SaveAsPrefabAsset(target.gameObject, Folder + "/Use.prefab");
            AssetDatabase.DeleteAsset(Folder + "/Deleted.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Use.prefab");
            var reloaded = prefab.GetComponent<AssetUseHost>();
            Assert.That(TransitionUses.Inspect(reloaded).Single().Message, Does.Contain("Missing Single"));
            Assert.That(TransitionUses.Scan(new[] { Folder + "/Use.prefab" }).Single().Blocking, Is.True);
            using var serialized = EditorResourcesAttribute.Serialized(reloaded); var reference = serialized.FindProperty(nameof(AssetUseHost.assigned) + "." + nameof(AssignedTransition.asset));
            Assert.That(reference.objectReferenceValue, Is.Null);
#if UNITY_6000_7_OR_NEWER
            Assert.That(EntityId.ToULong(reference.objectReferenceEntityIdValue), Is.Not.Zero);
#else
            Assert.That(reference.objectReferenceInstanceIDValue, Is.Not.Zero);
#endif
            LogAssert.Expect(LogType.Error, new Regex("Missing Single asset"));
            using var one = reloaded.assigned.Begin(reloaded); using var two = reloaded.assigned.Begin(reloaded); one.Apply(0); two.Apply(0);
            LogAssert.NoUnexpectedReceived();
        }

        [Test] public void BuildValidationIgnoresEditorOnlyObjectsAndTheirChildren() {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = Keep(EditorResourcesAttribute.Keep(new GameObject("Editor only"))); root.tag = "EditorOnly"; SceneManager.MoveGameObjectToScene(root, scene); root.AddComponent<AssetUseHost>();
            var child = EditorResourcesAttribute.Keep(new GameObject("Child")); child.transform.SetParent(root.transform); child.AddComponent<AssetUseHost>();
            var path = Folder + "/EditorOnly.unity"; EditorSceneManager.SaveScene(scene, path); EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.That(TransitionUses.BuildIssues(new[] { path }), Is.Empty);
        }

        [Test] [RequiresFixtureProject] public void BuildValidationChecksTheActiveUseAndIgnoresTheHiddenBrokenDefinition() {
            var target = Target(); var host = target.gameObject.AddComponent<AssetUseHost>();
            var broken = Single(); broken.targetType = default; EditorResourcesAttribute.CreateAsset(broken, Folder + "/Hidden.asset"); owned.Remove(broken);
            host.assigned.Source = TransitionSource.Custom; host.assigned.Asset = broken; host.supplied.Source = TransitionSource.Custom;
            var path = Folder + "/Hidden.prefab"; PrefabUtility.SaveAsPrefabAsset(target.gameObject, path);
            Assert.That(TransitionUses.BuildIssues(TransitionUses.BuildInputs(new[] { path })), Is.Empty);
            host.assigned.Source = TransitionSource.Asset; PrefabUtility.SaveAsPrefabAsset(target.gameObject, path);
            Assert.That(TransitionUses.BuildIssues(TransitionUses.BuildInputs(new[] { path })).Single().Message, Does.Contain("cannot be resolved"));
        }

        [Test] [RequiresFixtureProject] public void ClosedSceneScanKeepsPersistentPingTargetsAfterClosingItsTemporaryScene() {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var target = Target(); SceneManager.MoveGameObjectToScene(target.gameObject, scene); target.gameObject.AddComponent<AssetUseHost>();
            var path = Folder + "/ClosedUses.unity"; EditorSceneManager.SaveScene(scene, path); EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var count = SceneManager.sceneCount;
            var issues = TransitionUses.Scan(new[] { path }).ToArray();
            Assert.That(issues.Length, Is.EqualTo(2)); Assert.That(SceneManager.sceneCount, Is.EqualTo(count));
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            foreach (var issue in issues) { Assert.That(issue.FieldAsset, Is.SameAs(sceneAsset)); issue.Fix(); Assert.That(Selection.activeObject, Is.SameAs(sceneAsset)); }
        }

        [Test] [RequiresFixtureProject] public void PrefabVariantOverridesOnlyItsOwnAssetAndFindUsesFindsBoth() {
            var target = Target(); var host = target.gameObject.AddComponent<AssetUseHost>();
            var first = Single(); var second = Single(8); EditorResourcesAttribute.CreateAsset(first, Folder + "/First.asset"); owned.Remove(first); EditorResourcesAttribute.CreateAsset(second, Folder + "/Second.asset"); owned.Remove(second);
            host.assigned.Asset = first; host.assigned.Target = target; host.supplied.Source = TransitionSource.Custom;
            var basis = PrefabUtility.SaveAsPrefabAsset(target.gameObject, Folder + "/Base.prefab");
            var instance = Keep((GameObject)PrefabUtility.InstantiatePrefab(basis)); var instanceHost = instance.GetComponent<AssetUseHost>();
            instanceHost.assigned.Asset = second; PrefabUtility.RecordPrefabInstancePropertyModifications(instanceHost);
            var variant = PrefabUtility.SaveAsPrefabAsset(instance, Folder + "/Variant.prefab");
            Assert.That(basis.GetComponent<AssetUseHost>().assigned.Asset, Is.SameAs(first)); Assert.That(variant.GetComponent<AssetUseHost>().assigned.Asset, Is.SameAs(second));
            Assert.That(TransitionUses.Scan(new[] { Folder + "/Base.prefab", Folder + "/Variant.prefab" }, second).Count(), Is.EqualTo(1));
        }

        [Test] public void MissingTypeIdentityIsRetainedAndFailsStrictly() {
            var single = Single();
            using var serialized = EditorResourcesAttribute.Serialized(single);
            var identity = serialized.FindProperty(nameof(TransitionAsset.targetType) + "." + nameof(RiseOn.Serialization.SerType.assemblyName)); identity.stringValue = "Missing.Player.Assembly"; serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(single.TargetType, Is.Null); Assert.That(single.Error, Does.Contain("Missing.Player.Assembly"));
            Assert.That(serialized.FindProperty(nameof(TransitionAsset.targetType) + "." + nameof(RiseOn.Serialization.SerType.localName)).stringValue, Does.Contain("AssetTarget"));
        }

        [Test] public void CustomMissingTargetIsBrokenAndDoesNotApplyOtherTargets() {
            var target = Target(); var field = new AssignedTransition { Source = TransitionSource.Custom };
            field.Custom.Add<AssetTarget>(null); field.Custom.Add(target).Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear));
            LogAssert.Expect(LogType.Error, new Regex("Missing Custom target")); using var run = field.Begin(target); run.Apply(0); Assert.That(target.Value, Is.EqualTo(10));
        }

        [Test] [RequiresFixtureProject] public void BothAssetKindsRoundTripTheirClosedGenericPayloads() {
            var single = Single(); var list = Keep(EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>())); list.SetTargetType<AssetTarget>();
            EditorResourcesAttribute.CreateAsset(single, Folder + "/Single.asset"); owned.Remove(single);
            list.Priority.Items.Add(TransitionPriorityItem.FromAsset(single)); list.Priority.Items.Add(TransitionPriorityItem.Inline(Payload<IAssetTarget>(8)));
            EditorResourcesAttribute.CreateAsset(list, Folder + "/List.asset"); owned.Remove(list); AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Folder + "/List.asset", ImportAssetOptions.ForceUpdate);
            var read = AssetDatabase.LoadAssetAtPath<TransitionPriorityList>(Folder + "/List.asset");
            Assert.That(read.Error, Is.Null); Assert.That(read.Priority.Items[0].Asset, Is.SameAs(single)); Assert.That(read.Priority.Items[1].TargetType, Is.EqualTo(typeof(IAssetTarget)));
            var xml = TransitionLinkerProcessor.BuildLinkXml(Array.Empty<string>(), LinkerAssets.ReadMembers(new[] { Folder + "/List.asset" }), false);
            Assert.That(xml, Does.Contain("TransitionUnboundTarget").And.Contain("AssetTarget"));
        }
    }
}