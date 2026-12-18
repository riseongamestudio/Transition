using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
#if UNITY_6000_7_OR_NEWER
using ObjectId = UnityEngine.EntityId;
#else
using ObjectId = System.Int32;
#endif

namespace RiseOn.Transition.Editor {
    /// <summary>Lets Unity load build inputs, including merged prefab overrides, without changing the open scenes.</summary>
    [InitializeOnLoad, BuildCallbackVersion(9)]
    internal sealed class LinkerAssets : BuildPlayerProcessor, IPreprocessBuildWithReport, IProcessSceneWithReport {
        private static readonly Dictionary<string, (Scene Scene, HashSet<MemberInfo> Members)> scenes = new(StringComparer.Ordinal);
        private static readonly HashSet<string> verified = new(StringComparer.Ordinal);
        private static readonly HashSet<string> buildWarnings = new(StringComparer.Ordinal);
        private static readonly HashSet<(MemberInfo Member, string Asset)> memberAssets = new();
        private static string[] buildScenes = Array.Empty<string>();
        internal static readonly HashSet<Type> payloadTypes = new();
        internal static bool ContentBuilding { get; set; }
        internal static event Action<Scene> ContentSceneClosing;
        internal static event Action<Scene> ContentSceneProcessing;

        static LinkerAssets() {
            EditorSceneManager.sceneClosing += (scene, _) => {
                // Each build owns the scene handles it processed, so a content scope still open
                // in the same call stack as a Player build cannot take that Player's scenes.
                if (!scenes.TryGetValue(scene.path, out var snapshot) || snapshot.Scene != scene) { ContentSceneClosing?.Invoke(scene); return; }
                TransitionUses.ValidateScene(scene);
                scenes[scene.path] = (scene, ReadScene(scene, buildWarnings));
                verified.Add(scene.path);
            };
        }

        public override int callbackOrder => int.MaxValue;
        public override void PrepareForBuild(BuildPlayerContext context) {
            buildScenes = context.BuildPlayerOptions.scenes ?? Array.Empty<string>();
            var options = context.BuildPlayerOptions;
            var target = BuildPipeline.GetBuildTargetGroup(options.target) is BuildTargetGroup.Standalone && (StandaloneBuildSubtarget)options.subtarget is StandaloneBuildSubtarget.Server ? NamedBuildTarget.Server : NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(options.target));
            il2cpp = PlayerSettings.GetScriptingBackend(target) is ScriptingImplementation.IL2CPP;
            LinkerSceneCache.Prepare(context.BuildPlayerOptions.target, buildScenes);
        }
        public void OnPreprocessBuild(BuildReport report) { scenes.Clear(); verified.Clear(); buildWarnings.Clear(); memberAssets.Clear(); payloadTypes.Clear(); }
        public void OnProcessScene(Scene scene, BuildReport report) {
            if (report is null) {
                if (ContentBuilding && !string.IsNullOrEmpty(scene.path)) ContentSceneProcessing?.Invoke(scene);
                return;
            }
            if (string.IsNullOrEmpty(scene.path)) return;
            verified.Remove(scene.path);
            LinkerSceneCache.Invalidate(report, scene.path);
            scenes[scene.path] = (scene, ReadScene(scene, buildWarnings));
        }

        private static bool il2cpp;
        internal static HashSet<(MemberInfo Member, string Asset)> MemberAssets => memberAssets;

        internal static IEnumerable<string> Inputs(BuildReport report) {
            var roots = report is null ? scenes.Keys.Concat(EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path)) : buildScenes;
            return PlayerGraph.Inputs(roots, false);
        }

        internal static void ReadProcessedScenes(BuildReport report) {
            // The fingerprint comes from the actual cached scene outputs, not a parallel model of Unity's private cache key.
            var outputs = report.GetFiles().Where(file => file.role is "Scene").OrderBy(file => file.id).ToArray();
            foreach (var path in buildScenes) {
                string reason = null;
                if (scenes.TryGetValue(path, out var snapshot)) {
                    if (!verified.Contains(path) && snapshot.Scene.IsValid() && snapshot.Scene.isLoaded) {
                        // At link time every scene processor has returned. A scene still loaded here
                        // can be observed directly even if its closing event has not happened yet.
                        TransitionUses.ValidateScene(snapshot.Scene);
                        snapshot = (snapshot.Scene, ReadScene(snapshot.Scene, buildWarnings));
                        scenes[path] = snapshot;
                        verified.Add(path);
                    }
                    if (!verified.Contains(path)) reason = "the final sceneClosing observation is unavailable";
                    else if (snapshot.Scene != default && outputs.Length == buildScenes.Length) {
                        // Persistence failure does not invalidate the final state already in memory.
                        try { LinkerSceneCache.Save(report, path, outputs[Array.IndexOf(buildScenes, path)].path, snapshot.Members, memberAssets); }
                        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { }
                    }
                } else {
                    var members = LinkerSceneCache.Load(report, path, outputs.Length == buildScenes.Length ? outputs[Array.IndexOf(buildScenes, path)].path : null, memberAssets);
                    if (members is not null) { scenes[path] = (default, members); verified.Add(path); }
                    else reason = "the processed snapshot became unavailable after build preparation";
                }
                if (reason is null) continue;
                scenes.Remove(path);
                throw new BuildFailedException($"RiseOn Transitions cannot verify final Player scene '{path}': {reason}. Rebuild the Player with a clean build cache to rerun scene processors; the source scene cannot reconstruct their final output.");
            }
        }

        internal static MemberInfo[] ReadMembers(IEnumerable<string> paths, bool build = false, bool includeScenes = true) {
            if (!build) { memberAssets.Clear(); buildWarnings.Clear(); payloadTypes.Clear(); }
            var members = build && includeScenes ? new HashSet<MemberInfo>(scenes.Values.SelectMany(snapshot => snapshot.Members)) : new HashSet<MemberInfo>();
            var warned = build ? buildWarnings : new HashSet<string>(StringComparer.Ordinal);
            var count = 0;
            try {
                foreach (var path in PlayerGraph.UsePaths(paths)) {
                    if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(SceneAsset)) {
                        if (build && includeScenes && scenes.ContainsKey(path)) continue;
                        if (build) throw new BuildFailedException($"RiseOn Transitions cannot read final built scene '{path}'. Rebuild its Player or Addressables content to produce a processed-scene journal; reading its source would lose scene processor changes.");
                        var scene = EditorSceneManager.OpenPreviewScene(path);
                        try {
                            members.UnionWith(ReadScene(scene, warned));
                        } finally {
                            EditorSceneManager.ClosePreviewScene(scene);
                        }
                    } else {
                        ReadObjects(PlayerGraph.Roots(path), path, members, warned);
                    }
                    if (++count % 32 is 0) EditorUtility.UnloadUnusedAssetsImmediate();
                }
            } finally {
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
            return members.ToArray();
        }

        internal static void WarnAssembly(string assembly, string member) {
            var assets = memberAssets.Where(pair => (pair.Member as Type ?? pair.Member.DeclaringType).Assembly.GetName().Name == assembly && pair.Member.Name == member).Select(pair => pair.Asset).Distinct(StringComparer.Ordinal).ToArray();
            if (assets.Length is 0) assets = new[] { assembly + ".dll" };
            foreach (var asset in assets) {
                if (buildWarnings.Add(asset)) Debug.LogWarning($"RiseOn Transitions could not preserve member '{member}' in asset '{asset}', assembly '{assembly}': Unity's linker cannot select that assembly name.");
            }
        }

        // IL2CPP cannot load a closed generic managed reference when the assembly of the generic type or of one of its
        // arguments has one of these characters, at every stripping level and with all code preserved. The Editor loads it
        // (except for ']' in an argument's assembly, which the Editor loses as well) and Mono loads it. A non-generic
        // payload in such an assembly loads. The other characters an asmdef accepts, including space, '-', '(', ';' and
        // non-ASCII letters, load. Repro: sandbox/PackFreeCharacters/{Special,Control}; logs/f-fix2-characters-* character matrix.
        // Editor argument loss: BugReports/bracket-generic-reference. Unity issue ID pending.
        private static readonly char[] unparsableAssemblyCharacters = { '[', ']', '+', '=', '`' };

        internal static bool IsUnparsableAssemblyName(string name) {
            return name.IndexOfAny(unparsableAssemblyCharacters) is >= 0;
        }

        internal static void WarnPayload(Type payload) {
            if (!il2cpp || !payload.IsGenericType || UnresolvableAssembly(payload) is not { } assembly) return;
            foreach (var asset in memberAssets.Where(pair => pair.Member == payload).Select(pair => pair.Asset).Distinct(StringComparer.Ordinal)) {
                if (buildWarnings.Add(asset)) Debug.LogWarning($"RiseOn Transitions cannot make Unity's IL2CPP runtime deserialize closed generic payload '{payload}' in asset '{asset}': Unity cannot look up a generic type with a '[', ']', '+', '=' or '`' in the name of assembly '{assembly}', even when all code is preserved.");
            }

            static string UnresolvableAssembly(Type type) {
                var name = type.Assembly.GetName().Name;
                if (IsUnparsableAssemblyName(name)) return name;
                if (type.HasElementType) return UnresolvableAssembly(type.GetElementType());
                if (type.IsGenericType) {
                    foreach (var argument in type.GetGenericArguments()) {
                        if (UnresolvableAssembly(argument) is { } unsupported) return unsupported;
                    }
                }
                return null;
            }
        }

        internal static HashSet<MemberInfo> ReadScene(Scene scene, HashSet<string> warned) {
            var members = new HashSet<MemberInfo>();
            ReadObjects(scene.GetRootGameObjects(), scene.path, members, warned);
            return members;
        }

        private static void ReadObjects(IEnumerable<Object> roots, string path, HashSet<MemberInfo> members, HashSet<string> warned) {
            var pending = new Queue<(Object Object, bool Payload)>();
            var visited = new Dictionary<ObjectId, bool>();
            foreach (var root in roots) Enqueue(root, pending);
            while (pending.TryDequeue(out var item)) {
                var host = item.Object;
#if UNITY_6000_7_OR_NEWER
                var id = host.GetEntityId();
#else
                var id = host.GetInstanceID();
#endif
                if (visited.TryGetValue(id, out var payload) && (payload || !item.Payload)) continue;
                visited[id] = item.Payload;
                if (host is GameObject gameObject) {
                    foreach (var component in gameObject.GetComponents<Component>()) Enqueue(component, pending);
                    foreach (Transform child in gameObject.transform) Enqueue(child.gameObject, pending);
                }
                var asset = AssetDatabase.GetAssetPath(host);
                ReadObject(host, string.IsNullOrEmpty(asset) ? path : asset, members, warned, pending, item.Payload);
            }

            static void Enqueue(Object value, Queue<(Object Object, bool Payload)> pending, bool payload = false) {
                if (!PlayerGraph.Contains(value)) return;
                pending.Enqueue((value, payload));
            }

            static void ReadObject(Object host, string path, HashSet<MemberInfo> members, HashSet<string> warned, Queue<(Object Object, bool Payload)> pending, bool keepPayload) {
                if (host is MonoBehaviour or ScriptableObject && SerializationUtility.HasManagedReferencesWithMissingTypes(host)) Warn(path, warned, "Unity could not deserialize a managed-reference type");
                using var serialized = new SerializedObject(host);
                using var property = serialized.GetIterator();
                var seen = new HashSet<long>();
                var payloads = new List<TypeInfo>();
                var references = new List<Object>();
                var enter = true;
                while (property.Next(enter)) {
                    enter = PlayerGraph.EnterChildren(property);
                    if (property.propertyType is SerializedPropertyType.ObjectReference) {
                        if (!PlayerGraph.IsReference(property)) continue;
                        references.Add(property.objectReferenceValue);
                        Enqueue(property.objectReferenceValue, pending, keepPayload);
                        continue;
                    }
                    if (property.propertyType is not SerializedPropertyType.ManagedReference) continue;
                    if (!seen.Add(property.managedReferenceId)) { enter = false; continue; }
                    var node = property.managedReferenceValue;
                    if (node is null) continue;
                    var type = node.GetType();
                    if (!PlayerGraph.Contains(type)) { enter = false; continue; }
                    if (node is ITransitionPayload) {
                        keepPayload = true;
                        payloads.Add(type.GetTypeInfo());
                    }
                    // Unity exposes collection elements and nested references individually, including cycles.
                    // Keep their concrete serialization types, never List<> or array containers in their place.
                    if (node is not IUntypedNode && node is not IUntypedNodes && !type.IsArray && !(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))) {
                        payloads.Add(type.GetTypeInfo());
                    }
                    if (node is IUntypedTarget) {
                        var bound = property.FindPropertyRelative(nameof(TransitionTarget<UnityEngine.Object>.target))?.FindPropertyRelative(nameof(RiseOn.Serialization.SerObject<UnityEngine.Object>.value));
                        if (bound is not null) Enqueue(bound.objectReferenceValue, pending, true);
                    }
                    if (!type.IsGenericType) continue;
                    var definition = type.GetGenericTypeDefinition();
                    if (definition != typeof(TransitionProperty<,>) && definition != typeof(TransitionBranch<,>)) continue;
                    keepPayload |= definition == typeof(TransitionBranch<,>) || !type.GetGenericArguments()[1].IsValueType && type.GetGenericArguments()[1] != typeof(string);
                    var name = property.FindPropertyRelative(definition == typeof(TransitionProperty<,>) ? nameof(TransitionProperty<object, float>.member) : nameof(TransitionBranch<object, object>.path)).stringValue;
                    var target = type.GetGenericArguments()[0];
                    var declarations = MemberAccess.Declarations(target, name, definition == typeof(TransitionBranch<,>));
                    foreach (var declaration in declarations) { members.Add(declaration); memberAssets.Add((declaration, path)); }
                    var found = definition == typeof(TransitionBranch<,>) ? MemberAccess.FindPath(target, name) : new[] { MemberAccess.Find(target, name) };
                    if (found is null || found.Any(member => member is null)) {
                        // A visible declaration deliberately hiding the name is a valid no-op, including in Player.
                        if (declarations.Length is 0) Warn(path, warned, $"member '{name}' does not resolve on '{target}'");
                        continue;
                    }
                    members.UnionWith(found);
                    foreach (var member in found) memberAssets.Add((member, path));
                }

                if (keepPayload) {
                    foreach (var reference in references) Enqueue(reference, pending, true);
                    foreach (var concrete in payloads) {
                        payloadTypes.Add(concrete); members.Add(concrete); memberAssets.Add((concrete, path));

                    }
                }

                static void Warn(string path, HashSet<string> warned, string reason) {
                    if (warned.Add(path)) Debug.LogWarning($"RiseOn Transitions skipped a node in asset '{path}': {reason}.");
                }
            }
        }
    }
}