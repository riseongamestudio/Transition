using System;

using System.Collections.Generic;

using System.Linq;

using RiseOn.Core.Editor;

using UnityEditor;

using UnityEditor.Build;

using UnityEditor.Build.Reporting;

using UnityEditor.SceneManagement;

using UnityEngine;

using UnityEngine.SceneManagement;

using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {

    /// <summary>Uses Unity's serialized graph, including nested fields and prefab overrides.<br/>Hidden, inactive sources are retained but do not participate in validation.</summary>

    [InitializeOnLoad]

    internal sealed class TransitionUses : BuildPlayerProcessor, IPreprocessBuildWithReport {

        private static string[] buildScenes;

        public override int callbackOrder => -100;

        public override void PrepareForBuild(BuildPlayerContext context) { buildScenes = context.BuildPlayerOptions.scenes; }

        static TransitionUses() {

            UnityEditor.Editor.finishedDefaultHeaderGUI += DrawErrors;

            static void DrawErrors(UnityEditor.Editor editor) {

                if (editor.target is TransitionAsset) return;

                foreach (var owner in editor.targets) SettingsIssue.Draw(Inspect(owner, editor.targets));

            }

        }

        internal static IEnumerable<(string Path, ITransitionField Field)> Fields(Object owner, bool activeOnly = true) {

            if (!owner) yield break;

            using var serialized = new SerializedObject(owner);

            using var property = serialized.GetIterator();

            var enter = true;

            var seen = new HashSet<long>();

            while (property.Next(enter)) {

                enter = PlayerGraph.EnterChildren(property);

                if (activeOnly && !IsActive(property)) { enter = false; continue; }

                if (property.propertyType is SerializedPropertyType.ManagedReference && !seen.Add(property.managedReferenceId)) { enter = false; continue; }

                if (property.isArray || property.propertyType is not (SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference)) continue;

                // boxedValue is undefined for several native Unity structs. Only box our serializable field forms;

                // traversal still enters every other container, including arrays and nested game-owned classes.

                object value;

                if (property.propertyType is SerializedPropertyType.ManagedReference) value = property.managedReferenceValue;

                else if (property.type is nameof(AssignedTransition) || property.type.StartsWith("SuppliedTransition", StringComparison.Ordinal)) value = property.boxedValue;

                else continue;

                if (value is not ITransitionField field) continue;

                yield return (property.propertyPath, field);

            }

        }

        // Called before descending, so skipping a source also skips every hidden descendant.

        internal static bool IsActive(SerializedProperty property) {
            // Only these source-dependent children can be hidden. Avoid resolving a parent
            // by property path for every unrelated element of a large serialized array.
            if (property.name is not ("custom" or "asset" or "target" or "transition" or "targetType")) return true;

            var path = property.propertyPath;

            var separator = path.LastIndexOf('.');

            if (separator is < 0) return true;

            using var parent = property.serializedObject.FindProperty(path[..separator]);

            if (parent is null || parent.isArray) return true;

            var field = parent.type is nameof(AssignedTransition) || parent.type.StartsWith("SuppliedTransition", StringComparison.Ordinal);

            if (field && parent.boxedValue is ITransitionField) {

                var custom = parent.FindPropertyRelative(nameof(AssignedTransition.source)).enumValueIndex is (int)TransitionSource.Custom;

                return property.name switch { "custom" => custom, "asset" or "target" => !custom, _ => true };

            }

            if (parent.type is nameof(TransitionPriorityItem) && parent.boxedValue is TransitionPriorityItem) {

                var inline = parent.FindPropertyRelative(nameof(TransitionPriorityItem.source)).enumValueIndex is not (int)TransitionItemSource.Asset;

                return property.name switch { "transition" or "targetType" => inline, "asset" => !inline, _ => true };

            }

            return true;

        }

        internal static SettingsIssue[] Inspect(Object owner, Object[] selection = null) => Fields(owner).Select(use => {

                var repair = false;

                var error = use.Field is AssignedTransition assigned ? assigned.Validate(owner, out repair) : use.Field.Validate(owner);

                return (use.Path, Error: error, Repair: repair);

            }).Where(use => use.Error is not null).Select(use => {

                var repair = use.Repair;

                return new SettingsIssue(BuildTarget.NoTarget, true, $"{owner.name}/{use.Path}: {use.Error}", repair ? "Fix target" : "Select owner", () => {

                    if (repair) TransitionUseRepair.Repair(selection ?? new[] { owner }, use.Path);

                    else { Selection.activeObject = owner; EditorGUIUtility.PingObject(owner); }

                }, owner, use.Path);

            }).ToArray();

        internal static IEnumerable<SettingsIssue> Scan(IEnumerable<string> paths, TransitionAsset find = null) {

            // Each synchronous scan gets a fresh cache. Do not persist snapshots across asset
            // edits, project changes, or separate active-only/find scans.
            var edges = new Dictionary<Object, Object[]>();
            var fields = new Dictionary<Object, (string Path, ITransitionField Field)[]>();

            foreach (var path in PlayerGraph.UsePaths(paths).OrderBy(path => path, StringComparer.Ordinal)) {

                if (path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) {

                    var scene = SceneManager.GetSceneByPath(path);

                    var opened = !scene.IsValid() || !scene.isLoaded;

                    if (opened) scene = EditorSceneManager.OpenPreviewScene(path);

                    try {

                        foreach (var issue in SceneIssues(scene, find, edges, fields)) yield return issue;

                    } finally { if (opened) EditorSceneManager.ClosePreviewScene(scene); }

                } else {

                    var roots = PlayerGraph.Roots(path).ToArray();

                    foreach (var owner in PlayerGraph.Objects(roots, find is null, edges)) {

                        foreach (var issue in Issues(owner, AssetDatabase.GetAssetPath(owner), find, roots.Contains(owner), fields)) yield return issue;

                    }

                }

            }

        }

        private static IEnumerable<SettingsIssue> SceneIssues(Scene scene, TransitionAsset find = null, IDictionary<Object, Object[]> edges = null, IDictionary<Object, (string Path, ITransitionField Field)[]> fields = null) {

            return PlayerGraph.Objects(scene.GetRootGameObjects(), find is null, edges).SelectMany(owner => Issues(owner, AssetDatabase.Contains(owner) ? AssetDatabase.GetAssetPath(owner) : scene.path, find, false, fields));

        }

        internal static void ValidateScene(Scene scene) => Validate(SceneIssues(scene).ToArray());

        private static IEnumerable<SettingsIssue> Issues(Object owner, string path, TransitionAsset find, bool validateDefinition = true, IDictionary<Object, (string Path, ITransitionField Field)[]> fields = null) {

            // A scene opened only for the scan is closed before the result is drawn. Keep the persistent scene

            // asset as its navigation target, never a component that will have been destroyed by that close.

            var context = AssetDatabase.Contains(owner) ? owner : AssetDatabase.LoadMainAssetAtPath(path);

            Action ping = () => { if (!context) return; Selection.activeObject = context; EditorGUIUtility.PingObject(context); };

            IEnumerable<(string Path, ITransitionField Field)> uses;
            if (fields is not null && AssetDatabase.Contains(owner)) {
                if (!fields.TryGetValue(owner, out var cached)) fields[owner] = cached = Fields(owner, find is null).ToArray();
                uses = cached;
            } else uses = Fields(owner, find is null);
            foreach (var use in uses) {

                if (find) {

                    if (use.Field.StoredAsset != find) continue;

                    yield return SettingsIssue.Info(path + " · " + owner.name + "/" + use.Path, "Ping", ping);

                } else if (use.Field.Validate(owner) is { } error) yield return new SettingsIssue(BuildTarget.NoTarget, true, path + " · " + use.Path + ": " + error, "Ping", ping, context, context == owner ? use.Path : null);

            }

            if (owner is TransitionAsset definition) {

                if (!find && validateDefinition && definition.Error is { } error) yield return new SettingsIssue(BuildTarget.NoTarget, true, path + ": " + error, "Ping", ping, context, nameof(TransitionAsset.targetType));

                if (find && definition is TransitionPriorityList list && list.priority.items.Any(item => item is not null && item.asset == find)) yield return SettingsIssue.Info(path + " · Priority item", "Ping", ping);

            }

        }

        internal static IEnumerable<SettingsIssue> Find(TransitionAsset asset) {

            return Scan(PlayerGraph.UsePaths(), asset);

        }

        internal static string[] BuildInputs(IEnumerable<string> scenes) {

            return PlayerGraph.Inputs(scenes);

        }

        internal static SettingsIssue[] BuildIssues(IEnumerable<string> paths) => Scan(paths).ToArray();

        // Explicit asset inspection does not silently skip definitions stored under Editor.
        internal static SettingsIssue[] InspectAsset(TransitionAsset asset) => Issues(asset, AssetDatabase.GetAssetPath(asset), null).ToArray();

        internal static void ValidateBuild(IEnumerable<string> paths) {

            Validate(BuildIssues(paths));

        }

        private static void Validate(SettingsIssue[] issues) {

            if (issues.Length is > 0) throw new BuildFailedException("Broken transition uses:\n" + string.Join("\n", issues.Select(issue => issue.Message)));

        }

        public void OnPreprocessBuild(BuildReport report) {

            var roots = buildScenes ?? EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();

            // Scene validation happens after all processors, when the final scene closes.

            ValidateBuild(BuildInputs(roots).Where(path => !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)));

        }

        [MenuItem("RiseOn/Tools/Check Transition Uses", priority = 2000)]

        internal static void Check() {

            var roots = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path);

            // The on-demand diagnostic includes both owners; build callbacks validate each owner separately.

            var issues = BuildIssues(PlayerGraph.Inputs(roots, true));

            TransitionUsesWindow.Show(issues);

            Debug.Log($"Transition uses: {issues.Length} broken uses.");

        }

    }

    internal sealed class TransitionUsesWindow : EditorWindow {

        private SettingsIssue[] issues = Array.Empty<SettingsIssue>();

        internal static void Show(SettingsIssue[] issues) { var window = GetWindow<TransitionUsesWindow>("Transition uses"); window.issues = issues; window.Show(); }

        private void OnGUI() {

            if (issues.Length is 0) HelpBoxUtility.Draw("No broken transition uses.", MessageType.Info);

            else SettingsIssue.Draw(issues);

        }

    }

}