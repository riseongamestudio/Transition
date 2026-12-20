using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LitMotion;
using NUnit.Framework;
using RiseOn.Core.Editor;
using RiseOn.Transition.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    public sealed class TransitionAssetActionTests {
        string folder;
        string packageAsset;
        Object[] selection;
        [SetUp] public void SetUp() {
            selection = Selection.objects;
            folder = "Assets/TransitionCli-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            packageAsset = "Packages/com.riseon.transition/Tests/Editor/TransitionCliPackage-" + Guid.NewGuid().ToString("N") + ".asset";
        }
        [TearDown] public void TearDown() {
            TransitionAssetAction.beforePersist = null; Selection.objects = selection;
            Undo.ClearAll(); AssetDatabase.DeleteAsset(folder); AssetDatabase.DeleteAsset(packageAsset);
        }
        static ICoreAction Action(string id) { Assert.IsTrue(ProviderRegistry.TryGetAction(id, out var action), id); return action; }
        static ActionPlan Wire(ActionPlan plan) => JsonUtility.FromJson<ActionPlan>(JsonUtility.ToJson(plan));
        static ActionResult Execute(string id, string json) { var action = Action(id); var plan = Wire(action.Preview(json)); return action.Apply(plan, plan.revision); }
        string Create(string name = "Single", TransitionAssetKind kind = TransitionAssetKind.Single, Type type = null) {
            var path = folder + "/" + name + ".asset";
            var input = ActionInput.Serialize(new TransitionCreateInput { path = path, targetType = (type ?? typeof(CanvasGroup)).FullName, kind = kind });
            Assert.AreEqual("applied", Execute(TransitionAssetAction.Create, input).status); return path;
        }
        TransitionSingle Single() => AssetDatabase.LoadAssetAtPath<TransitionSingle>(Create());
        static string Retarget(TransitionAsset asset, Type type, bool loss = false) => ActionInput.Serialize(new TransitionRetargetInput { asset = asset, targetType = type.FullName, allowNodeLoss = loss });
        static string Asset(TransitionAsset asset) => ActionInput.Serialize(new TransitionAssetInput { asset = asset });
        TransitionSingle PackageSingle() {
            var asset = ScriptableObject.CreateInstance<TransitionSingle>();
            asset.name = "Transition CLI package fixture";
            asset.Set(new TransitionUnboundTarget<CanvasGroup>().Add(value => value.alpha, new AdditionModifier<object, float>(new ConstantSource<float>(1), Ease.Linear)));
            AssetDatabase.CreateAsset(asset, packageAsset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return asset;
        }
        static Dictionary<string, string> Files() => new[] { "Assets", "ProjectSettings" }.SelectMany(path => Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            .ToDictionary(path => path.Replace('\\', '/'), path => Convert.ToBase64String(File.ReadAllBytes(path)), StringComparer.OrdinalIgnoreCase);
        static void Same(Dictionary<string, string> before) => CollectionAssert.AreEquivalent(before, Files());
        static void Scope(Dictionary<string, string> before, List<FileChange> allowed) {
            var after = Files();
            foreach (var path in before.Keys.Union(after.Keys).Where(path => before.GetValueOrDefault(path, "") != after.GetValueOrDefault(path, "")))
                Assert.That(allowed.Any(change => change.path == path), Is.True, "Unreviewed write: " + path);
        }
        [TestCase(TransitionAssetAction.Create)] [TestCase(TransitionAssetAction.Duplicate)] [TestCase(TransitionAssetAction.Retarget)]
        [TestCase(TransitionAssetAction.Check)] [TestCase(TransitionAssetAction.Save)]
        public void DiscoveryUsesTypedHeadlessSchema(string id) {
            var action = Action(id); Assert.IsInstanceOf<ITypedCoreAction>(action); Assert.IsTrue(action.Descriptor.headless);
            Assert.AreEqual(id != TransitionAssetAction.Check, action.Descriptor.requiresRequestId);
            Assert.IsFalse(action.Descriptor.requiresRecompile);
            StringAssert.Contains(id == TransitionAssetAction.Create ? "targetType" : "assetPath", action.Descriptor.inputSchema);
        }
        [TestCase("{\"force\":true}")] [TestCase("{\"kind\":3}")]
        [TestCase("{\"path\":\"Assets/X.asset\",\"path\":\"Assets/Y.asset\"}")] [TestCase("[]")] [TestCase("null")]
        public void StrictInputRejectsUndeclaredDuplicateAndCoercedValues(string json) => Assert.Throws<ArgumentException>(() => Action(TransitionAssetAction.Create).Preview(json));
        [TestCase(TransitionAssetKind.Single)] [TestCase(TransitionAssetKind.PriorityList)]
        public void CreateRoundTripsJsonAndWritesOnlyReviewedPathsWithoutSelection(TransitionAssetKind kind) {
            var path = folder + "/Nested/Created.asset";
            var input = ActionInput.Serialize(new TransitionCreateInput { path = path, targetType = typeof(CanvasGroup).FullName, kind = kind });
            var before = Files(); var action = Action(TransitionAssetAction.Create); var plan = Wire(action.Preview(input)); Same(before);
            Assert.IsTrue(plan.changes.Any(change => change.path == path));
            var result = action.Apply(plan, plan.revision); Assert.AreEqual("applied", result.status); Scope(before, plan.changes);
            CollectionAssert.AreEqual(selection, Selection.objects);
            var asset = AssetDatabase.LoadAssetAtPath<TransitionAsset>(path); Assert.AreEqual(typeof(CanvasGroup), asset.TargetType); Assert.IsFalse(EditorUtility.IsDirty(asset));
            Assert.AreEqual("validated", Execute(TransitionAssetAction.Check, Asset(asset)).status);
            var time = File.GetLastWriteTimeUtc(path); Assert.AreEqual("noOp", Execute(TransitionAssetAction.Create, input).status); Assert.AreEqual(time, File.GetLastWriteTimeUtc(path));
        }
        [TestCase("Packages/Test.asset")] [TestCase("Assets/../Escape.asset")] [TestCase("Assets/.hidden/Test.asset")]
        [TestCase("Assets/.. /Escape.asset")] [TestCase("Assets/Test.txt")]
        public void CreationRejectsNonProjectAndAmbiguousPaths(string path) => Assert.Throws<ArgumentException>(() => Action(TransitionAssetAction.Create).Preview(ActionInput.Serialize(new TransitionCreateInput { path = path, targetType = typeof(CanvasGroup).FullName })));
        [Test] public void OccupiedPathAndNonPlayerTargetNeverOverwrite() {
            var path = folder + "/Occupied.asset"; File.WriteAllText(path, "occupied");
            Assert.Throws<InvalidOperationException>(() => Action(TransitionAssetAction.Create).Preview(ActionInput.Serialize(new TransitionCreateInput { path = path, targetType = typeof(CanvasGroup).FullName })));
            Assert.AreEqual("occupied", File.ReadAllText(path));
            Assert.Throws<ArgumentException>(() => Action(TransitionAssetAction.Create).Preview(ActionInput.Serialize(new TransitionCreateInput { path = folder + "/Other.asset", targetType = typeof(EditorWindow).FullName })));
        }
        [Test] public void DuplicatePackageDefinitionIsDetachedPersistentAndIdempotent() {
            var source = PackageSingle(); var sourceJson = EditorJsonUtility.ToJson(source); var path = folder + "/Copy.asset";
            var input = ActionInput.Serialize(new TransitionDuplicateInput { source = source, path = path });
            var before = Files(); var action = Action(TransitionAssetAction.Duplicate); var plan = Wire(action.Preview(input)); Same(before);
            Assert.AreEqual("applied", action.Apply(plan, plan.revision).status); Scope(before, plan.changes);
            var copy = AssetDatabase.LoadAssetAtPath<TransitionSingle>(path); Assert.AreNotSame(((TransitionSingle)source).transition, copy.transition); Debug.Log("SOURCEJSON=" + sourceJson + " COPYJSON=" + EditorJsonUtility.ToJson(copy));
            Assert.AreEqual(sourceJson, EditorJsonUtility.ToJson(source)); Assert.AreEqual("noOp", Execute(TransitionAssetAction.Duplicate, input).status);
            CollectionAssert.AreEqual(selection, Selection.objects);
        }
        [Test] public void CompatibleRetargetKeepsNodesAndUsesTheOfficialEditWithoutModifyingSharedOwners() {
            var asset = AssetDatabase.LoadAssetAtPath<TransitionSingle>(Create(type: typeof(Transform)));
            asset.Set(new TransitionUnboundTarget<Transform>().Add(value => value.localPosition, new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), Ease.Linear)));
            EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
            var other = ScriptableObject.CreateInstance<TransitionSingle>(); other.targetType = asset.targetType; other.transition = asset.transition; AssetDatabase.CreateAsset(other, folder + "/Other.asset");
            var foreignJson = EditorJsonUtility.ToJson(other); var beforeJson = EditorJsonUtility.ToJson(asset); var before = Files();
            var action = Action(TransitionAssetAction.Retarget); var plan = Wire(action.Preview(Retarget(asset, typeof(RectTransform))));
            Same(before); Assert.AreEqual(beforeJson, EditorJsonUtility.ToJson(asset));
            Assert.AreEqual("applied", action.Apply(plan, plan.revision).status); Scope(before, plan.changes);
            Assert.AreEqual(typeof(RectTransform), asset.TargetType); Assert.AreEqual(1, ((TransitionUnboundTarget<RectTransform>)asset.transition).Nodes.Count);
            Assert.AreEqual(foreignJson, EditorJsonUtility.ToJson(other)); Assert.AreNotSame(other.transition, asset.transition);
            var time = File.GetLastWriteTimeUtc(AssetDatabase.GetAssetPath(asset)); Assert.AreEqual("noOp", Execute(TransitionAssetAction.Retarget, Retarget(asset, typeof(RectTransform))).status); Assert.AreEqual(time, File.GetLastWriteTimeUtc(AssetDatabase.GetAssetPath(asset)));
        }
        [Test] public void NodeLossRequiresAnExplicitFreshTypedDecision() {
            var asset = Single(); asset.Set(new TransitionUnboundTarget<CanvasGroup>().Add(value => value.alpha, new MultiplicationModifier<object, float>(new ConstantSource<float>(0), Ease.Linear)));
            EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
            var before = Files(); var action = Action(TransitionAssetAction.Retarget); var plan = Wire(action.Preview(Retarget(asset, typeof(Transform))));
            Assert.IsTrue(plan.warnings.Any(warning => warning.Contains("1 top-level")));
            Assert.AreEqual("needsInput", action.Apply(plan, plan.revision).status); Same(before); Assert.AreEqual(typeof(CanvasGroup), asset.TargetType);
            Assert.AreEqual("applied", Execute(TransitionAssetAction.Retarget, Retarget(asset, typeof(Transform), true)).status);
            Assert.IsEmpty(((TransitionUnboundTarget<Transform>)asset.transition).Nodes);
        }
        [Test] public void ExplicitCheckInspectsEditorDefinitionsAndMissingPayloadCanBeRepaired() {
            var asset = AssetDatabase.LoadAssetAtPath<TransitionSingle>(Create("Editor/Broken")); asset.transition = null; EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
            var before = Files(); var result = Execute(TransitionAssetAction.Check, Asset(asset));
            Assert.AreEqual("needsInput", result.status); Assert.That(result.issuesAfter.issues, Is.Not.Empty); Same(before);
            Assert.AreEqual("applied", Execute(TransitionAssetAction.Retarget, Retarget(asset, typeof(CanvasGroup))).status);
            Assert.AreEqual("validated", Execute(TransitionAssetAction.Check, Asset(asset)).status);
        }
        [Test] public void SavePersistsAuthoredJsonWithoutSavingUnrelatedDirtyAsset() {
            var asset = Single(); var other = ScriptableObject.CreateInstance<TransitionSingle>(); other.Set(new TransitionUnboundTarget<CanvasGroup>()); AssetDatabase.CreateAsset(other, folder + "/Other.asset");
            var otherBytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(other)); other.Set(new TransitionUnboundTarget<Transform>()); EditorUtility.SetDirty(other);
            asset.Set(new TransitionUnboundTarget<Transform>()); EditorUtility.SetDirty(asset);
            Assert.AreEqual("applied", Execute(TransitionAssetAction.Save, Asset(asset)).status); Assert.IsFalse(EditorUtility.IsDirty(asset));
            Assert.IsTrue(EditorUtility.IsDirty(other)); CollectionAssert.AreEqual(otherBytes, File.ReadAllBytes(AssetDatabase.GetAssetPath(other)));
            Assert.AreEqual("noOp", Execute(TransitionAssetAction.Save, Asset(asset)).status);
            EditorUtility.ClearDirty(other);
        }
        [TestCase("authoring")] [TestCase("file")] [TestCase("input")] [TestCase("paths")] [TestCase("revision")]
        public void JsonPlansRejectStaleAndTamperedStateWithoutWrites(string change) {
            var asset = Single(); var action = Action(TransitionAssetAction.Retarget); var plan = Wire(action.Preview(Retarget(asset, typeof(Transform))));
            if (change == "authoring") asset.transition = null;
            if (change == "file") { var path = AssetDatabase.GetAssetPath(asset); var time = File.GetLastWriteTimeUtc(path); var bytes = File.ReadAllBytes(path); bytes[^1] ^= 1; File.WriteAllBytes(path, bytes); File.SetLastWriteTimeUtc(path, time); }
            if (change == "input") plan.inputJson = Retarget(asset, typeof(RectTransform));
            if (change == "paths") plan.changes.RemoveAt(0);
            var before = Files(); Assert.AreEqual("stalePlan", action.Apply(plan, change == "revision" ? "wrong" : plan.revision).status); Same(before);
        }
        [Test] public void PackageRetargetAndSaveAreRefusedBeforeWrites() {
            var asset = PackageSingle();
            Assert.Throws<InvalidOperationException>(() => Action(TransitionAssetAction.Retarget).Preview(Retarget(asset, typeof(Transform))));
            Assert.Throws<InvalidOperationException>(() => Action(TransitionAssetAction.Save).Preview(Asset(asset)));
        }
        [TestCase(true)] [TestCase(false)]
        public void WriteFailureRestoresBytesAndUnappliedAuthoring(bool creating) {
            var asset = creating ? null : Single();
            if (asset != null) { asset.transition = null; EditorUtility.SetDirty(asset); }
            var json = asset != null ? EditorJsonUtility.ToJson(asset) : null; var before = Files();
            var id = creating ? TransitionAssetAction.Create : TransitionAssetAction.Retarget;
            var input = creating ? ActionInput.Serialize(new TransitionCreateInput { path = folder + "/New/Failed.asset", targetType = typeof(CanvasGroup).FullName }) : Retarget(asset, typeof(Transform));
            var action = Action(id); var plan = Wire(action.Preview(input)); TransitionAssetAction.beforePersist = () => throw new IOException("PRIVATE");
            var result = action.Apply(plan, plan.revision); Assert.AreEqual("writeFailed", result.status); StringAssert.DoesNotContain("PRIVATE", result.message); Same(before);
            if (asset != null) { Assert.AreEqual(json, EditorJsonUtility.ToJson(asset)); Assert.IsTrue(EditorUtility.IsDirty(asset)); }
        }
    }
}