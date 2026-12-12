using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using RiseOn.Serializables;

namespace RiseOn.Transitions.Editor {
    /// <summary>Pairs a scene snapshot with Unity's actual serialized build output.</summary>
    public static class LinkerSceneCache {
        internal const string ContentJournalDirectory = "Library/RiseOn.Transitions/ContentScenes";

        internal static void Prepare(BuildTarget target, IEnumerable<string> scenes, string directory = null) {
            foreach (var scene in scenes.Distinct(StringComparer.Ordinal)) {
                var path = CachePath(target, scene, directory);
                Snapshot snapshot = null;
                try {
                    if (File.Exists(path)) {
                        snapshot = Read(path, target, scene, directory, out _);
                    }
                } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or TypeLoadException or BadImageFormatException) { snapshot = null; }
                var revision = snapshot?.Revision ?? Guid.NewGuid().ToString("N");
                revisions[Dependency(target, scene, directory)] = revision;
                AssetDatabase.RegisterCustomDependency(Dependency(target, scene, directory), Hash128.Compute(revision));
                if (directory is not null && snapshot is not null && snapshot.Output != InputsFingerprint(scene)) {
                    snapshot = null;
                    revisions[Dependency(target, scene, directory)] = revision = Guid.NewGuid().ToString("N");
                    AssetDatabase.RegisterCustomDependency(Dependency(target, scene, directory), Hash128.Compute(revision));
                }
                // Force import also attaches the dependency when installing into an already warm project.
                if (snapshot is null) AssetDatabase.ImportAsset(scene, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
        }

        // A scene in the Player list and in Addressables content has one dependency per owner, so neither build
        // overwrites the revision the other one recorded.
        internal static string Dependency(BuildTarget target, string scene, string directory = null) {
            return Key(target, AssetDatabase.AssetPathToGUID(scene), directory is null);
        }

        public static string DependencyKey(BuildTarget target, string guid, bool player) => Key(target, guid, player);

        private static string Key(BuildTarget target, string guid, bool player) {
            return $"RiseOn.Transitions/Scenes/v10/{target}/{(player ? "player" : "content")}/{guid}";
        }

        // Unity applies a custom dependency's value only through a refresh, so the recorded revisions are registered
        // as the Editor loads. A fresh session then computes the same import hash the build recorded.
        [InitializeOnLoadMethod]
        private static void RegisterRecorded() {
            foreach (var (root, player) in new[] { ("Library/RiseOn.Transitions/Scenes", true), (ContentJournalDirectory, false) }) {
                if (!Directory.Exists(root)) continue;
                foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)) {
                    try {
                        if (!Enum.TryParse<BuildTarget>(Path.GetFileName(Path.GetDirectoryName(file)), out var target)) continue;
                        var scene = AssetDatabase.GUIDToAssetPath(Path.GetFileNameWithoutExtension(file));
                        var snapshot = Read(file, target, scene, player ? null : ContentJournalDirectory, out _);
                        if (snapshot is not null) AssetDatabase.RegisterCustomDependency(Key(target, Path.GetFileNameWithoutExtension(file), player), Hash128.Compute(snapshot.Revision));
                    } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or TypeLoadException or BadImageFormatException) { }
                }
            }
        }

        private static readonly Dictionary<string, string> revisions = new(StringComparer.Ordinal);

        internal static void Invalidate(BuildReport report, string scene) {
            // The callback itself invalidates the journal, including a clean rebuild that emits identical bytes.
            var path = CachePath(report.summary.platform, scene);
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        internal static void Save(BuildReport report, string scene, string output, HashSet<MemberInfo> members, HashSet<(MemberInfo Member, string Asset)> assets) {
            Save(report.summary.platform, scene, output, members, assets);
        }

        internal static void Save(BuildTarget target, string scene, string output, HashSet<MemberInfo> members, HashSet<(MemberInfo Member, string Asset)> assets, string directory = null) {
            var snapshot = new Snapshot {
                Schema = 5,
                Inputs = InputsFingerprint(scene),
                Scene = scene,
                Target = target,
                Output = output is null ? InputsFingerprint(scene) : Fingerprint(output),
                Revision = revisions.TryGetValue(Dependency(target, scene, directory), out var revision) ? revision : Guid.NewGuid().ToString("N"),
                OutputPath = output is null ? null : Path.GetFullPath(output),
                Members = Capture(members, assets)
            };
            snapshot.Projection = Project(snapshot, Resolve(snapshot.Members));
            snapshot.Integrity = Digest(Canonical(snapshot));
            var path = CachePath(target, scene, directory);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            FileUtils.WriteAtomic(path, JsonUtility.ToJson(snapshot));
        }

        internal static HashSet<MemberInfo> Load(BuildReport report, string scene, string output, HashSet<(MemberInfo Member, string Asset)> assets) {
            return Load(report.summary.platform, scene, output, assets);
        }

        internal static HashSet<MemberInfo> Load(BuildTarget target, string scene, string output, HashSet<(MemberInfo Member, string Asset)> assets, string directory = null) {
            try {
                var path = CachePath(target, scene, directory);
                if (!File.Exists(path)) return null;
                var snapshot = Read(path, target, scene, directory, out var resolved);
                if (snapshot is null || directory is null && output is not null && !string.Equals(Path.GetFullPath(output), snapshot.OutputPath, StringComparison.OrdinalIgnoreCase)) return null;
                return LoadMembers(resolved, assets);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or TypeLoadException or BadImageFormatException) { return null; }

            static HashSet<MemberInfo> LoadMembers(List<(Entry Entry, MemberInfo Member)> resolved, HashSet<(MemberInfo Member, string Asset)> assets) {
                foreach (var (entry, member) in resolved) {
                    if (entry.Payload) LinkerAssets.payloadTypes.Add((Type)member);
                    foreach (var asset in entry.Assets) assets.Add((member, asset));
                }
                return resolved.Select(pair => pair.Member).ToHashSet();
            }
        }

        // All read paths, including dependency registration, validate the entire record before using it.
        private static Snapshot Read(string path, BuildTarget target, string scene, string directory, out List<(Entry Entry, MemberInfo Member)> resolved) {
            resolved = null;
            var text = File.ReadAllText(path);
            var snapshot = JsonUtility.FromJson<Snapshot>(text);
            if (snapshot?.Schema is not 5 || JsonUtility.ToJson(snapshot) != text || snapshot.Scene != scene || snapshot.Target != target
                || !Guid.TryParseExact(snapshot.Revision, "N", out _) || snapshot.Members is null || !IsAssetPath(scene)
                || !scene.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || snapshot.Inputs != InputsFingerprint(scene)
                || !IsDigest(snapshot.Integrity) || snapshot.Integrity != Digest(Canonical(snapshot))) return null;
            if (directory is null) {
                if (string.IsNullOrEmpty(snapshot.OutputPath) || !Path.IsPathRooted(snapshot.OutputPath)
                    || Path.GetFullPath(snapshot.OutputPath) != snapshot.OutputPath
                    || !snapshot.OutputPath.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(snapshot.OutputPath)
                    || !IsDigest(snapshot.Output) || snapshot.Output != Fingerprint(snapshot.OutputPath)) return null;
            } else if (!string.IsNullOrEmpty(snapshot.OutputPath) || snapshot.Output?.Length is not 32 || !snapshot.Output.All(Uri.IsHexDigit)
                || snapshot.Output != InputsFingerprint(scene)) return null;
            // Resolve into private temporary collections, so no payload/provenance leaks from a damaged record.
            var members = Resolve(snapshot.Members);
            if (!IsDigest(snapshot.Projection) || snapshot.Projection != Project(snapshot, members)) return null;
            resolved = members;
            return snapshot;


        }

        internal static bool IsAssetPath(string path) {
            return !string.IsNullOrEmpty(path) && (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal))
                && !path.Contains('\\') && path.Split('/').All(part => part.Length is > 0 && part is not ("." or "..") && part.IndexOfAny(Path.GetInvalidFileNameChars()) is < 0)
                && path.IndexOfAny(Path.GetInvalidPathChars()) is < 0 && !path.Contains(':');
        }



        internal static string Canonical(Snapshot snapshot) {
            var integrity = snapshot.Integrity;
            try { snapshot.Integrity = null; return JsonUtility.ToJson(snapshot); }
            finally { snapshot.Integrity = integrity; }
        }

        internal static string Digest(string text) {
            using var algorithm = SHA256.Create();
            return Convert.ToBase64String(algorithm.ComputeHash(Encoding.UTF8.GetBytes(text ?? string.Empty)));
        }

        internal static bool IsDigest(string text) {
            if (text is null) return false;
            try { return Convert.FromBase64String(text).Length is 32 && Convert.ToBase64String(Convert.FromBase64String(text)) == text; }
            catch (FormatException) { return false; }
        }

        internal static Entry[] Capture(IEnumerable<MemberInfo> members, HashSet<(MemberInfo Member, string Asset)> assets) {
            var byMember = assets.ToLookup(pair => pair.Member, pair => pair.Asset);
            return members.Select(member => new Entry {
                Type = new SerType(member as Type ?? member.DeclaringType), Name = member.Name, Token = member.MetadataToken, Concrete = member is Type,
                Payload = member is Type payload && LinkerAssets.payloadTypes.Contains(payload),
                Assets = byMember[member].Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal).ToArray()
            }).OrderBy(entry => JsonUtility.ToJson(entry), StringComparer.Ordinal).ToArray();
        }

        // The descriptor and journal both project the exact closed types and their provenance.
        // Unity's XML selectors can merge multiple closed types under one generic definition.
        internal static string Render(List<(Entry Entry, MemberInfo Member)> resolved, string provenance) {
            var payloads = resolved.Where(row => row.Entry.Payload).Select(row => (Type)row.Member).ToHashSet();
            var xml = TransitionLinkerProcessor.BuildLinkXml(Array.Empty<string>(), resolved.Select(row => row.Member), false, payloads, warn: false);
            return xml.Insert("<linker>".Length, "\r\n  <!-- RiseOn provenance: " + Digest(provenance) + " -->");
        }

        private static string Project(Snapshot snapshot, List<(Entry Entry, MemberInfo Member)> resolved) {
            var projection = snapshot.Projection;
            try {
                snapshot.Projection = null;
                return Digest(Render(resolved, Canonical(snapshot)));
            } finally { snapshot.Projection = projection; }
        }

        internal static List<(Entry Entry, MemberInfo Member)> Resolve(Entry[] entries) {
            var resolved = new List<(Entry Entry, MemberInfo Member)>();
            var seen = new HashSet<MemberInfo>();
            foreach (var entry in entries) {
                if (entry is null || entry.Name is null || entry.Assets is null || entry.Assets.Any(asset => !IsAssetPath(asset))
                    || entry.Assets.Distinct(StringComparer.Ordinal).Count() != entry.Assets.Length || entry.Payload && !entry.Concrete) throw new InvalidOperationException("Invalid cached declaration.");
                var type = entry.Type.Type;
                if (!PlayerGraph.Contains(type) || new SerType(type) != entry.Type) throw new InvalidOperationException("A cached Player type has changed.");
                var payloadType = type is not null && typeof(ITransitionPayload).IsAssignableFrom(type);
                if (payloadType && (!entry.Concrete || !entry.Payload)) throw new InvalidOperationException("A cached payload declaration is inconsistent.");
                const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                MemberInfo member = entry.Concrete ? type.GetTypeInfo() : type.GetMembers(Flags).SingleOrDefault(candidate => candidate.MetadataToken == entry.Token && candidate.Name == entry.Name);
                if (member is null || member.Name != entry.Name || member.MetadataToken != entry.Token || !seen.Add(member)
                    || !entry.Concrete && member is not (FieldInfo or PropertyInfo or MethodInfo or ConstructorInfo or EventInfo)
                    || entry.Payload && !type.IsSerializable) throw new InvalidOperationException("A cached Player declaration has changed.");
                resolved.Add((entry, member));
            }
            return resolved;
        }


        private static string CachePath(BuildTarget target, string scene, string directory = null) {
            return Path.GetFullPath($"{directory ?? "Library/RiseOn.Transitions/Scenes"}/{target}/{AssetDatabase.AssetPathToGUID(scene)}.json");
        }

        internal static string InputsFingerprint(string scene) {
            // GetDependencies supplies the complete recursive asset closure, including nested prefab sources.
            // Scene import hashes also include our journal-revision custom dependencies. Those are cache outputs,
            // not serialized inputs: changing one owner must not invalidate the other owner's final graph.
            // Hash scene source and metadata directly; retain Unity's import hashes for every other asset
            // in the public recursive closure (in particular prefab sources changed by SaveAsPrefabAsset).
            var inputs = AssetDatabase.GetDependencies(scene, true).Append(scene).Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => path + ":" + (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                    ? Fingerprint(path) + ":" + Fingerprint(path + ".meta") : AssetDatabase.GetAssetDependencyHash(path).ToString()));
            return Hash128.Compute(EditorUserBuildSettings.activeBuildTarget + ":" + PlayerGraph.CodeFingerprint + "\r\n" + string.Join("\r\n", inputs)).ToString();
        }

        internal static string Fingerprint(string output) {
            using var algorithm = SHA256.Create();
            using var stream = File.OpenRead(output);
            return Convert.ToBase64String(algorithm.ComputeHash(stream));
        }

        [Serializable] internal sealed class Snapshot {
            public int Schema;
            public string Scene;
            public string Inputs;
            public BuildTarget Target;
            public string Revision;
            public string Output;
            public string OutputPath;
            public Entry[] Members;
            public string Projection;
            public string Integrity;
        }

        [Serializable] internal sealed class Entry {
            public SerType Type;
            public string Name;
            public int Token;
            public bool Concrete;
            public bool Payload;
            public string[] Assets;
        }
    }
}

namespace RiseOn.Transitions.Editor {
    internal sealed class LinkerSceneDependency : AssetPostprocessor {
        private void OnPreprocessAsset() {
            if (assetPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) {
                context.DependsOnCustomDependency(LinkerSceneCache.Dependency(EditorUserBuildSettings.activeBuildTarget, assetPath));
                context.DependsOnCustomDependency(LinkerSceneCache.Dependency(EditorUserBuildSettings.activeBuildTarget, assetPath, "content"));
            }
        }
    }
}