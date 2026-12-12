using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Tests {
    [InitializeOnLoad]
    [EditorResources]
    public sealed class LinkerIntegrationTests {
        static LinkerIntegrationTests() => EditorFixtureHooks.Prepare = Prepare;
        private const string Folder = "Assets/S1LinkerFixtures";
        private const int NativeBuildDeadlineMilliseconds = 2400000;

        // A real IL2CPP build can exceed the test runner's default three-minute timeout.
        [Test, Timeout(NativeBuildDeadlineMilliseconds)] public void DeserializedInputsKeepExactlyTheReachedMembersAndLeaveScenesAndAssetsAlone() {
            FixtureProject.Require(content: true);
            var previous = EditorSceneManager.GetSceneManagerSetup();
            var buildScenes = EditorBuildSettings.scenes;
            var sentinel = default(UnityEngine.SceneManagement.Scene);
            try {
                Prepare();
                var bytes = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith(Folder, StringComparison.Ordinal) && File.Exists(path)).ToDictionary(path => path, File.ReadAllBytes);
                var output = Path.Combine(FixtureProject.WorkDirectory, "integration/Probe.exe");
                var descriptor = Path.GetFullPath("Library/RiseOn.Transitions/link.xml");
                Directory.CreateDirectory(Path.GetDirectoryName(descriptor));
                File.Delete(descriptor);
                // Unity bug: bracket-named generic managed reference triggers this exact native assertion. Issue ID pending submission.
                LogAssert.Expect(LogType.Assert, "Assertion failed on expression: 'classAndNamespaceIndex.size() == 0'");
                var timer = Stopwatch.StartNew();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { Folder + "/Closed.unity" }, locationPathName = output,
                    target = BuildTarget.StandaloneWindows64, options = BuildOptions.CleanBuildCache
                });
                TestContext.WriteLine($"Native linker callback build: {timer.Elapsed.TotalSeconds:F2} s");
                Assert.That(report.summary.result, Is.EqualTo(BuildResult.Succeeded));
                Assert.That(File.Exists(descriptor), Is.True, "Unity must invoke the registered linker callback.");
                var automatic = File.ReadAllText(descriptor);
                // BuildPlayer reopens scenes; test the callback against fresh unsaved user state.
                sentinel = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(sentinel);
                EditorResourcesAttribute.Keep(new GameObject("Unsaved user object"));
                var setup = EditorSceneManager.GetSceneManagerSetup();
                var dirty = sentinel.isDirty;
                var returned = new TransitionLinkerProcessor().GenerateAdditionalLinkXmlFile(report, null);
                Assert.That(returned, Is.EqualTo(descriptor));
                Assert.That(File.ReadAllText(returned), Is.EqualTo(automatic));
                var expected = new[] { "Closed", "BuildOnly", "Instance", "Variant", "Asset", "Controller", "Playable", "Resource", "Child", "Embedded", "NestedAsset", "ReferencedAsset", "SameOrder" };
                var xml = new XmlDocument();
                xml.Load(returned);
                Assert.That(xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.LinkerTarget' and @preserve='nothing']"), Is.Not.Null, "Content preserves only observed declarations.");
                xml.LoadXml(TransitionLinkerProcessor.BuildLinkXml(report.GetFiles().Where(file => file.role is "ManagedLibrary" or "DependentManagedLibrary" or "ManagedEngineAPI").Select(file => file.path), LinkerAssets.ReadMembers(LinkerAssets.Inputs(report), true)));
                var target = xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.LinkerTarget']");
                Assert.That(target.ChildNodes.Cast<XmlElement>().Select(member => member.GetAttribute("name")), Is.EquivalentTo(expected.Concat(new[] { "field", "Property" })));
                Assert.That(xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.LinkerOuter`1/Inner`1']/property[@name='ĐộMờ']"), Is.Not.Null);
                Assert.That(xml.SelectNodes("/linker/assembly[@fullname='RiseOn.Transitions.TestFixtures']/type/field | /linker/assembly[@fullname='RiseOn.Transitions.TestFixtures']/type/property").Count, Is.EqualTo(22));
                Assert.That(xml.SelectSingleNode("/linker/assembly[@fullname='Reviewer.Dot[Payload]']/type[@fullname='ReviewerBracket.Payload' and @preserve='all']"), Is.Not.Null, "Keep concrete payload data, accessors and default constructor from live objects.");
                var previewCount = EditorSceneManager.previewSceneCount;
                // A Resources scene whose file vanishes after the build is still listed as an input, but cannot be opened:
                // the collection fails midway, after it has started opening preview scenes.
                var missing = Folder + "/Resources/Missing.unity";
                Assert.That(AssetDatabase.CopyAsset(Folder + "/Closed.unity", missing), Is.True);
                File.Delete(missing);
                try {
                    LogAssert.ignoreFailingMessages = true;
                    Assert.Catch(() => new TransitionLinkerProcessor().GenerateAdditionalLinkXmlFile(report, null));
                } finally { LogAssert.ignoreFailingMessages = false; }
                Assert.That(EditorSceneManager.previewSceneCount, Is.EqualTo(previewCount));
                Assert.That(Resources.FindObjectsOfTypeAll<LinkerAssetHost>().Where(asset => !EditorUtility.IsPersistent(asset)), Is.Empty, "The preview's embedded objects must be unloaded after failure.");
                Assert.That(File.ReadAllText(descriptor), Is.EqualTo(automatic), "A failed collection must not overwrite the descriptor.");
                Assert.That(EditorSceneManager.GetSceneManagerSetup().Select(scene => (scene.path, scene.isLoaded, scene.isActive)), Is.EqualTo(setup.Select(scene => (scene.path, scene.isLoaded, scene.isActive))));
                Assert.That(sentinel.isDirty, Is.EqualTo(dirty));
                Assert.That(GameObject.Find("Unsaved user object"), Is.Not.Null);
                foreach (var pair in bytes) Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value), pair.Key);
                Assert.That(AssetDatabase.LoadAllAssetsAtPath(Folder + "/Data.asset").Any(EditorUtility.IsDirty), Is.False);
                Debug.Log("S3_REAL_CALLBACK_EXACT_INPUTS_PASS");
            } finally {
                EditorBuildSettings.scenes = buildScenes;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [Test, Timeout(NativeBuildDeadlineMilliseconds)] public void ContentScopeOpenDuringAPlayerBuildLeavesThePlayersScenesToThePlayer() {
            FixtureProject.Require(content: true);
            var previous = EditorSceneManager.GetSceneManagerSetup();
            var buildScenes = EditorBuildSettings.scenes;
            var warnings = new List<string>();
            void Capture(string message, string stack, LogType type) { if (type is LogType.Warning && message.Contains("could not verify")) warnings.Add(message); }
            try {
                Prepare();
                var output = Path.Combine(FixtureProject.WorkDirectory, "integration/Scope.exe");
                var descriptor = Path.GetFullPath("Library/RiseOn.Transitions/link.xml");
                string Build() {
                    // Unity bug: bracket-named generic managed reference triggers this exact native assertion. Issue ID pending submission.
                    LogAssert.Expect(LogType.Assert, "Assertion failed on expression: 'classAndNamespaceIndex.size() == 0'");
                    var timer = Stopwatch.StartNew();
                    var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Folder + "/Closed.unity" }, locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.CleanBuildCache });
                    TestContext.WriteLine($"Native linker scope build: {timer.Elapsed.TotalSeconds:F2} s");
                    Assert.That(report.summary.result, Is.EqualTo(BuildResult.Succeeded));
                    return File.ReadAllText(descriptor);
                }
                Application.logMessageReceived += Capture;
                var closed = Build();
                // A content scope still open, as after a canceled content build in the same call stack, owns no Player scene.
                LinkerAssets.ContentBuilding = true;
                var open = Build();
                Assert.That(open, Is.EqualTo(closed));
                Assert.That(warnings, Is.Empty, "The Player's scenes are verified by the Player.");
            } finally {
                Application.logMessageReceived -= Capture;
                LinkerAssets.ContentBuilding = false;
                EditorBuildSettings.scenes = buildScenes;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [TestCase("S2,Comma")]
        [TestCase(" S2Leading")]
        [TestCase("S2Trailing ")]
        public void UnselectableAssemblyWarnsOnceAndDoesNotEmitAnInvalidSelector(string name) {
            var directory = Path.Combine(Environment.GetEnvironmentVariable("S1_WORK_DIRECTORY") ?? Path.GetTempPath(), "s2-selector-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try {
                var path = Path.Combine(directory, name + ".dll");
                using (var assembly = Mono.Cecil.AssemblyDefinition.CreateAssembly(new Mono.Cecil.AssemblyNameDefinition(name, new Version(1, 0)), name, Mono.Cecil.ModuleKind.Dll)) {
                    var module = assembly.MainModule;
                    var type = new Mono.Cecil.TypeDefinition("Odd", "Target", Mono.Cecil.TypeAttributes.Public, module.TypeSystem.Object);
                    module.Types.Add(type);
                    foreach (var fieldName in new[] { "Marked", "Second" }) {
                        var field = new Mono.Cecil.FieldDefinition(fieldName, Mono.Cecil.FieldAttributes.Private, module.TypeSystem.Single);
                        field.CustomAttributes.Add(new Mono.Cecil.CustomAttribute(module.ImportReference(typeof(TransitionMemberAttribute).GetConstructor(Type.EmptyTypes))));
                        type.Fields.Add(field);
                    }
                    assembly.Write(path);
                }
                new LinkerAssets().OnPreprocessBuild(null);
                LogAssert.Expect(LogType.Warning, $"RiseOn Transitions could not preserve member 'Marked' in asset '{name}.dll', assembly '{name}': Unity's linker cannot select that assembly name.");
                var xml = new XmlDocument();
                xml.LoadXml(TransitionLinkerProcessor.BuildLinkXml(new[] { path, typeof(float).Assembly.Location }, Array.Empty<MemberInfo>()));
                Assert.That(xml.SelectSingleNode("/linker/assembly[@fullname='" + name + "']"), Is.Null);
            } finally { Directory.Delete(directory, true); }
        }

        [Test] [RequiresFixtureProject] public void AssemblyWarningNamesEveryLiveAssetOnceForASharedMember() {
            var paths = new[] { "Assets/S2WarningFirst.asset", "Assets/S2WarningSecond.asset" };
            try {
                foreach (var path in paths) {
                    var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                    asset.Node = LinkerProbe.Node<LinkerTarget>("Asset");
                    EditorResourcesAttribute.CreateAsset(asset, path);
                }
                new LinkerAssets().OnPreprocessBuild(null);
                Assert.That(LinkerAssets.ReadMembers(paths.Concat(paths), true).Length, Is.EqualTo(1));
                var assembly = typeof(LinkerTarget).Assembly.GetName().Name;
                foreach (var path in paths) LogAssert.Expect(LogType.Warning, $"RiseOn Transitions could not preserve member 'Asset' in asset '{path}', assembly '{assembly}': Unity's linker cannot select that assembly name.");
                LinkerAssets.WarnAssembly(assembly, "Asset");
                LinkerAssets.WarnAssembly(assembly, "Asset");
            } finally {
                foreach (var path in paths) AssetDatabase.DeleteAsset(path);
            }
        }

        [TestCase("DoesNotExist")]
        [TestCase("")]
        [RequiresFixtureProject] public void MissingMemberWarnsOncePerAsset(string name) {
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
            const string Path = "Assets/S1MissingMember.asset";
            try {
                Assert.That(MemberAccess.List(typeof(LinkerTarget)).Any(member => member.Name == name), Is.False);
                asset.Node = new TransitionBranch<LinkerTarget, LinkerLeaf>(name);
                EditorResourcesAttribute.CreateAsset(asset, Path);
                var second = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                second.Node = new TransitionBranch<LinkerTarget, LinkerLeaf>(name);
                AssetDatabase.AddObjectToAsset(second, asset);
                AssetDatabase.SaveAssets();
                LogAssert.Expect(LogType.Warning, $"RiseOn Transitions skipped a node in asset 'Assets/S1MissingMember.asset': member '{name}' does not resolve on 'RiseOn.Transitions.TestFixtures.LinkerTarget'.");
                Assert.That(LinkerAssets.ReadMembers(new[] { Path, Path }), Is.Empty);
            } finally { AssetDatabase.DeleteAsset(Path); }
        }

        [Test] public void UnityLosesTheTypeOnIndependentReloadBeforeTheLinkerWarns() {
            const string Source = "Assets/S1OddReloadNegatives/S1.Dot[Source].asset";
            FixtureProject.RequireSetup(AssetDatabase.LoadAssetAtPath<LinkerAssetHost>(Source), "Run the Player fixture asset setup.");
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/S1MissingEditorType.asset");
            try {
                Assert.That(AssetDatabase.CopyAsset(Source, path), Is.True);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var reloaded = AssetDatabase.LoadAssetAtPath<LinkerAssetHost>(path);
                Assert.That(reloaded.Node, Is.Null);
                Assert.That(UnityEditor.SerializationUtility.GetManagedReferencesWithMissingTypes(reloaded).Length, Is.EqualTo(1));
                LogAssert.Expect(LogType.Warning, $"RiseOn Transitions skipped a node in asset '{path}': Unity could not deserialize a managed-reference type.");
                Assert.That(LinkerAssets.ReadMembers(new[] { path, path }), Is.Empty);
            } finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test, Explicit("Records the deserialization cost once"), Category("LinkerCost")]
        public void CorpusCost() {
            if (Environment.GetEnvironmentVariable("S1_RUN_COST") is not "1") Assert.Ignore("Run this measurement explicitly with S1_RUN_COST=1. See Tests/README.md.");
            FixtureProject.Require();
            const string CorpusFolder = "Assets/S1LinkerCostFixtures";
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try {
                AssetDatabase.DeleteAsset(CorpusFolder);
                Directory.CreateDirectory(CorpusFolder);
                AssetDatabase.Refresh();
                for (var i = 0; i is < 150; i++) {
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    var host = EditorResourcesAttribute.Keep(new GameObject("Transition")).AddComponent<LinkerSceneHost>();
                    host.Node = LinkerProbe.Node<LinkerTarget>("Closed");
                    PrefabUtility.SaveAsPrefabAsset(host.gameObject, $"{CorpusFolder}/Prefab{i}.prefab");
                    EditorSceneManager.SaveScene(scene, $"{CorpusFolder}/Scene{i}.unity");
                }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorUtility.UnloadUnusedAssetsImmediate();
                var paths = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith(CorpusFolder + "/", StringComparison.Ordinal)).ToArray();
                var timer = Stopwatch.StartNew();
                MemberInfo[] members;
                _ = PlayerGraph.Contains(typeof(LinkerTarget));
                var graph = PlayerGraph.assemblies;
                Assert.That(graph, Is.Not.Null);
                try { members = LinkerAssets.ReadMembers(CheckedPaths(paths, graph)); }
                finally { timer.Stop(); }
                var result = $"S2_COST scenes=150 prefabs=150 seconds={timer.Elapsed.TotalSeconds:F3} members={members.Length}";
                Debug.Log(result);
                var output = Environment.GetEnvironmentVariable("S1_COST_OUTPUT");
                if (!string.IsNullOrEmpty(output)) File.WriteAllText(output, result);
                Assert.That(members.Select(member => member.Name), Is.EquivalentTo(new[] { "Closed" }));
                TestContext.WriteLine($"S2_COST structural check: {members.Length} reached member(s); timing is informational only ({timer.Elapsed.TotalSeconds:F3}s).");
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is > 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(CorpusFolder);
            }

            static IEnumerable<string> CheckedPaths(IEnumerable<string> paths, object graph) {
                foreach (var path in paths) {
                    yield return path;
                    Assert.That(PlayerGraph.assemblies, Is.SameAs(graph), "The Player assembly graph must be reused across roots: " + path);
                }
            }
        }

        public static void Prepare() {
            FixtureProject.Require(content: true);
            AssetDatabase.DeleteAsset(Folder);
            Directory.CreateDirectory(Folder + "/Resources");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            try {
                var payloadHost = EditorResourcesAttribute.Keep(new GameObject("Reviewer concrete payload")).AddComponent<ReviewerPayloadHost>();
                var payloadType = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("ReviewerBracket.Payload")).FirstOrDefault(type => type is not null);
                FixtureProject.RequireSetup(payloadType is not null, "Install the Reviewer.Dot[Payload] payload assembly from Tests/Player~/ReviewerPayload/.");
                payloadHost.Payload = (IReviewerPayload)Activator.CreateInstance(payloadType);
                var payloadBranch = new TransitionBranch<ReviewerPayloadHost, IReviewerPayload>(nameof(ReviewerPayloadHost.Child));
                payloadBranch.Nodes.Add((ITransitionNode<IReviewerPayload>)LinkerProbe.Node<IReviewerPayload>(nameof(IReviewerPayload.Value)));
                payloadHost.Node = payloadBranch;
                var host = EditorResourcesAttribute.Keep(new GameObject("Closed scene")).AddComponent<LinkerSceneHost>();
                host.Node = LinkerProbe.Node<LinkerTarget>("Closed");
                var branch = new TransitionBranch<LinkerTarget, LinkerLeaf>("Child");
                branch.Nodes.Add((ITransitionNode<LinkerLeaf>)LinkerProbe.Node<LinkerLeaf>("Value"));
                var branchHost = EditorResourcesAttribute.Keep(new GameObject("Branch")).AddComponent<LinkerSceneHost>();
                branchHost.Node = branch;
                var genericHost = EditorResourcesAttribute.Keep(new GameObject("Nested generic Unicode")).AddComponent<LinkerSceneHost>();
                genericHost.Node = LinkerProbe.Node<LinkerOuter<int>.Inner<string>>("ĐộMờ");
                var prefabHost = EditorResourcesAttribute.Keep(new GameObject("Base prefab")).AddComponent<LinkerSceneHost>();
                var prefab = PrefabUtility.SaveAsPrefabAsset(prefabHost.gameObject, Folder + "/Base.prefab");
                Object.DestroyImmediate(prefabHost.gameObject);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.GetComponent<LinkerSceneHost>().Node = LinkerProbe.Node<LinkerTarget>("Instance");
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.GetComponent<LinkerSceneHost>());
                var variant = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                variant.GetComponent<LinkerSceneHost>().Node = LinkerProbe.Node<LinkerTarget>("Variant");
                PrefabUtility.RecordPrefabInstancePropertyModifications(variant.GetComponent<LinkerSceneHost>());
                PrefabUtility.SaveAsPrefabAsset(variant, Folder + "/Variant.prefab");
                Object.DestroyImmediate(variant);
                PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Variant.prefab"));
                var data = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                data.Node = LinkerProbe.Node<LinkerTarget>("Asset");
                EditorResourcesAttribute.CreateAsset(data, Folder + "/Data.asset");
                var nested = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                nested.Node = LinkerProbe.Node<LinkerTarget>("NestedAsset");
                AssetDatabase.AddObjectToAsset(nested, data);
                var referenced = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                referenced.Node = LinkerProbe.Node<LinkerTarget>("ReferencedAsset");
                EditorResourcesAttribute.CreateAsset(referenced, Folder + "/Referenced.asset");
                data.Next = nested;
                nested.Next = referenced;
                referenced.Next = data;
                EditorUtility.SetDirty(data);
                EditorUtility.SetDirty(nested);
                EditorUtility.SetDirty(referenced);
                var embedded = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                embedded.name = "Embedded scene object";
                embedded.Node = LinkerProbe.Node<LinkerTarget>("Embedded");
                embedded.Next = embedded;
                var controller = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/State.controller");
                controller.layers[0].stateMachine.AddState("Transition").AddStateMachineBehaviour<LinkerStateHost>().Node = LinkerProbe.Node<LinkerTarget>("Controller");
                var playable = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerPlayableHost>());
                playable.Node = LinkerProbe.Node<LinkerTarget>("Playable");
                EditorResourcesAttribute.CreateAsset(playable, Folder + "/Timeline.playable");
                var resource = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                resource.Node = LinkerProbe.Node<LinkerTarget>("Resource");
                EditorResourcesAttribute.CreateAsset(resource, Folder + "/Resources/Resource.asset");
                var addressable = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                addressable.Node = LinkerProbe.Node<LinkerTarget>("Addressable");
                EditorResourcesAttribute.CreateAsset(addressable, Folder + "/Addressable.asset");
                // Addressables is optional for package consumers. The sandbox hook creates a real included group.
                var hook = EditorFixtureHooks.AddressablesAdd;
                FixtureProject.RequireSetup(hook is not null, "Install Tests/Player~/Editor/S1AddressablesSetup.cs in the fixture project.");
                hook(Folder + "/Addressable.asset");
                // Asset references make these non-Resources inputs dependencies of the closed scene.
                var references = EditorResourcesAttribute.Keep(new GameObject("Asset dependencies")).AddComponent<LinkerDependencies>();
                references.Assets = new Object[] { data, controller, playable, embedded };
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene, Folder + "/Closed.unity");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Folder + "/Closed.unity", true) };
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}