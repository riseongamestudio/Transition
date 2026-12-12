using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class JournalIntegrityTests {
        [TestCase(nameof(LinkerSceneCache.Snapshot.Schema))] [TestCase(nameof(LinkerSceneCache.Snapshot.Scene))] [TestCase(nameof(LinkerSceneCache.Snapshot.Inputs))] [TestCase(nameof(LinkerSceneCache.Snapshot.Target))]
        [TestCase(nameof(LinkerSceneCache.Snapshot.Revision))] [TestCase(nameof(LinkerSceneCache.Snapshot.Output))] [TestCase(nameof(LinkerSceneCache.Snapshot.OutputPath))]
        [TestCase("Name")] [TestCase("Token")] [TestCase("Concrete")] [TestCase("Payload")]
        [TestCase("Assets")] [TestCase("localName")] [TestCase("namespaceName")]
        [TestCase("assemblyName")] [TestCase("typeShape")] [TestCase(nameof(LinkerSceneCache.Snapshot.Integrity))]
        public void EachJournalFieldIsCoveredBeforeAnyStateIsPublished(string field) {
            const string Scene = "Assets/JournalIntegrity.unity";
            const string Journal = "Library/JournalIntegrityTests";
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var priorPayloads = LinkerAssets.payloadTypes.ToArray();
            var type = typeof(TransitionUnboundTarget<Transform>);
            var members = new HashSet<MemberInfo> { type };
            var provenance = new HashSet<(MemberInfo Member, string Asset)> { (type, Scene) };
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, Scene);
                LinkerAssets.payloadTypes.Add(type);
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, Scene, null, members, provenance, Journal);
                var path = Journal + "/StandaloneWindows64/" + AssetDatabase.AssetPathToGUID(Scene) + ".json";
                var original = File.ReadAllText(path);
                var prefix = "\"" + field + "\":";
                var start = original.IndexOf(prefix, StringComparison.Ordinal) + prefix.Length;
                Assert.That(start, Is.GreaterThanOrEqualTo(prefix.Length), field);
                var damaged = field switch {
                    "Payload" => original.Replace("\"Payload\":true", "\"Payload\":false"),
                    "Concrete" => original.Replace("\"Concrete\":true", "\"Concrete\":false"),
                    "Assets" => original.Replace("\"Assets\":[\"" + Scene + "\"]", "\"Assets\":[\"Assets/Other.unity\"]"),
                    "Schema" or "Target" or "Token" => original.Insert(start, "9"),
                    _ => original.Insert(start + 1, "corrupt-")
                };
                Assert.That(damaged, Is.Not.EqualTo(original), field);
                File.WriteAllText(path, damaged);
                LinkerAssets.payloadTypes.Clear();
                var published = new HashSet<(MemberInfo Member, string Asset)>();
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, Scene, null, published, Journal), Is.Null, field);
                Assert.That(published, Is.Empty, field);
                Assert.That(LinkerAssets.payloadTypes, Is.Empty, field);
                // Regeneration uses the owner's ordinary Save path, never data from the rejected journal.
                LinkerAssets.payloadTypes.Add(type);
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, Scene, null, members, provenance, Journal);
                LinkerAssets.payloadTypes.Clear();
                var restored = LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, Scene, null, published, Journal);
                Assert.That(restored, Does.Contain(type), field);
                var xml = TransitionLinkerProcessor.BuildLinkXml(Array.Empty<string>(), restored, false);
                Assert.That(xml, Does.Contain("preserve=\"all\""), field);
            } finally {
                LinkerAssets.payloadTypes.Clear(); LinkerAssets.payloadTypes.UnionWith(priorPayloads);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.DeleteAsset(Scene);
                if (Directory.Exists(Journal)) Directory.Delete(Journal, true);
            }
        }
        [TestCase("Payload")] [TestCase("Concrete")] [TestCase("Token")] [TestCase("Name")]
        [TestCase("ResealedProvenance")] [TestCase("ResealedRevision")] [TestCase("ResealedType")]
        [TestCase("ResealedEmpty")] [TestCase("ResealedExtra")] [TestCase("ResealedProjection")]
        public void ResealedJournalStillChecksDeclarationInvariants(string field) {
            const string Scene = "Assets/JournalInvariant.unity";
            const string Journal = "Library/JournalInvariantTests";
            var setup = EditorSceneManager.GetSceneManagerSetup(); var prior = LinkerAssets.payloadTypes.ToArray();
            var type = typeof(TransitionUnboundTarget<Transform>);
            try {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); EditorSceneManager.SaveScene(scene, Scene);
                LinkerAssets.payloadTypes.Add(type);
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, Scene, null, new HashSet<MemberInfo> { type }, new HashSet<(MemberInfo, string)> { (type, Scene) }, Journal);
                var path = Journal + "/StandaloneWindows64/" + AssetDatabase.AssetPathToGUID(Scene) + ".json";
                var text = File.ReadAllText(path);
                text = field switch {
                    "Payload" => text.Replace("\"Payload\":true", "\"Payload\":false"),
                    "Concrete" => text.Replace("\"Concrete\":true", "\"Concrete\":false"),
                    "Name" => text.Replace("\"Name\":\"", "\"Name\":\"bad-"),
                    "Token" => text.Replace("\"Token\":", "\"Token\":9"),
                    _ => text
                };
                var record = JsonUtility.FromJson<LinkerSceneCache.Snapshot>(text);
                var extra = LinkerSceneCache.Capture(new[] { typeof(TransitionUnboundTarget<GameObject>) }, new HashSet<(MemberInfo, string)>()).Single();
                switch (field) {
                    case "ResealedProvenance": record.Members[0].Assets = new[] { "Assets/OtherwiseValid.unity" }; break;
                    case "ResealedRevision": record.Revision = Guid.NewGuid().ToString("N"); break;
                    case "ResealedType": record.Members[0] = extra; break;
                    case "ResealedEmpty": record.Members = Array.Empty<LinkerSceneCache.Entry>(); break;
                    case "ResealedExtra": record.Members = record.Members.Append(extra).ToArray(); break;
                    case "ResealedProjection": record.Projection = LinkerSceneCache.Digest("other"); break;
                }
                var canonical = LinkerSceneCache.Canonical(record);
                using var sha = System.Security.Cryptography.SHA256.Create();
                record.Integrity = Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(canonical)));
                File.WriteAllText(path, JsonUtility.ToJson(record)); LinkerAssets.payloadTypes.Clear();
                var assets = new HashSet<(MemberInfo, string)>();
                Assert.That(LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, Scene, null, assets, Journal), Is.Null, "A valid digest never excuses inconsistent fields.");
                Assert.That(assets, Is.Empty);
                Assert.That(LinkerAssets.payloadTypes, Is.Empty);
                LinkerAssets.payloadTypes.Add(type);
                LinkerSceneCache.Save(BuildTarget.StandaloneWindows64, Scene, null, new HashSet<MemberInfo> { type }, new HashSet<(MemberInfo, string)> { (type, Scene) }, Journal);
                LinkerAssets.payloadTypes.Clear();
                var rebuilt = LinkerSceneCache.Load(BuildTarget.StandaloneWindows64, Scene, null, assets, Journal);
                Assert.That(rebuilt, Is.EquivalentTo(new[] { type }));
                Assert.That(TransitionLinkerProcessor.BuildLinkXml(Array.Empty<string>(), rebuilt, false), Does.Contain("preserve=\"all\""));
            } finally {
                LinkerAssets.payloadTypes.Clear(); LinkerAssets.payloadTypes.UnionWith(prior);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.DeleteAsset(Scene); if (Directory.Exists(Journal)) Directory.Delete(Journal, true);
            }
        }

    }
}