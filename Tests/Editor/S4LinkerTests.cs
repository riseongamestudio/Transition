using System;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class S4LinkerTests {
        private sealed class EditorTarget {
            public float FromTestAssembly { get; set; }
        }

        [Test] public void NullReportCallbacksDoNotCollectOrAllocateForPlayModeScenes() {
            const string Path = "Assets/S4NullReport.unity";
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var host = EditorResourcesAttribute.Keep(new GameObject("Play-only scene")).AddComponent<S4FixtureHost>();
                host.Throw = true;
                host.Nodes = new[] { LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.PlayOnly)), LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.SideEffect)) };
                EditorSceneManager.SaveScene(scene, Path);
                var collector = new LinkerAssets();
                collector.OnProcessScene(scene, null);
                S4FixtureHost.SideReads = 0;
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i is < 1000; i++) collector.OnProcessScene(scene, null);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(allocated, Is.Zero);
                Assert.That(host.Reads, Is.Zero);
                Assert.That(S4FixtureHost.SideReads, Is.Zero);
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is not 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Path);
            }
        }

        // Proven in Windows IL2CPP and Mono players (sandbox/PackFreeCharacters/{Special,Control}; logs/f-fix2-characters-*):
        // only these characters of an asmdef-accepted name stop IL2CPP from loading a closed generic managed reference.
        [TestCase("Reviewer.Dot[Payload]", true)]
        [TestCase("Reviewer.Dot]Payload", true)]
        [TestCase("Reviewer.Dot+Payload", true)]
        [TestCase("Reviewer.Dot=Payload", true)]
        [TestCase("Reviewer.Dot`Payload", true)]
        [TestCase("Reviewer.Dot&Payload", false)]
        [TestCase("Reviewer Dot", false)]
        [TestCase("Reviewer-Dot_1", false)]
        [TestCase("Reviewer.(Dot);'Payload'!#$%@^~", false)]
        [TestCase("Reviewer.Đ", false)]
        [TestCase("Reviewer.Dot", false)]
        public void OnlyProvenAssemblyCharactersAreUnparsable(string name, bool unparsable) {
            Assert.That(LinkerAssets.IsUnparsableAssemblyName(name), Is.EqualTo(unparsable));
        }

        [Test] public void AtomicWriteNeverExposesAPartialRecordToAConcurrentReader() {
            var path = Path.Combine(Path.GetTempPath(), "riseon-transitions-atomic-" + Guid.NewGuid().ToString("N") + ".xml");
            var one = new string('A', 4000000);
            var two = new string('B', 4000000);
            var partial = 0;
            var stop = false;
            FileUtils.WriteAtomic(path, one);
            var reader = new Thread(() => {
                while (!Volatile.Read(ref stop)) {
                    try {
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var text = new StreamReader(stream);
                        var value = text.ReadToEnd();
                        if (value != one && value != two) Interlocked.Increment(ref partial);
                    } catch (IOException) { }
                }
            });
            reader.Start();
            try {
                for (var i = 0; i is < 40; i++) {
                    // A reader that holds the file without delete sharing can make one replacement fail; retry as a build would on its next run.
                    var deadline = DateTime.UtcNow.AddMinutes(10);
                    for (;;) {
                        try { FileUtils.WriteAtomic(path, i % 2 is 0 ? two : one); break; }
                        catch (IOException) when (DateTime.UtcNow < deadline) { Thread.Yield(); }
                    }
                }
            } finally {
                Volatile.Write(ref stop, true);
                reader.Join();
            }
            try {
                Assert.That(partial, Is.Zero, "A reader must see the old record or the new one, never a partial write.");
                Assert.That(File.Exists(path + ".tmp"), Is.False);
            } finally { File.Delete(path); File.Delete(path + ".tmp"); }
        }

        [Test] [RequiresFixtureProject(Content = true)] public void PayloadGraphKeepsNestedAndCollectionElementsAndClosedGenericTypes() {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            var settings = EditorBuildSettings.scenes;
            try {
                LinkerIntegrationTests.Prepare();
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                var setup = EditorFixtureHooks.PayloadSetup;
                FixtureProject.RequireSetup(setup is not null, "Install Tests/Player~/Editor/S4Fixtures.cs in the fixture project.");
                FixtureProject.RequireSetup(assemblies.Any(assembly => assembly.GetType("ReviewerBracket.NestedPayload") is not null)
                    && assemblies.Any(assembly => assembly.GetType("ReviewerGeneric.GenericPayload`1") is not null),
                    "Install the Reviewer.Dot[Payload] and Reviewer.GenericPayload assemblies from Tests/Player~/ReviewerPayload/ and GenericPayload/.");
                setup();
                var members = LinkerAssets.ReadMembers(new[] { "Assets/S1LinkerFixtures/Closed.unity" });
                var types = members.OfType<Type>().ToArray();
                foreach (var name in new[] { "ReviewerBracket.NestedPayload", "ReviewerBracket.NestedLeaf", "ReviewerBracket.ListPayload", "ReviewerBracket.ArrayPayload", "ReviewerBracket.GenericLeaf" }) {
                    Assert.That(types.Any(type => type.FullName == name && LinkerAssets.payloadTypes.Contains(type)), Is.True, name);
                }
                Assert.That(types.Any(type => type.IsConstructedGenericType && type.GetGenericTypeDefinition().FullName is "ReviewerGeneric.GenericPayload`1" && type.GenericTypeArguments.Single() == typeof(int) && LinkerAssets.payloadTypes.Contains(type)), Is.True);
                Assert.That(LinkerAssets.payloadTypes.Any(type => type.IsArray || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(System.Collections.Generic.List<>)), Is.False);
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is not 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                EditorBuildSettings.scenes = settings;
                AssetDatabase.DeleteAsset("Assets/S1LinkerFixtures");
            }
        }

        [Test] [RequiresFixtureProject] public void CollectionNeverEvaluatesAReferenceRouteOnAnotherObjectOfTheSameType() {
            const string Path = "Assets/S4Unrelated.unity";
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var used = EditorResourcesAttribute.Keep(new GameObject("Actual node owner")).AddComponent<S4FixtureHost>();
                used.Nodes = new object[] { new TransitionBranch<S4FixtureHost, IReviewerPayload>(nameof(S4FixtureHost.UnusedThrowingReference)) };
                EditorResourcesAttribute.Keep(new GameObject("Unrelated throwing reference getter")).AddComponent<S4FixtureHost>().Throw = true;
                S4FixtureHost.ChainReads = 0;
                EditorSceneManager.SaveScene(scene, Path);
                var members = LinkerAssets.ReadMembers(new[] { Path });
                Assert.That(members.Select(member => member.Name), Does.Contain(nameof(S4FixtureHost.UnusedThrowingReference)));
                Assert.That(S4FixtureHost.ChainReads, Is.Zero);
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is not 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Path);
            }
        }

        [Test] [RequiresFixtureProject] public void CollectionReadsOnlySerializedDataAndExcludesNonPlayerObjects() {
            const string Folder = "Assets/S4CollectorCheck";
            var previous = EditorSceneManager.GetSceneManagerSetup();
            Directory.CreateDirectory(Folder + "/Editor");
            AssetDatabase.Refresh();
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var used = EditorResourcesAttribute.Keep(new GameObject("Used play-only getter")).AddComponent<S4FixtureHost>();
                used.Nodes = new[] { LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.PlayOnly)), LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.SideEffect)) };
                S4FixtureHost.SideReads = 0;
                var unused = EditorResourcesAttribute.Keep(new GameObject("Unrelated throwing getter")).AddComponent<S4FixtureHost>();
                unused.Throw = true;
                var excluded = EditorResourcesAttribute.Keep(new GameObject("Excluded") { tag = "EditorOnly" });
                var child = EditorResourcesAttribute.Keep(new GameObject("Descendant"));
                child.transform.SetParent(excluded.transform);
                child.AddComponent<S4FixtureHost>().Nodes = new[] { LinkerProbe.Node<S4FixtureHost.Excluded>(nameof(S4FixtureHost.Excluded.FromEditorOnly)) };
                var hidden = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                hidden.Node = LinkerProbe.Node<S4FixtureHost.Excluded>(nameof(S4FixtureHost.Excluded.FromEditorFolder));
                EditorResourcesAttribute.CreateAsset(hidden, Folder + "/Editor/Hidden.asset");
                var test = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<LinkerAssetHost>());
                test.Node = new TransitionProperty<EditorTarget, float>(nameof(EditorTarget.FromTestAssembly), null);
                test.Next = hidden;
                EditorResourcesAttribute.CreateAsset(test, Folder + "/Test.asset");
                used.Reference = test;
                var editorAsset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<S4EditorOnlyAsset>());
                editorAsset.Node = LinkerProbe.Node<S4FixtureHost.Excluded>(nameof(S4FixtureHost.Excluded.FromEditorAssembly));
                EditorResourcesAttribute.CreateAsset(editorAsset, Folder + "/EditorAssembly.asset");
                used.gameObject.AddComponent<LinkerDependencies>().Assets = new UnityEngine.Object[] { test, editorAsset };
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene, Folder + "/Check.unity");
                var members = LinkerAssets.ReadMembers(new[] { Folder + "/Check.unity", Folder + "/Editor/Hidden.asset" });
                Assert.That(members.Select(member => member.Name), Does.Contain(nameof(S4FixtureHost.PlayOnly)));
                Assert.That(members.Any(member => member.Name is nameof(S4FixtureHost.Excluded.FromEditorOnly) or nameof(S4FixtureHost.Excluded.FromEditorFolder) or nameof(S4FixtureHost.Excluded.FromEditorAssembly) or nameof(EditorTarget.FromTestAssembly)), Is.False);
                Assert.That(used.Reads, Is.Zero);
                Assert.That(unused.Reads, Is.Zero);
                Assert.That(S4FixtureHost.SideReads, Is.Zero, "A build must never execute side-effect getters on preview copies either.");
            } finally {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (previous.Length is not 0) EditorSceneManager.RestoreSceneManagerSetup(previous);
                AssetDatabase.DeleteAsset(Folder);
            }
        }
    }
}