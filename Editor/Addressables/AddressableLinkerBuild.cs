using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RiseOn.Transition.Editor;
using RiseOn.Serialization;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseOn.Transition.Addressables.Editor {
    /// <summary>Observes SBP content scenes and follows Addressables' content-before-Player link contract.<br/>
    /// Content built after the Player is not kept by that Player, as for Addressables' own link.xml.</summary>
    [InitializeOnLoad]
    internal sealed class AddressableLinkerBuild : IUnityLinkerProcessor {
        private static readonly Dictionary<string, (Scene Scene, HashSet<MemberInfo> Members, bool Writing)> scenes = new(StringComparer.Ordinal);
        private static readonly HashSet<string> verified = new(StringComparer.Ordinal);
        private static readonly HashSet<string> warnings = new(StringComparer.Ordinal);
        private static string[] contentPaths = Array.Empty<string>();
        private static string[] contentScenes = Array.Empty<string>();
        internal static BuildTarget contentTarget;
        private static bool dependenciesComplete;
        private static bool writingComplete;
        private static long nextGeneration;
        private static BuildScope activeScope;
        private static readonly Dictionary<IBuildParameters, BuildScope> scopes = new();
        private const string JournalDirectory = LinkerSceneCache.ContentJournalDirectory;
        private static string directory => UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink";
        internal static string descriptor => directory + "/transition.xml";
        public int callbackOrder => int.MaxValue;

        private sealed class BuildScope {
            internal readonly long Generation;
            internal IBuildParameters Parameters;
            internal EditorApplication.CallbackFunction Delay;
            internal Action<UnityEditor.AddressableAssets.Build.AddressableAssetBuildResult> Completed;

            internal BuildScope(long generation) { Generation = generation; }
        }

        static AddressableLinkerBuild() {
            // Content entry roots are independent assets; prefab bases are reached only through merged instances.
            PlayerGraph.ContentInputs += ContentInputs;
            // Public SBP callbacks run around CalculateSceneDependencyData, including cached builds.
            // The parameters subtype identifies Addressables content without guessing from Editor state.
            var scripts = ContentPipeline.BuildCallbacks.PostScriptsCallbacks;
            ContentPipeline.BuildCallbacks.PostScriptsCallbacks = (parameters, results) => {
                var result = scripts?.Invoke(parameters, results) ?? ReturnCode.Success;
                if ((int)result is < (int)ReturnCode.Success || parameters is not AddressableAssetsBundleBuildParameters) return result;
                TransitionUses.ValidateBuild(ContentInputs().Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(SceneAsset)));
                scenes.Clear(); verified.Clear(); warnings.Clear(); contentPaths = Array.Empty<string>(); contentScenes = Array.Empty<string>(); dependenciesComplete = false; writingComplete = false; contentTarget = parameters.Target;
                LinkerSceneCache.Prepare(parameters.Target, ContentInputs().Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(SceneAsset)), JournalDirectory);
                LinkerAssets.ContentBuilding = true;
                // Addressables reports every content build through buildCompleted, failed ones included.
                // An SBP run canceled before that still ends its scope before the Editor handles another event.
                var scope = new BuildScope(++nextGeneration) { Parameters = parameters };
                scopes[parameters] = scope;
                activeScope = scope;
                scope.Delay = () => EndScope(scope);
                scope.Completed = _ => EndScope(scope);
                EditorApplication.delayCall += scope.Delay;
                UnityEditor.AddressableAssets.Build.BuildScript.buildCompleted += scope.Completed;
                return result;
            };
            LinkerAssets.ContentSceneProcessing += scene => {
                verified.Remove(scene.path);
                scenes[scene.path] = (scene, LinkerAssets.ReadScene(scene, warnings), dependenciesComplete);
            };
            LinkerAssets.ContentSceneClosing += scene => {
                if (!scenes.TryGetValue(scene.path, out var prior) || prior.Scene != scene) return;
                if (prior.Writing) TransitionUses.ValidateScene(scene);
                scenes[scene.path] = (scene, LinkerAssets.ReadScene(scene, warnings), prior.Writing);
                verified.Add(scene.path);
                // Dependency calculation and bundle writing each run scene processors. Only the
                // writing pass describes the shipped scene; keep its prior journal if writing is cached.
                if (!prior.Writing) return;
                try { LinkerSceneCache.Save(contentTarget, scene.path, null, scenes[scene.path].Members, LinkerAssets.MemberAssets, JournalDirectory); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                Flush();
            };
            var dependency = ContentPipeline.BuildCallbacks.PostDependencyCallback;
            ContentPipeline.BuildCallbacks.PostDependencyCallback = (parameters, data) => {
                var result = dependency?.Invoke(parameters, data) ?? ReturnCode.Success;
                if (parameters is not AddressableAssetsBundleBuildParameters) return result;
                if ((int)result is < (int)ReturnCode.Success && parameters is AddressableAssetsBundleBuildParameters addressable && scopes.TryGetValue(addressable, out var failedScope)) { EndScope(failedScope); return result; }
                dependenciesComplete = true;
                contentScenes = data.SceneInfo.Keys.Select(guid => AssetDatabase.GUIDToAssetPath(guid.ToString())).ToArray();
                contentPaths = ContentInputs();
                return result;
            };
            var writing = ContentPipeline.BuildCallbacks.PostWritingCallback;
            ContentPipeline.BuildCallbacks.PostWritingCallback = (parameters, data, write, results) => {
                var result = writing?.Invoke(parameters, data, write, results) ?? ReturnCode.Success;
                if (parameters is AddressableAssetsBundleBuildParameters && (int)result is >= (int)ReturnCode.Success) {
                    writingComplete = true;
                    Flush();
                }
                return result;
            };

            static void Flush() {
                if (!writingComplete || contentPaths.Length is 0) return;
                var members = new HashSet<MemberInfo>();
                foreach (var path in contentScenes) {
                    if (scenes.TryGetValue(path, out var snapshot) && snapshot.Writing) {
                        // SBP closes its final writing scene after PostWriting, in SceneStateCleanup.
                        // Wait for that event rather than persisting the earlier dependency pass.
                        if (!verified.Contains(path)) return;
                        members.UnionWith(snapshot.Members);
                    } else members.UnionWith(Journal(contentTarget, path));
                }
                members.UnionWith(LinkerAssets.ReadMembers(contentPaths.Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(SceneAsset)), true, false));
                // The Player rebuilds a missing descriptor from the journals, so a write failure must not fail the content build.
                try { Write(members); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }

            static void EndScope(BuildScope scope) {
                if (scope is null) return;
                EditorApplication.delayCall -= scope.Delay;
                UnityEditor.AddressableAssets.Build.BuildScript.buildCompleted -= scope.Completed;
                if (scopes.TryGetValue(scope.Parameters, out var registered) && ReferenceEquals(registered, scope)) scopes.Remove(scope.Parameters);
                if (!ReferenceEquals(activeScope, scope) || scope.Generation <= 0) return;
                LinkerAssets.ContentBuilding = false;
                activeScope = null;
            }
        }

        private static string[] ContentInputs() {
            if (!AddressableAssetSettingsDefaultObject.SettingsExists) return Array.Empty<string>();
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (!settings) return Array.Empty<string>();
            var entries = new List<AddressableAssetEntry>();
            foreach (var group in settings.groups) {
                if (!group || group.GetSchema<BundledAssetGroupSchema>() is not { IncludeInBuild: true }) continue;
                foreach (var entry in group.entries) entry.GatherAllAssets(entries, true, true, true);
            }
            return entries.Select(entry => entry.AssetPath).Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.Ordinal).ToArray();
        }

        private static IEnumerable<MemberInfo> Journal(BuildTarget target, string path) {
            var cached = LinkerSceneCache.Load(target, path, null, LinkerAssets.MemberAssets, JournalDirectory);
            if (cached is not null) return cached;
            throw new BuildFailedException($"RiseOn Transition cannot reconstruct final built content scene '{path}'. Rebuild Addressables content for this scene before building the Player (Addressables Groups > Build > New Build). Its processed-scene journal is missing, damaged, or stale. Unity's public content-build API can rebuild content, but cannot read the final scene object graph from an existing scene bundle at Player link time; reopening the source or running only dependency calculation would not reproduce the shipped writing pass.");
        }

        internal static void Write(HashSet<MemberInfo> members) {
            var (record, xml) = Compose(members);
            Save(record, xml);
        }

        private static (Payloads Record, string Xml) Compose(HashSet<MemberInfo> members) {
            var record = new Payloads { Schema = 4, Target = contentTarget, Inputs = ContentFingerprint(), Members = LinkerSceneCache.Capture(members, LinkerAssets.MemberAssets) };
            var resolved = LinkerSceneCache.Resolve(record.Members);
            record.Entries = PayloadEntries(resolved);
            var xml = Render(record, resolved);
            record.Hash = LinkerSceneCache.Digest(xml);
            record.Integrity = Integrity(record);
            return (record, xml);
        }

        private static void Save(Payloads record, string xml) {
            Directory.CreateDirectory(directory);
            FileUtils.WriteAtomic(descriptor + ".json", JsonUtility.ToJson(record));
            FileUtils.WriteAtomic(descriptor, xml);
        }

        private static Payload[] PayloadEntries(List<(LinkerSceneCache.Entry Entry, MemberInfo Member)> resolved) {
            return resolved.Where(row => row.Entry.Payload).Select(row => new Payload { Type = row.Entry.Type, Assets = row.Entry.Assets }).ToArray();
        }

        private static string Render(Payloads record, List<(LinkerSceneCache.Entry Entry, MemberInfo Member)> resolved) {
            var provenance = new Payloads { Schema = record.Schema, Target = record.Target, Inputs = record.Inputs, Members = record.Members };
            return LinkerSceneCache.Render(resolved, JsonUtility.ToJson(provenance));
        }

        private static string ContentFingerprint() => LinkerSceneCache.Digest(EditorUserBuildSettings.activeBuildTarget + ":" + PlayerGraph.CodeFingerprint + "\r\n"
            + string.Join("\r\n", ContentInputs().OrderBy(path => path, StringComparer.Ordinal).Select(path => path + ":" + LinkerSceneCache.InputsFingerprint(path))));

        internal static string Integrity(Payloads record) {
            var integrity = record.Integrity;
            try { record.Integrity = null; return LinkerSceneCache.Digest(JsonUtility.ToJson(record)); }
            finally { record.Integrity = integrity; }
        }

        [Serializable] internal sealed class Payloads { public int Schema; public BuildTarget Target; public string Inputs; public string Hash; public LinkerSceneCache.Entry[] Members; public Payload[] Entries; public string Integrity; }
        [Serializable] internal sealed class Payload { public SerType Type; public string[] Assets; }

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data) {
            // Addressables links built content only through its own link.xml, written by the content build.
            if (!File.Exists(directory + "/link.xml")) return null;
            var payloads = Read();
            var input = Path.GetFullPath(descriptor);
            if (payloads is null) {
                // Only final content journals can recover processed scenes. Never substitute source graphs.
                var paths = ContentInputs();
                var members = new HashSet<MemberInfo>();
                foreach (var path in paths.Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(SceneAsset))) members.UnionWith(Journal(report is null ? EditorUserBuildSettings.activeBuildTarget : report.summary.platform, path));
                members.UnionWith(LinkerAssets.ReadMembers(paths.Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(SceneAsset)), true, false));
                contentTarget = report is null ? EditorUserBuildSettings.activeBuildTarget : report.summary.platform;
                var (record, xml) = Compose(members);
                payloads = record.Entries;
                try { Save(record, xml); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { input = FileUtils.WriteLinkerInput(input, xml); }
            }
            foreach (var payload in payloads) {
                var type = payload.Type.Type;
                foreach (var asset in payload.Assets) LinkerAssets.MemberAssets.Add((type, asset));
                LinkerAssets.WarnPayload(type);
            }
            return input;


        }
        internal static Payload[] Read() {
            try {
                if (!File.Exists(descriptor) || !File.Exists(descriptor + ".json")) return null;
                var text = File.ReadAllText(descriptor);
                var companion = File.ReadAllText(descriptor + ".json");
                var payloads = JsonUtility.FromJson<Payloads>(companion);
                if (payloads?.Schema is not 4 || JsonUtility.ToJson(payloads) != companion || payloads.Target != EditorUserBuildSettings.activeBuildTarget
                    || payloads.Inputs != ContentFingerprint() || payloads.Members is null || payloads.Entries is null
                    || !LinkerSceneCache.IsDigest(payloads.Hash) || payloads.Hash != LinkerSceneCache.Digest(text)
                    || !LinkerSceneCache.IsDigest(payloads.Integrity) || payloads.Integrity != Integrity(payloads)) return null;
                var resolved = LinkerSceneCache.Resolve(payloads.Members);
                if (text != Render(payloads, resolved)) return null;
                var canonical = PayloadEntries(resolved);
                if (payloads.Entries.Length != canonical.Length) return null;
                for (var i = 0; i < canonical.Length; i++) {
                    var actual = payloads.Entries[i];
                    // SerType equality deliberately ignores the stored encoded shape. The projection
                    // must agree on that field and every other serialized field as well.
                    if (actual is null || JsonUtility.ToJson(actual) != JsonUtility.ToJson(canonical[i])) return null;
                }
                return payloads.Entries;
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or TypeLoadException or BadImageFormatException) { return null; }
        }
    }
}