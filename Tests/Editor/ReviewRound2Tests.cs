using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Rendering;
using LitMotion;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class ReviewRound2Tests {
        private const string Folder = "Assets/TransitionRound2Tests";
        private const string Journal = "Library/TransitionsRound2Tests";

        [Test] public void PreloadedAssetsAreIndependentCollectorAndValidationRoots() {
            var previous = PlayerSettings.GetPreloadedAssets();
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var list = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            EditorResourcesAttribute.CreateAsset(list, Folder + "/Preloaded.asset");
            try {
                PlayerSettings.SetPreloadedAssets(new Object[] { list });
                Assert.That(LinkerAssets.Inputs(null), Does.Contain(Folder + "/Preloaded.asset"));
                Assert.That(TransitionUses.BuildInputs(Array.Empty<string>()), Does.Contain(Folder + "/Preloaded.asset"));
                Assert.That(TransitionUses.BuildIssues(TransitionUses.BuildInputs(Array.Empty<string>())).Any(issue => issue.Message.Contains("Preloaded.asset")), Is.True);
            } finally { PlayerSettings.SetPreloadedAssets(previous); AssetDatabase.DeleteAsset(Folder); }
        }

        [TestCase("Resources", "Pascal")] [TestCase("resources", "Lower")] [TestCase("RESOURCES", "Upper")]
        public void ResourceFolderCaseDoesNotOmitIndependentRoots(string folder, string assetName) {
            var path = Folder + "/" + folder + "/Case" + assetName + ".asset";
            Directory.CreateDirectory(Path.GetDirectoryName(path)); AssetDatabase.Refresh();
            var list = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>()); EditorResourcesAttribute.CreateAsset(list, path);
            try {
                Assert.That(Resources.Load<TransitionPriorityList>("Case" + assetName), Is.SameAs(list), "Unity recognizes this resource root.");
                Assert.That(LinkerAssets.Inputs(null), Does.Contain(path));
                Assert.That(TransitionUses.BuildInputs(Array.Empty<string>()), Does.Contain(path));
                Assert.That(TransitionUses.BuildIssues(TransitionUses.BuildInputs(Array.Empty<string>())).Any(issue => issue.Message.Contains(path)), Is.True);
            } finally { AssetDatabase.DeleteAsset(Folder); }
        }

        [TestCase(false)] [TestCase(true)] [RequiresFixtureProject] public void RenderPipelineAndGlobalSettingsUseTheSharedRoots(bool quality) {
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var pipeline = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<SettingsPipeline>()); var global = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<SettingsGlobal>());
            pipeline.transition.Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear));
            EditorResourcesAttribute.CreateAsset(pipeline, Folder + "/Pipeline.asset"); EditorResourcesAttribute.CreateAsset(global, Folder + "/Global.asset");
            var previousDefault = GraphicsSettings.defaultRenderPipeline; var previousQuality = QualitySettings.renderPipeline;
            var previousGlobal = GraphicsSettings.GetSettingsForRenderPipeline<SettingsPipelineRuntime>();
            try {
                if (quality) QualitySettings.renderPipeline = pipeline; else { QualitySettings.renderPipeline = null; GraphicsSettings.defaultRenderPipeline = pipeline; }
                UnityEditor.Rendering.EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset<SettingsPipelineRuntime>(global);
                var inputs = TransitionUses.BuildInputs(Array.Empty<string>());
                Assert.That(inputs, Does.Contain(Folder + "/Pipeline.asset")); Assert.That(inputs, Does.Contain(Folder + "/Global.asset"));
                Assert.That(LinkerAssets.Inputs(null), Does.Contain(Folder + "/Pipeline.asset"));
                Assert.That(LinkerAssets.ReadMembers(new[] { Folder + "/Pipeline.asset" }).Any(member => member.Name is nameof(AssetTarget.Value)), Is.True);
                Assert.That(TransitionUses.BuildIssues(new[] { Folder + "/Global.asset" }), Is.Not.Empty, "The global-settings field has an active missing asset.");
            } finally {
                GraphicsSettings.defaultRenderPipeline = previousDefault; QualitySettings.renderPipeline = previousQuality;
                if (previousGlobal) UnityEditor.Rendering.EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset<SettingsPipelineRuntime>(previousGlobal); else UnityEditor.Rendering.EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset<SettingsPipelineRuntime>(null);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [Test] public void ContentJournalRejectsSaveAsPrefabAssetChangesEvenWhenSceneHashIsUnchanged() {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var scenePath = Folder + "/Scene.unity"; var prefabPath = Folder + "/Dependency.prefab";
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var original = EditorResourcesAttribute.Keep(new GameObject("Dependency"));
                var prefab = PrefabUtility.SaveAsPrefabAsset(original, prefabPath); Object.DestroyImmediate(original);
                PrefabUtility.InstantiatePrefab(prefab); EditorSceneManager.SaveScene(scene, scenePath);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var assets = new HashSet<(MemberInfo Member, string Asset)>();
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, scenePath, null, new HashSet<MemberInfo>(), assets, Journal);
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, scenePath, null, assets, Journal), Is.Not.Null);
                var sceneHash = AssetDatabase.GetAssetDependencyHash(scenePath); var prefabHash = AssetDatabase.GetAssetDependencyHash(prefabPath);
                var root = PrefabUtility.LoadPrefabContents(prefabPath);
                try { EditorResourcesAttribute.Keep(new GameObject("New serialized child")).transform.SetParent(root.transform); PrefabUtility.SaveAsPrefabAsset(root, prefabPath); }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Assert.That(AssetDatabase.GetAssetDependencyHash(prefabPath), Is.Not.EqualTo(prefabHash));
                Assert.That(AssetDatabase.GetAssetDependencyHash(scenePath), Is.EqualTo(sceneHash), "This probe must exercise Unity's unchanged scene hash.");
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, scenePath, null, assets, Journal), Is.Null);
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (setup.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.DeleteAsset(Folder); if (Directory.Exists(Journal)) Directory.Delete(Journal, true);
            }
        }

        [Test] public void SourceChecksumsReadVirtualLocalPackagePathsThroughUnity() {
            const string Path = "Packages/com.riseon.serialization/README.md";
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(Path);
            Assert.That(package, Is.Not.Null);
            Assert.That(package.source, Is.EqualTo(UnityEditor.PackageManager.PackageSource.Local));
            Assert.That(File.Exists(Path), Is.True, "Unity remaps its package paths for managed file reads.");
            var physical = System.IO.Path.Combine(package.resolvedPath, "README.md");
            using var algorithm = System.Security.Cryptography.SHA256.Create();
            using var stream = File.OpenRead(physical);
            var expected = Convert.ToBase64String(algorithm.ComputeHash(stream));
            Assert.That(LinkerSceneCache.Fingerprint(Path), Is.EqualTo(expected));
        }

        [Test] public void JournalRevisionChangesDoNotInvalidateTheOtherBuildOwner() {
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scenePath = Folder + "/Owners.unity";
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, scenePath);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var assets = new HashSet<(MemberInfo Member, string Asset)>();
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, scenePath, null, new HashSet<MemberInfo>(), assets, Journal);
                var before = LinkerSceneCache.InputsFingerprint(scenePath);
                LinkerSceneCache.Prepare(BuildTarget.StandaloneWindows64, new[] { scenePath });
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Assert.That(LinkerSceneCache.InputsFingerprint(scenePath), Is.EqualTo(before));
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, scenePath, null, assets, Journal), Is.Not.Null);
                scene = EditorSceneManager.OpenScene(scenePath); EditorResourcesAttribute.Keep(new GameObject("Source changed")); EditorSceneManager.SaveScene(scene);
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, scenePath, null, assets, Journal), Is.Null);
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (setup.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.DeleteAsset(Folder); if (Directory.Exists(Journal)) Directory.Delete(Journal, true);
            }
        }

        [UnityTest] public IEnumerator PriorityAddEditsEverySelectionAndOneUndoRestoresDifferentCounts() {
            var one = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>()); var two = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            one.SetTargetType<AssetTarget>(); two.SetTargetType<AssetTarget>();
            one.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            two.Priority.Items.Add(TransitionPriorityItem.FromAsset(null)); two.Priority.Items.Add(TransitionPriorityItem.FromAsset(null));
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { one, two }));
            var drawer = tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority)).GetActiveDrawerChain().BakedDrawerArray.OfType<TransitionPriorityDrawer>().Single();
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            window.Tree = tree; window.position = new Rect(40, 80, 340, 500); window.ShowUtility();
            tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority)).State.Expanded = true;
            try {
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Undo.IncrementCurrentGroup();
                TransitionPriorityDrawer.AddItem(drawer);
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Assert.That(one.Priority.Items.Count, Is.EqualTo(2)); Assert.That(two.Priority.Items.Count, Is.EqualTo(3));
                Assert.That(one.Priority.Items[1].Source, Is.EqualTo(TransitionItemSource.Inline));
                Assert.That(two.Priority.Items[2].Source, Is.EqualTo(TransitionItemSource.Asset));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Assert.That(one.Priority.Items.Count, Is.EqualTo(1)); Assert.That(two.Priority.Items.Count, Is.EqualTo(2));
            } finally { window.Tree = null; window.Close(); Object.DestroyImmediate(one); Object.DestroyImmediate(two); }
        }

        [UnityTest] public IEnumerator EveryDrawerRendersTwoObjectsWithDifferentValuesAndCounts() {
            var one = EditorResourcesAttribute.Keep(new GameObject("Drawer one")); var two = EditorResourcesAttribute.Keep(new GameObject("Drawer two"));
            var a = one.AddComponent<DrawerAuditHost>(); var b = two.AddComponent<DrawerAuditHost>();
            var x = one.AddComponent<AssetTarget>(); var y = two.AddComponent<AssetTarget>();
            a.transition.Targets.Add(new TransitionTarget<AssetTarget>(x, "One")); b.transition.Targets.Add(new TransitionTarget<AssetTarget>(y, "Two"));
            a.transition.Targets.Add(null);
            a.unbound.Nodes.Add(new TransitionProperty<AssetTarget, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            b.noneNode = new TransitionProperty<Transform, Vector3>("localPosition", new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), Ease.Linear));
            b.noneTarget = new TransitionTarget<AssetTarget>(y);
            a.assigned.Source = TransitionSource.Custom; b.assigned.Source = TransitionSource.Asset;
            a.supplied.Source = TransitionSource.Custom; b.supplied.Source = TransitionSource.Asset;
            a.supplied.Custom.Items.Add(TransitionPriorityItem.FromAsset(null));
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { a, b }));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Tree = tree; window.position = new Rect(40, 80, 700, 1000); window.ShowUtility();
            try {
                tree.UpdateTree();
                foreach (var path in new[] { nameof(DrawerAuditHost.noneNode), nameof(DrawerAuditHost.noneTarget) }) {
                    var property = tree.GetPropertyAtPath(path);
                    Assert.That(property, Is.Not.Null, $"The mixed fixture must expose {path} to Odin; retain ShowInInspector on its SerializeReference field.");
                    Assert.That(property.BaseValueEntry, Is.Not.Null, $"{path} must have a writable base value entry.");
                    Assert.That(property.BaseValueEntry.ValueCount, Is.EqualTo(2), $"{path} must represent both selected objects.");
                    Assert.That(property.BaseValueEntry.WeakValues[0], Is.Null, $"{path} must retain the first object's empty reference.");
                    Assert.That(property.BaseValueEntry.WeakValues[1], Is.Not.Null, $"{path} must retain the second object's populated reference.");
                }
                RiseOn.Core.Editor.Section.SetExpandedRecursively(tree.RootProperty, true);
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                var drawerTypes = tree.EnumerateTree(true).SelectMany(property => property.GetActiveDrawerChain().BakedDrawerArray).Select(drawer => drawer.GetType()).Select(type => type.IsGenericType ? type.GetGenericTypeDefinition() : type).ToArray();
                foreach (var type in new[] { typeof(TransitionDrawer), typeof(TransitionUnboundTargetDrawer<>), typeof(TransitionTargetDrawer<>), typeof(TransitionBranchDrawer<,>), typeof(TransitionPropertyDrawer<,>), typeof(NoneNodeDrawer<>), typeof(NoneTargetDrawer), typeof(TransitionBlockAttributeDrawer), typeof(EndsAtRestAttributeDrawer), typeof(AssignedTransitionDrawer), typeof(SuppliedTransitionDrawer<>), typeof(TransitionPriorityDrawer) }) Assert.That(drawerTypes, Does.Contain(type), "Every audited drawer must actually be in this mixed tree.");
            } finally { window.Tree = null; window.Close(); Object.DestroyImmediate(one); Object.DestroyImmediate(two); }
        }

        [UnityTest] public IEnumerator TargetTypeReplacementPreservesEachSelectedObjectAndIsOneUndo() {
            var one = EditorResourcesAttribute.Keep(new GameObject("Type one")); var two = EditorResourcesAttribute.Keep(new GameObject("Type two"));
            var a = one.AddComponent<DrawerAuditHost>(); var b = two.AddComponent<DrawerAuditHost>();
            var x = one.AddComponent<AssetTarget>(); var y = two.AddComponent<AssetTarget>();
            foreach (var pair in new[] { (Host: a, Target: x), (Host: b, Target: y) }) {
                var target = new TransitionTarget<AssetTarget>(pair.Target);
                target.Nodes.Add(new TransitionProperty<AssetTarget, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
                pair.Host.transition.Targets.Add(target);
            }
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { a, b }));
            var property = tree.EnumerateTree(true).First(value => value.ValueEntry?.WeakSmartValue is TransitionTarget<AssetTarget>);
            var drawer = property.GetActiveDrawerChain().BakedDrawerArray.OfType<TransitionTargetDrawer<AssetTarget>>().Single();
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Tree = tree; window.position = new Rect(40, 80, 700, 700); window.ShowUtility();
            try {
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Undo.IncrementCurrentGroup(); Assert.That(drawer.ChangeType(typeof(IAssetTarget), x, true), Is.True);
                tree.ApplyChanges();
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Assert.That(a.transition.Targets[0], Is.TypeOf<TransitionTarget<IAssetTarget>>()); Assert.That(b.transition.Targets[0], Is.TypeOf<TransitionTarget<IAssetTarget>>());
                Assert.That(((IUntypedTarget)a.transition.Targets[0]).Object, Is.SameAs(x)); Assert.That(((IUntypedTarget)b.transition.Targets[0]).Object, Is.SameAs(y));
                Assert.That(((IUntypedTarget)a.transition.Targets[0]).Nodes.Cast<object>().Count(), Is.EqualTo(1));
                Assert.That(((IUntypedTarget)b.transition.Targets[0]).Nodes.Cast<object>().Count(), Is.EqualTo(1));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Assert.That(a.transition.Targets[0], Is.TypeOf<TransitionTarget<AssetTarget>>()); Assert.That(b.transition.Targets[0], Is.TypeOf<TransitionTarget<AssetTarget>>());
            } finally { window.Tree = null; window.Close(); Object.DestroyImmediate(one); Object.DestroyImmediate(two); }
        }

        [UnityTest] public IEnumerator DeferredPresetWorkRunsInBothFlattenedCustomDrawers() {
            var go = EditorResourcesAttribute.Keep(new GameObject("Deferred preset")); var host = go.AddComponent<AssetUseHost>();
            host.supplied.Custom.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
            var bound = tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned) + "." + nameof(AssignedTransition.custom));
            var unbound = tree.EnumerateTree(true).First(property => property.ValueEntry?.WeakSmartValue is TransitionUnboundTarget<AssetTarget> && property.Parent?.ValueEntry?.WeakSmartValue is TransitionPriorityItem);
            var drawers = new OdinDrawer[] { new TransitionDrawer(), new TransitionUnboundTargetDrawer<AssetTarget>() };
            drawers[0].Initialize(bound); drawers[1].Initialize(unbound);
            var counts = new int[2];
            for (var i = 0; i < drawers.Length; i++) {
                var index = i;
                if (drawers[i] is TransitionDrawer boundDrawer) boundDrawer.pendingWindow = _ => counts[index]++;
                else ((TransitionUnboundTargetDrawer<AssetTarget>)drawers[i]).pendingWindow = _ => counts[index]++;
            }
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.position = new Rect(40, 80, 340, 500);
            window.ExtraDraw = () => { tree.BeginDraw(true); try { foreach (var drawer in drawers) drawer.DrawProperty(GUIContent.none); } finally { tree.EndDraw(); } };
            window.ShowUtility();
            try {
                for (var i = 0; i is < 12; i++) { window.Repaint(); yield return null; }
                Assert.That(counts, Is.EqualTo(new[] { 1, 1 }));
            } finally { window.ExtraDraw = null; window.Close(); foreach (var drawer in drawers) (drawer as IDisposable)?.Dispose(); Object.DestroyImmediate(go); }
        }
    }
}