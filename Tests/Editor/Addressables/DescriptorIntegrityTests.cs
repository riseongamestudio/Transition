using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.Addressables.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace RiseOn.Transitions.Tests {
    public sealed class DescriptorIntegrityTests {
        [TestCase("replace-payload")]
        [TestCase("remove-payload")]
        [TestCase("add-payload")]
        [TestCase("change-payload-provenance")]
        [TestCase("remove-payload-shape")]
        [TestCase("replace-both")]
        [TestCase("remove-both")]
        [TestCase("add-both")]
        [TestCase("change-both-provenance")]
        [TestCase("change-xml")]
        [TestCase("add-unknown-field")]
        public void ResealedDescriptorRequiresExactlyTheGraphAndProvenanceInXml(string mutation) {
            var path = AddressableLinkerBuild.descriptor;
            var companion = path + ".json";
            var files = new[] { path, companion }.ToDictionary(file => file, file => File.Exists(file) ? File.ReadAllBytes(file) : null);
            var priorTypes = LinkerAssets.payloadTypes.ToArray();
            var priorAssets = LinkerAssets.MemberAssets.ToArray();
            var priorTarget = AddressableLinkerBuild.contentTarget;
            var original = typeof(TransitionUnboundTarget<Transform>);
            var different = typeof(TransitionUnboundTarget<GameObject>);
            var members = new HashSet<MemberInfo> { original };
            var differentPayload = new AddressableLinkerBuild.Payload { Type = new RiseOn.Serializables.SerType(different), Assets = new[] { "Assets/Descriptor.asset" } };
            try {
                AddressableLinkerBuild.contentTarget = EditorUserBuildSettings.activeBuildTarget;
                LinkerAssets.payloadTypes.Add(original);
                LinkerAssets.payloadTypes.Add(different);
                LinkerAssets.MemberAssets.Add((original, differentPayload.Assets[0]));
                LinkerAssets.MemberAssets.Add((different, differentPayload.Assets[0]));
                AddressableLinkerBuild.Write(members);
                var expected = File.ReadAllText(path);
                var control = AddressableLinkerBuild.Read();
                Assert.That(control.Single().Type.Type, Is.EqualTo(original));
                var state = JsonUtility.FromJson<AddressableLinkerBuild.Payloads>(File.ReadAllText(companion));
                var recorded = LinkerSceneCache.Capture(new[] { different }, LinkerAssets.MemberAssets).Single();
                switch (mutation) {
                    case "replace-payload": state.Entries[0] = differentPayload; break;
                    case "remove-payload": state.Entries = Array.Empty<AddressableLinkerBuild.Payload>(); break;
                    case "add-payload": state.Entries = state.Entries.Append(differentPayload).ToArray(); break;
                    case "remove-payload-shape":
                        var identity = JsonUtility.ToJson(state.Entries[0].Type);
                        var shape = identity.LastIndexOf(",\"typeShape\":", StringComparison.Ordinal);
                        Assert.That(shape, Is.GreaterThan(0));
                        var withoutShape = JsonUtility.FromJson<RiseOn.Serializables.SerType>(identity[..shape] + "}");
                        Assert.That(withoutShape, Is.EqualTo(state.Entries[0].Type), "Identity equality intentionally ignores shape.");
                        Assert.That(withoutShape.Type, Is.Null, "The retained shape is necessary to resolve this type.");
                        state.Entries[0].Type = withoutShape;
                        break;
                    case "change-payload-provenance": state.Entries[0].Assets = new[] { "Assets/Other.asset" }; break;
                    case "replace-both": state.Members[0] = recorded; state.Entries[0] = differentPayload; break;
                    case "remove-both": state.Members = Array.Empty<LinkerSceneCache.Entry>(); state.Entries = Array.Empty<AddressableLinkerBuild.Payload>(); break;
                    case "add-both": state.Members = state.Members.Append(recorded).ToArray(); state.Entries = state.Entries.Append(differentPayload).ToArray(); break;
                    case "change-both-provenance": state.Members[0].Assets = state.Entries[0].Assets = new[] { "Assets/Other.asset" }; break;
                    case "change-xml":
                        var differentXml = expected.Replace(typeof(Transform).FullName, typeof(GameObject).FullName);
                        Assert.That(differentXml, Is.Not.EqualTo(expected));
                        File.WriteAllText(path, differentXml);
                        state.Hash = LinkerSceneCache.Digest(differentXml);
                        break;
                }
                state.Integrity = AddressableLinkerBuild.Integrity(state);
                var json = JsonUtility.ToJson(state);
                if (mutation is "add-unknown-field") json = json.Insert(1, "\"unexpected\":true,");
                File.WriteAllText(companion, json);
                Assert.That(AddressableLinkerBuild.Read(), Is.Null, "Resealed mutation: " + mutation);
                AddressableLinkerBuild.Write(members);
                Assert.That(AddressableLinkerBuild.Read().Single().Type.Type, Is.EqualTo(original));
                Assert.That(File.ReadAllText(path), Is.EqualTo(expected));
            } finally {
                AddressableLinkerBuild.contentTarget = priorTarget;
                LinkerAssets.payloadTypes.Clear();
                LinkerAssets.payloadTypes.UnionWith(priorTypes);
                LinkerAssets.MemberAssets.Clear();
                LinkerAssets.MemberAssets.UnionWith(priorAssets);
                foreach (var file in files) {
                    if (file.Value is null) File.Delete(file.Key);
                    else File.WriteAllBytes(file.Key, file.Value);
                }
            }
        }


        [TestCase(nameof(AddressableLinkerBuild.Payloads.Schema))] [TestCase(nameof(AddressableLinkerBuild.Payloads.Target))] [TestCase(nameof(AddressableLinkerBuild.Payloads.Inputs))] [TestCase(nameof(AddressableLinkerBuild.Payloads.Hash))]
        [TestCase(nameof(AddressableLinkerBuild.Payloads.Entries))] [TestCase("Assets")] [TestCase("localName")] [TestCase("namespaceName")]
        [TestCase("assemblyName")] [TestCase("typeShape")] [TestCase(nameof(AddressableLinkerBuild.Payloads.Integrity))]
        [TestCase("ResealedDuplicate")] [TestCase("ResealedAssets")] [TestCase("ResealedType")]
        public void DescriptorChecksEveryFieldAndResealedInvariantsBeforeRegeneration(string field) {
            var path = AddressableLinkerBuild.descriptor;
            var files = new[] { path, path + ".json" }.ToDictionary(file => file, file => File.Exists(file) ? File.ReadAllBytes(file) : null);
            var prior = LinkerAssets.payloadTypes.ToArray(); var assets = LinkerAssets.MemberAssets.ToArray();
            var type = typeof(TransitionUnboundTarget<Transform>); var members = new HashSet<MemberInfo> { type };
            var priorTarget = AddressableLinkerBuild.contentTarget;
            try {
                AddressableLinkerBuild.contentTarget = EditorUserBuildSettings.activeBuildTarget;
                LinkerAssets.payloadTypes.Add(type); LinkerAssets.MemberAssets.Add((type, "Assets/Descriptor.asset"));
                AddressableLinkerBuild.Write(members);
                Assert.That(AddressableLinkerBuild.Read(), Is.Not.Null, "Control: ordinary descriptor is valid.");
                var text = File.ReadAllText(path + ".json");
                if (field.StartsWith("Resealed", StringComparison.Ordinal)) {
                    var record = JsonUtility.FromJson<AddressableLinkerBuild.Payloads>(text);
                    var payload = record.Entries[0];
                    if (field == "ResealedDuplicate") {
                        record.Entries = new[] { payload, payload };
                    } else if (field == "ResealedAssets") payload.Assets = new[] { "Assets/../bad.asset" };
                    else payload.Type = new RiseOn.Serializables.SerType(typeof(Transform));
                    record.Integrity = AddressableLinkerBuild.Integrity(record);
                    text = JsonUtility.ToJson(record);
                } else {
                    var prefix = "\"" + field + "\":"; var start = text.IndexOf(prefix, StringComparison.Ordinal) + prefix.Length;
                    Assert.That(start, Is.GreaterThanOrEqualTo(prefix.Length), field);
                    text = field switch {
                        "Schema" or "Target" => text.Insert(start, "9"),
                        "Entries" => text.Insert(start + 1, "null,"),
                        "Assets" => text.Insert(start + 2, "bad-"),
                        _ => text.Insert(start + 1, "corrupt-")
                    };
                }
                File.WriteAllText(path + ".json", text);
                Assert.That(AddressableLinkerBuild.Read(), Is.Null, field);
                AddressableLinkerBuild.Write(members);
                Assert.That(AddressableLinkerBuild.Read(), Is.Not.Null); Assert.That(File.ReadAllText(path), Does.Contain("preserve=\"all\""));
            } finally {
                AddressableLinkerBuild.contentTarget = priorTarget; LinkerAssets.payloadTypes.Clear(); LinkerAssets.payloadTypes.UnionWith(prior);
                LinkerAssets.MemberAssets.Clear(); LinkerAssets.MemberAssets.UnionWith(assets);
                foreach (var pair in files) { if (pair.Value is null) { if (File.Exists(pair.Key)) File.Delete(pair.Key); } else File.WriteAllBytes(pair.Key, pair.Value); }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EveryRecordFieldIsCheckedEvenAfterResealing(bool journal) {
            const string Scene = "Assets/Fix11RecordMatrix.unity";
            const string Journal = "Library/Fix11RecordMatrix";
            var type = typeof(TransitionUnboundTarget<Transform>);
            var members = new HashSet<MemberInfo> { type };
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var target = EditorUserBuildSettings.activeBuildTarget;
            var oldTarget = AddressableLinkerBuild.contentTarget;
            var oldTypes = LinkerAssets.payloadTypes.ToArray();
            var oldAssets = LinkerAssets.MemberAssets.ToArray();
            var provenance = new HashSet<(MemberInfo Member, string Asset)> { (type, Scene) };
            var xmlPath = AddressableLinkerBuild.descriptor;
            var path = xmlPath + ".json";
            var oldFiles = new[] { path, xmlPath }.ToDictionary(file => file, file => File.Exists(file) ? File.ReadAllBytes(file) : null);
            try {
                if (journal) {
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    EditorSceneManager.SaveScene(scene, Scene);
                    path = $"{Journal}/{target}/{AssetDatabase.AssetPathToGUID(Scene)}.json";
                }
                AddressableLinkerBuild.contentTarget = target;
                LinkerAssets.payloadTypes.Add(type);
                LinkerAssets.MemberAssets.Add((type, Scene));
                Write();
                var original = File.ReadAllText(path);
                var actualXml = journal ? null : File.ReadAllText(xmlPath);
                var checkedCases = CheckFieldMutations(original, Reseal, (mutant, name) => {
                    File.WriteAllText(path, mutant);
                    var rejected = journal
                        ? LinkerSceneCache.Load(target, Scene, null, new HashSet<(MemberInfo, string)>(), Journal) is null
                        : AddressableLinkerBuild.Read() is null;
                    Assert.That(rejected, Is.True, name);
                    Write();
                    Assert.That(Read(), Is.True, "Rebuild of " + name);
                    if (!journal) Assert.That(File.ReadAllText(xmlPath), Is.EqualTo(actualXml), name);
                });
                Assert.That(checkedCases, Is.GreaterThanOrEqualTo(50));
                TestContext.WriteLine($"FIX11_RESEALED_FIELDS journal={journal} mutations={checkedCases} allRejectedAndRegenerated=true");
            } finally {
                AddressableLinkerBuild.contentTarget = oldTarget;
                LinkerAssets.payloadTypes.Clear();
                LinkerAssets.payloadTypes.UnionWith(oldTypes);
                LinkerAssets.MemberAssets.Clear();
                LinkerAssets.MemberAssets.UnionWith(oldAssets);
                if (journal) {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    if (setup.Length is not 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                    AssetDatabase.DeleteAsset(Scene);
                    File.Delete(path);
                    if (Directory.Exists(Journal + "/" + target)) Directory.Delete(Journal + "/" + target);
                    if (Directory.Exists(Journal)) Directory.Delete(Journal);
                } else foreach (var file in oldFiles) {
                    if (file.Value is null) File.Delete(file.Key);
                    else File.WriteAllBytes(file.Key, file.Value);
                }
            }

            void Write() {
                if (journal) LinkerSceneCache.Save(target, Scene, null, members, provenance, Journal);
                else AddressableLinkerBuild.Write(members);
            }

            bool Read() {
                if (!journal) return AddressableLinkerBuild.Read()?.SingleOrDefault()?.Type.Type == type;
                var loaded = LinkerSceneCache.Load(target, Scene, null, new HashSet<(MemberInfo, string)>(), Journal);
                return loaded is not null && loaded.SetEquals(members);
            }

            string Reseal(string raw) => journal
                ? LinkerSceneCache.Digest(LinkerSceneCache.Canonical(JsonUtility.FromJson<LinkerSceneCache.Snapshot>(raw)))
                : AddressableLinkerBuild.Integrity(JsonUtility.FromJson<AddressableLinkerBuild.Payloads>(raw));

            static int CheckFieldMutations(string original, Func<string, string> reseal, Action<string, string> verify) {
                const string Integrity = nameof(AddressableLinkerBuild.Payloads.Integrity);
                var count = 0;
                foreach (var field in Fields(original)) {
                    var part = original[field.Start..field.End];
                    var value = original[field.Value..field.End];
                    var changed = value[0] switch {
                        '"' => "\"different\"",
                        '{' => "{}",
                        '[' => value.Length is 2 ? "[null]" : "[]",
                        't' => "false",
                        'f' => "true",
                        'n' => "\"different\"",
                        _ => "9999"
                    };
                    var end = field.End;
                    var start = field.Start;
                    if (original[end] is ',') end++;
                    else if (start > 0 && original[start - 1] is ',') start--;
                    foreach (var variant in new[] {
                        (Text: original[..field.Value] + changed + original[field.End..], Name: "change"),
                        (Text: original[..start] + original[end..], Name: "remove"),
                        (Text: original.Insert(field.End, "," + part), Name: "add duplicate")
                    }) {
                        var text = variant.Text;
                        if (field.Name != Integrity) {
                            // Unity canonicalizes recognized fields even when the raw record omitted or
                            // duplicated one. Seal the parsed mutation, then retain that raw layout.
                            var digest = reseal(text);
                            var integrity = Fields(text).Single(candidate => candidate.Name == Integrity);
                            text = text[..integrity.Value] + "\"" + digest + "\"" + text[integrity.End..];
                            Assert.That(reseal(text), Is.EqualTo(digest), field.Name + " is resealed");
                        }
                        Assert.That(text, Is.Not.EqualTo(original), field.Name);
                        verify(text, variant.Name + " " + field.Name + " at " + field.Start);
                        count++;
                    }
                }
                return count;

                // The writer's compact JsonUtility format has no whitespace outside strings.
                static List<(string Name, int Start, int Value, int End)> Fields(string text) {
                    var result = new List<(string, int, int, int)>();
                    var at = 0;
                    ReadValue();
                    Assert.That(at, Is.EqualTo(text.Length));
                    return result;

                    void ReadValue() {
                        if (text[at] is '"') { ReadString(); return; }
                        if (text[at] is '{') {
                            at++;
                            while (text[at] is not '}') {
                                var start = at;
                                ReadString();
                                var key = text[(start + 1)..(at - 1)];
                                Assert.That(text[at++], Is.EqualTo(':'));
                                var value = at;
                                ReadValue();
                                result.Add((key, start, value, at));
                                if (text[at] is ',') at++;
                                else break;
                            }
                            Assert.That(text[at++], Is.EqualTo('}'));
                        } else if (text[at] is '[') {
                            at++;
                            while (text[at] is not ']') {
                                ReadValue();
                                if (text[at] is ',') at++;
                                else break;
                            }
                            Assert.That(text[at++], Is.EqualTo(']'));
                        } else while (text[at] is not (',' or '}' or ']')) at++;
                    }

                    void ReadString() {
                        Assert.That(text[at++], Is.EqualTo('"'));
                        while (text[at] is not '"') {
                            if (text[at] is '\\') at++;
                            at++;
                        }
                        at++;
                    }
                }
            }
        }
    }
}