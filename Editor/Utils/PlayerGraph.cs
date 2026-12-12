using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.Build;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions.Editor {
    /// <summary>Shares the active Player assembly graph and the serialized object graph that Unity ships.<br/>
    /// Prefab inheritance metadata is not a reference to an independently shipped asset.</summary>
    internal static class PlayerGraph {
        internal static HashSet<string> assemblies;
        private static BuildTarget target;
        private static string codeFingerprint;

        static PlayerGraph() {
            EditorApplication.projectChanged += () => assemblies = null;
            CompilationPipeline.compilationStarted += _ => { assemblies = null; codeFingerprint = null; };
        }

        internal static string CodeFingerprint {
            get {
                if (codeFingerprint is not null) return codeFingerprint;
                var compiled = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
                var files = compiled.Select(assembly => assembly.outputPath).Concat(compiled.SelectMany(assembly => assembly.compiledAssemblyReferences))
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path => path, StringComparer.Ordinal);
                using var algorithm = System.Security.Cryptography.SHA256.Create();
                var inputs = files.Select(path => {
                    using var stream = File.OpenRead(path);
                    return path + ":" + Convert.ToBase64String(algorithm.ComputeHash(stream));
                });
                return codeFingerprint = Hash128.Compute(Application.unityVersion + "\n" + string.Join("\n", inputs)).ToString();
            }
        }
        internal static event Func<IEnumerable<string>> ContentInputs;

        internal static string[] Inputs(IEnumerable<string> scenes, bool content = false) {
            var roots = new HashSet<string>(scenes ?? Array.Empty<string>(), StringComparer.Ordinal);
            roots.UnionWith(Resources);
            roots.UnionWith(SettingsRoots().Where(value => value).Select(AssetDatabase.GetAssetPath));
            if (content && ContentInputs is not null) foreach (Func<IEnumerable<string>> provider in ContentInputs.GetInvocationList()) roots.UnionWith(provider());
            return UsePaths(roots).OrderBy(path => path, StringComparer.Ordinal).ToArray();

            static IEnumerable<Object> SettingsRoots() {
                foreach (var asset in PlayerSettings.GetPreloadedAssets()) if (asset) yield return asset;
                var platform = NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget)).TargetName;
                QualitySettings.GetRenderPipelineAssetsForPlatform<RenderPipelineAsset>(platform, out var pipelines, out var allOverridden);
                if (!allOverridden && GraphicsSettings.defaultRenderPipeline) pipelines.Add(GraphicsSettings.defaultRenderPipeline);
                foreach (var pipeline in pipelines) {
                    yield return pipeline;
                    var settings = GraphicsSettings.GetSettingsForRenderPipeline(pipeline.pipelineType);
                    if (settings) yield return settings;
                }
            }
        }

        // Apply one eligibility rule to discovery, diagnostics, and build inputs. Candidates
        // differ by scope; eligibility never depends on a package's vendor or mutability.
        internal static IEnumerable<string> UsePaths(IEnumerable<string> paths = null) {
            return (paths ?? AssetDatabase.GetAllAssetPaths()).Where(path => !string.IsNullOrEmpty(path)
                && (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal))
                && IsPath(path) && !AssetDatabase.IsValidFolder(path) && AssetDatabase.GetMainAssetTypeAtPath(path) is not null)
                .Distinct(StringComparer.Ordinal);
        }



        internal static bool Contains(Type type) {
            if (type is null || type.ContainsGenericParameters) return false;
            if (assemblies is null || target != EditorUserBuildSettings.activeBuildTarget) {
                target = EditorUserBuildSettings.activeBuildTarget;
                var player = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
                assemblies = player.Select(assembly => assembly.name)
                    .Concat(player.SelectMany(assembly => assembly.assemblyReferences).Select(assembly => assembly.name))
                    .Concat(player.SelectMany(assembly => assembly.compiledAssemblyReferences).Select(path => System.Reflection.AssemblyName.GetAssemblyName(path).Name)).ToHashSet(StringComparer.Ordinal);
            }
            return assemblies.Contains(type.Assembly.GetName().Name)
                && (!type.HasElementType || Contains(type.GetElementType()))
                && (!type.IsGenericType || type.GetGenericArguments().All(Contains));
        }

        internal static bool IsPath(string path) => !path.Split('/').Any(folder => folder.Equals("Editor", StringComparison.OrdinalIgnoreCase));

        internal static bool Contains(Object value) {
            if (!value || !IsPath(AssetDatabase.GetAssetPath(value))) return false;
            // Native imported assets can have Editor API wrappers (for example AnimatorController).
            // Their serialized runtime objects still ship. Only script instances require Player membership.
            if (value is MonoBehaviour or ScriptableObject && !Contains(value.GetType())) return false;
            for (var current = TransitionOwner.GameObject(value)?.transform; current; current = current.parent) if (current.CompareTag("EditorOnly")) return false;
            return true;
        }

        internal static bool IsReference(SerializedProperty property) {
            return property.propertyType is SerializedPropertyType.ObjectReference
                && property.propertyPath is not ("m_CorrespondingSourceObject" or "m_PrefabInstance" or "m_PrefabAsset" or "m_Script");
        }

        internal static IEnumerable<Object> Roots(string path) {
            // LoadAllAssetsAtPath also exposes a prefab's internal inheritance object. Only its merged
            // GameObject hierarchy is a shipped root; that internal object points back to the base.
            return path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                ? new Object[] { AssetDatabase.LoadAssetAtPath<GameObject>(path) } : AssetDatabase.LoadAllAssetsAtPath(path);
        }

        internal static IEnumerable<Object> Objects(IEnumerable<Object> roots, bool activeOnly = false) {
            var pending = new Queue<Object>(roots);
            var seen = new HashSet<int>();
            while (pending.TryDequeue(out var value)) {
                if (!Contains(value) || !seen.Add(value.GetInstanceID())) continue;
                yield return value;
                if (value is GameObject root) {
                    foreach (var component in root.GetComponents<Component>()) pending.Enqueue(component);
                    foreach (Transform child in root.transform) pending.Enqueue(child.gameObject);
                }
                using var serialized = new SerializedObject(value);
                using var property = serialized.GetIterator();
                var enter = true;
                var references = new HashSet<long>();
                while (property.Next(enter)) {
                    enter = !activeOnly || TransitionUses.IsActive(property);
                    if (!enter) continue;
                    if (property.propertyType is SerializedPropertyType.ManagedReference && !references.Add(property.managedReferenceId)) { enter = false; continue; }
                    if (IsReference(property)) pending.Enqueue(property.objectReferenceValue);
                }
            }
        }

        internal static IEnumerable<string> Resources => AssetDatabase.GetAllAssetPaths().Where(path => path.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) is >= 0 && IsPath(path) && !AssetDatabase.IsValidFolder(path));
    }
}