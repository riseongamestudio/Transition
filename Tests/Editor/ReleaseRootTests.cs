using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class ReleaseRootTests {
        private const string Folder = "Assets/TransitionsRootTests";
        private const string ScenePath = Folder + "/Scene.unity";
        private const string Journal = "Library/TransitionsRootTests";

        [TestCase(false)] [TestCase(true)] public void FailedAtomicReplacementCleansTemporaryAndKeepsTheOriginal(bool locked) {
            var path = Path.GetFullPath("Library/TransitionsRootWrite.xml");
            File.WriteAllText(path, "old");
            FileStream stream = null;
            try {
                if (locked) stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                else File.SetAttributes(path, FileAttributes.ReadOnly);
                Assert.Catch(() => FileUtils.WriteAtomic(path, "new"));
                Assert.That(File.Exists(path + ".tmp"), Is.False);
                Assert.That(File.ReadAllText(path), Is.EqualTo("old"));
                var fallback = FileUtils.WriteLinkerInput(path, "<linker />");
                Assert.That(fallback, Is.Not.EqualTo(path));
                Assert.That(File.ReadAllText(fallback), Is.EqualTo("<linker />"));
                File.Delete(fallback);
            } finally { stream?.Dispose(); File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); File.Delete(path + ".tmp"); }
        }

        [Test] public void FallbackLinkerFileIsRemovedBeforePostprocessReturns() {
            var path = Path.GetFullPath("Library/TransitionsCleanup.xml"); File.WriteAllText(path, "old");
            string fallback = null;
            try {
                File.SetAttributes(path, FileAttributes.ReadOnly);
                fallback = FileUtils.WriteLinkerInput(path, "<linker />");
                Assert.That(File.Exists(fallback), Is.True);
                Assert.That(fallback, Does.StartWith(FileUtils.TemporaryDirectory + Path.DirectorySeparatorChar));
                new FileUtils().OnPostprocessBuild(null);
                Assert.That(File.Exists(fallback), Is.False, "Cleanup must complete synchronously, before batchmode quit.");
            } finally {
                File.SetAttributes(path, FileAttributes.Normal); File.Delete(path);
                if (fallback is not null && File.Exists(fallback)) File.Delete(fallback);
                FileUtils.Cleanup();
            }
        }

        [TestCase("payload")] [TestCase("concrete")] [TestCase("token")] [TestCase("name")]
        [TestCase("type")] [TestCase("asset")] [TestCase("revision")] [TestCase("scene")]
        [TestCase("target")] [TestCase("output")] [TestCase("output-path")]
        public void DamagedJournalIsRejectedBeforePublishingAnyState(string damage) {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                var member = typeof(Transform).GetProperty(nameof(Transform.localPosition));
                var provenance = new HashSet<(MemberInfo Member, string Asset)> { (member, ScenePath) };
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, ScenePath, null, new HashSet<MemberInfo> { member }, provenance, Journal);
                var path = Journal + "/StandaloneWindows64/" + AssetDatabase.AssetPathToGUID(ScenePath) + ".json";
                var originalAssets = new HashSet<(MemberInfo Member, string Asset)>();
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, ScenePath, null, originalAssets, Journal), Does.Contain(member));
                Assert.That(originalAssets, Is.EquivalentTo(provenance));
                var text = File.ReadAllText(path);
                text = damage switch {
                    "payload" => text.Replace("\"Payload\":false", "\"Payload\":true"),
                    "concrete" => text.Replace("\"Concrete\":false", "\"Concrete\":true"),
                    "token" => text.Replace("\"Token\":" + member.MetadataToken, "\"Token\":0"),
                    "name" => text.Replace("\"Name\":\"" + member.Name + "\"", "\"Name\":\"Other\""),
                    "type" => text.Replace(nameof(Transform), "MissingTarget"),
                    "asset" => text.Replace("\"Assets\":[\"" + ScenePath + "\"]", "\"Assets\":[\"Assets/../Other.asset\"]"),
                    "revision" => text.Replace("\"Revision\":\"", "\"Revision\":\"invalid-"),
                    "scene" => text.Replace("\"Scene\":\"" + ScenePath, "\"Scene\":\"Assets/Other.unity"),
                    "target" => text.Replace("\"Target\":64", "\"Target\":0"),
                    "output" => text.Replace("\"Output\":\"", "\"Output\":\"invalid-"),
                    _ => text.Replace("\"OutputPath\":\"\"", "\"OutputPath\":\"Assets/Other.unity\"")
                };
                // BuildTarget's numeric value is owned by Unity, so construct this mutation from the enum.
                if (damage is "target") text = File.ReadAllText(path).Replace("\"Target\":" + (int)BuildTarget.StandaloneWindows64, "\"Target\":0");
                Assert.That(text, Is.Not.EqualTo(File.ReadAllText(path)), damage);
                File.WriteAllText(path, text);
                var assets = new HashSet<(MemberInfo Member, string Asset)>();
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, ScenePath, null, assets, Journal), Is.Null);
                Assert.That(assets, Is.Empty);
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Folder);
                if (Directory.Exists(Journal)) Directory.Delete(Journal, true);
            }
        }

        [Test] [RequiresFixtureProject] public void VariantAndInstanceOverridesDoNotShipTheirSourcesIndependently() {
            var previous = EditorSceneManager.GetSceneManagerSetup(); var settings = EditorBuildSettings.scenes;
            Directory.CreateDirectory(Folder); AssetDatabase.Refresh();
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var original = EditorResourcesAttribute.Keep(new GameObject("Base")); var host = original.AddComponent<AssetUseHost>(); host.assigned.Source = TransitionSource.Asset; host.supplied.Source = TransitionSource.Custom;
                original.AddComponent<S4FixtureHost>().Nodes = new[] { LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.PlayOnly)) };
                var basis = PrefabUtility.SaveAsPrefabAsset(original, Folder + "/Base.prefab"); Object.DestroyImmediate(original);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(basis);
                var use = instance.GetComponent<AssetUseHost>(); use.assigned.Source = TransitionSource.Custom; PrefabUtility.RecordPrefabInstancePropertyModifications(use);
                var raw = instance.GetComponent<S4FixtureHost>(); raw.Nodes = Array.Empty<object>(); PrefabUtility.RecordPrefabInstancePropertyModifications(raw);
                var variant = PrefabUtility.SaveAsPrefabAsset(instance, Folder + "/Variant.prefab"); Object.DestroyImmediate(instance);
                var final = (GameObject)PrefabUtility.InstantiatePrefab(variant); EditorSceneManager.SaveScene(scene, ScenePath);
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                var inputs = TransitionUses.BuildInputs(new[] { ScenePath });
                Assert.That(inputs, Does.Not.Contain(Folder + "/Base.prefab"));
                var issues = TransitionUses.BuildIssues(new[] { ScenePath, Folder + "/Variant.prefab" });
                Assert.That(issues, Is.Empty, string.Join("; ", issues.Select(issue => issue.Message)));
                Assert.That(TransitionUses.BuildIssues(new[] { Folder + "/Base.prefab" }).Length, Is.EqualTo(1), "An explicit prefab root ships on its own.");
                var collector = LinkerAssets.Inputs(null).ToArray();
                Assert.That(collector, Does.Not.Contain(Folder + "/Base.prefab"));
                Assert.That(LinkerAssets.ReadMembers(new[] { ScenePath }).Any(member => member.Name is nameof(S4FixtureHost.PlayOnly)), Is.False);
                Object.DestroyImmediate(final);
                Assert.That(LinkerAssets.ReadScene(scene, new HashSet<string>()), Is.Empty);
            } finally {
                EditorBuildSettings.scenes = settings;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [Test] public void TargetPickerUsesActualPlayerMembershipInBothDirections() {
            var runtime = EditorFixtureHooks.RuntimeChoice;
            var editor = EditorFixtureHooks.EditorChoice;
            FixtureProject.RequireSetup(runtime is not null && editor is not null, "Install the RuntimeChoice.Editor and System.ReviewTools release assembly-membership fixtures.");
            Assert.That(PlayerGraph.Contains(runtime), Is.True);
            Assert.That(PlayerGraph.Contains(editor), Is.False);
            var types = TransitionAssetEditing.TargetTypes();
            Assert.That(types, Does.Contain(runtime)); Assert.That(types, Has.No.Member(editor));
            Assert.That(PlayerGraph.Contains(typeof(GameObject)), Is.True);
            Assert.That(PlayerGraph.Contains(typeof(object)), Is.True);
            Assert.That(PlayerGraph.Contains(typeof(List<>)), Is.False);
        }
    }
}