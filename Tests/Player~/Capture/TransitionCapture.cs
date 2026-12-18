using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using LitMotion;
using RiseOn.Transition.Editor;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    /// <summary>Manual evidence driver, run only on hiddendesk.<br/>Uses public Unity and RenderDoc APIs, without reflecting over Unity internals.</summary>
    public sealed class TransitionCapture : EditorWindow {
        private static string Directory => Environment.GetEnvironmentVariable("TRANSITIONS_CAPTURE_DIR") ?? Path.GetFullPath("Temp/TransitionCaptures");
        private static TransitionCapture window;
        private static TransitionSingle single;
        private static TransitionPriorityList priority;
        private static TransitionSingle package;
        private static GameObject owner;
        private static int stage;
        private static int settledRepaints;
        private static string theme;
        private static Rect anchor;
        private static Action<Rect> open;
        private static System.Collections.Generic.HashSet<EditorWindow> beforePicker;
        private static System.Collections.Generic.IEnumerable<EditorWindow> Pickers => beforePicker is null ? Enumerable.Empty<EditorWindow>() : Resources.FindObjectsOfTypeAll<EditorWindow>().Where(value => !beforePicker.Contains(value));
        private static PropertyTree tree;
        private static UnityEditor.Editor inspector;
        private static Action afterCapture;
        private static int capturedRepaints;
        private static double deadline;

        private static string ThemeMarker => Directory + "/theme-marker.txt";

        public static void SetTheme() {
            System.IO.Directory.CreateDirectory(Directory);
            RestoreThemeMarker();
            var value = Environment.GetEnvironmentVariable("F_THEME");
            if (value is "restore") {
                RestoreOriginalTheme();
            } else if (value is "read") {
                File.WriteAllText(Directory + "/original-theme.txt", EditorPrefs.HasKey("UserSkin") + ":" + EditorPrefs.GetInt("UserSkin", -1));
            } else if (value is "after") {
                File.WriteAllText(Directory + "/after-theme.txt", EditorPrefs.HasKey("UserSkin") + ":" + EditorPrefs.GetInt("UserSkin", -1));
            } else {
                // The marker is durable before the account-wide preference changes. A killed capture
                // therefore leaves enough information for the next harness start to restore exactly.
                File.WriteAllText(ThemeMarker, EditorPrefs.HasKey("UserSkin") + ":" + EditorPrefs.GetInt("UserSkin", -1));
                EditorPrefs.SetInt("UserSkin", value is "dark" ? 1 : 0);
            }
            Debug.Log("F_THEME_PREF " + value + "=" + EditorPrefs.HasKey("UserSkin") + ":" + EditorPrefs.GetInt("UserSkin", -1));
            static void RestoreOriginalTheme() {
            if (!File.Exists(Directory + "/original-theme.txt")) return;
            var parts = File.ReadAllText(Directory + "/original-theme.txt").Split(':');
            if (parts[0] is "True") EditorPrefs.SetInt("UserSkin", int.Parse(parts[1])); else EditorPrefs.DeleteKey("UserSkin");
        }

        }

        internal static string ThemeMarkerPath => ThemeMarker;
        internal static void RestoreThemeMarkerForTests(string path, Action<int> setSkin, Action deleteSkin) => RestoreThemeMarker(path, setSkin, deleteSkin);

        private static void RestoreThemeMarker() {
            RestoreThemeMarker(ThemeMarker, value => EditorPrefs.SetInt("UserSkin", value), () => EditorPrefs.DeleteKey("UserSkin"));
        }

        // Called explicitly by the manual capture transaction. Importing this helper must
        // never restore an account preference left by another Editor/capture process.
        private static void RestoreThemeMarker(string path, Action<int> setSkin, Action deleteSkin) {
            if (!File.Exists(path)) return;
            var parts = File.ReadAllText(path).Split(':');
            if (parts.Length != 2) throw new InvalidDataException("Corrupt theme marker");
            var had = bool.Parse(parts[0]);
            var value = int.Parse(parts[1]);
            if (had) setSkin(value); else deleteSkin();
            File.Delete(path);
            Debug.Log("F_THEME_MARKER_RESTORED");
        }

        public static void Run() {
            System.IO.Directory.CreateDirectory(Directory);
            TransitionGpuCapture.Initialize();
            AssetDatabase.DeleteAsset("Packages/com.riseon.transition/Tests/Editor/CapturePackage.asset");
            AssetDatabase.DeleteAsset("Assets/Transition/CaptureSingle.asset");
            AssetDatabase.DeleteAsset("Assets/Transition/CapturePriority.asset");
            theme = EditorGUIUtility.isProSkin ? "dark" : "light";
            File.AppendAllText(Directory + "/measurements.txt", $"Unity={Application.unityVersion} theme={theme} pointsToPixels={EditorGUIUtility.pixelsPerPoint}\r\n");
            single = ScriptableObject.CreateInstance<TransitionSingle>(); single.name = "Page Show";
            single.Set(new TransitionUnboundTarget<AssetTarget>().Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            priority = ScriptableObject.CreateInstance<TransitionPriorityList>(); priority.name = "Page Cover"; priority.SetTargetType<AssetTarget>();
            priority.Priority.Items.Add(TransitionPriorityItem.FromAsset(single));
            priority.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>().Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(8), Ease.Linear))));
            package = Object.Instantiate(single); package.name = "Package Page Show";
            AssetDatabase.CreateAsset(package, "Packages/com.riseon.transition/Tests/Editor/CapturePackage.asset");
            if (!AssetDatabase.IsValidFolder("Assets/Transition")) AssetDatabase.CreateFolder("Assets", "Transition");
            AssetDatabase.CreateAsset(single, "Assets/Transition/CaptureSingle.asset"); AssetDatabase.CreateAsset(priority, "Assets/Transition/CapturePriority.asset");
            owner = new GameObject("Page"); var target = owner.AddComponent<AssetTarget>(); var host = owner.AddComponent<AssetUseHost>();
            host.assigned.Asset = single; host.assigned.Target = target; host.supplied.Asset = priority;
            host.assigned.Custom.Add(target).Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(6), Ease.Linear));
            host.supplied.Custom.Items.Add(TransitionPriorityItem.FromAsset(single));
            var child = new GameObject("Content"); child.transform.SetParent(owner.transform); child.AddComponent<AssetTarget>();
            window = CreateInstance<TransitionCapture>(); window.titleContent = new GUIContent("Transitions release capture"); window.position = new Rect(40, 80, 340, 640); window.ShowUtility(); window.Focus();
            stage = 0; settledRepaints = 0; deadline = EditorApplication.timeSinceStartup + 600; EditorApplication.update += Tick;

            static void Tick() {
                try {
                    if (EditorApplication.timeSinceStartup >= deadline) throw new TimeoutException("Capture liveness deadline (10 minutes) expired while waiting for actual repaint events.");
                    if (afterCapture is not null) {
                        if (capturedRepaints is < 3) { window.Repaint(); return; }
                        var completed = TransitionGpuCapture.End();
                        File.AppendAllText(Directory + "/measurements.txt", $"GPU_END success={completed} repaints={capturedRepaints}\r\n");
                        if (!completed) throw new InvalidOperationException("RenderDoc refused to complete the capture.");
                        var action = afterCapture; afterCapture = null; action();
                        settledRepaints = 0; deadline = EditorApplication.timeSinceStartup + 600;
                        if (window) window.Repaint();
                        return;
                    }
                    if (settledRepaints is < 3) { window.Repaint(); return; }
                    settledRepaints = 0; deadline = EditorApplication.timeSinceStartup + 600;
                    switch (stage++) {
                        case 0: Show(single); window.position = new Rect(40, 80, 340, 640); break;
                        case 1: Capture("single-340", () => window.position = new Rect(40, 80, 700, 640)); break;
                        case 2: Capture("single-700", () => { Show(priority); window.position = new Rect(40, 80, 340, 640); }); break;
                        case 3: Capture("priority-340", () => Show(package)); break;
                        case 4: Capture("package-readonly-340", () => Show(owner.GetComponent<AssetUseHost>())); break;
                        case 5: Capture("forms-asset-340", () => { owner.GetComponent<AssetUseHost>().assigned.Source = TransitionSource.Custom; owner.GetComponent<AssetUseHost>().supplied.Source = TransitionSource.Custom; tree.UpdateTree(); }); break;
                        case 6: Capture("forms-custom-340", () => { open = rect => TransitionAssetPicker.Type(rect, typeof(AssetTarget), _ => { }); window.Repaint(); }); break;
                        case 7: Capture("picker-type", () => { ClosePickers(); open = rect => TransitionAssetPicker.Open(rect, typeof(AssetTarget), true, _ => { }); window.Repaint(); }); break;
                        case 8: Capture("picker-single", () => { ClosePickers(); open = rect => TransitionAssetPicker.Open(rect, typeof(AssetTarget), false, _ => { }); window.Repaint(); }); break;
                        case 9: Capture("picker-supplied", () => { ClosePickers(); open = rect => RiseOn.Core.Editor.SearchWindow.ChoiceSearchWindow.Open(rect, "Target", TransitionAssetPicker.Targets(owner, typeof(AssetTarget)), (Object _) => { }); window.Repaint(); }); break;
                        case 10: Capture("picker-target", () => { ClosePickers(); Show(owner.GetComponent<AssetUseHost>()); }); break;
                        case 11:
                            open = anchorRect => ChoiceSearchWindow.Open(new Rect(152, 0, 120, 22), "", Enum.GetValues(typeof(TransitionSource)).Cast<TransitionSource>().Select(value => new SearchChoice<TransitionSource>(ChoiceFieldUtility.NameOf(value), value)), (TransitionSource _) => { }, selected: TransitionSource.Custom, search: false);
                            break;
                        case 12: Capture("picker-source", () => { ClosePickers(); Show(priority); }); break;
                        case 13:
                            open = anchorRect => ChoiceSearchWindow.Open(new Rect(20, 44, 66, 22), "", Enum.GetValues(typeof(TransitionItemSource)).Cast<TransitionItemSource>().Select(value => new SearchChoice<TransitionItemSource>(ChoiceFieldUtility.NameOf(value), value)), (TransitionItemSource _) => { }, selected: TransitionItemSource.Asset, search: false);
                            break;
                        case 14: Capture("picker-item-kind", () => { ClosePickers(); open = rect => NodeUtils.ShowAdd(rect, typeof(AssetTarget), true, _ => { }); window.Repaint(); }); break;
                        case 15: Capture("picker-member", () => { ClosePickers(); Show(priority); window.position = new Rect(40, 80, 700, 640); }); break;
                        case 16: Capture("priority-700", () => Show(package)); break;
                        case 17: Capture("package-readonly-700", () => { owner.GetComponent<AssetUseHost>().assigned.Source = TransitionSource.Asset; owner.GetComponent<AssetUseHost>().supplied.Source = TransitionSource.Asset; Show(owner.GetComponent<AssetUseHost>()); }); break;
                        case 18: Capture("forms-asset-700", () => { owner.GetComponent<AssetUseHost>().assigned.Source = TransitionSource.Custom; owner.GetComponent<AssetUseHost>().supplied.Source = TransitionSource.Custom; tree.UpdateTree(); }); break;
                        case 19: Capture("forms-custom-700", () => Finish(0)); break;
                    }
                    window?.Repaint();
                } catch (Exception error) { Debug.LogException(error); Finish(3); }

                static void Capture(string label, Action then) {
                    var only = Environment.GetEnvironmentVariable("F_CAPTURE_LABELS");
                    if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(label)) { then(); return; }
                    if (label is "picker-type") {
                        foreach (var popup in Pickers) {
                            var search = popup.rootVisualElement.Q<UnityEditor.UIElements.ToolbarSearchField>();
                            if (search is not null) search.value = "AssetTarget";
                        }
                    }
                    File.AppendAllText(Directory + "/measurements.txt", $"GPU_BEGIN theme={theme} label={label} host={window.position} ppp={EditorGUIUtility.pixelsPerPoint}\r\n");
                    foreach (var popup in Pickers) {
                        File.AppendAllText(Directory + "/measurements.txt", $"POPUP {label} {popup.titleContent.text} rect={popup.position}\r\n");
                    }
                    TransitionGpuCapture.Begin(Directory + "/" + theme + "-" + label);
                    capturedRepaints = 0; deadline = EditorApplication.timeSinceStartup + 600;
                    afterCapture = then;
                    window.Repaint();
                    foreach (var popup in Pickers) popup.Repaint();
                }

                static void Show(Object value) {
                    if (inspector) DestroyImmediate(inspector); inspector = null; tree?.Dispose(); tree = null;
                    if (value is TransitionAsset) inspector = UnityEditor.Editor.CreateEditor(value);
                    else { tree = PropertyTree.Create(new SerializedObject(value)); foreach (var property in tree.EnumerateTree(true)) property.State.Expanded = true; }
                }

                static void Finish(int code) {
                    try {
                        EditorApplication.update -= Tick; ClosePickers(); if (window) window.Close();
                        if (inspector) DestroyImmediate(inspector); tree?.Dispose(); if (owner) DestroyImmediate(owner);
                        AssetDatabase.DeleteAsset("Packages/com.riseon.transition/Tests/Editor/CapturePackage.asset"); AssetDatabase.DeleteAsset("Assets/Transition/CaptureSingle.asset"); AssetDatabase.DeleteAsset("Assets/Transition/CapturePriority.asset");
                        AssetDatabase.SaveAssets();
                        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    } finally {
                        RestoreThemeMarker();
                        EditorApplication.Exit(code);
                    }
                }
                static void ClosePickers() {
                    foreach (var popup in Pickers.ToArray()) popup.Close();
                }
            }
        }

        private void OnGUI() {
            anchor = new Rect(8, 8, position.width - 16, 22);
            if (open is not null) { var action = open; open = null; beforePicker = Resources.FindObjectsOfTypeAll<EditorWindow>().ToHashSet(); action(anchor); }
            if (inspector is TransitionAssetEditor assetEditor) {
                var root = ((TransitionAssetEditor)assetEditor).tree.GetPropertyAtPath(inspector.target is TransitionSingle ? nameof(TransitionSingle.transition) : nameof(TransitionPriorityList.priority));
                // Change expansion only at Layout so Repaint uses the same control graph.
                if (Event.current.type is EventType.Layout) RiseOn.Core.Editor.Section.SetExpandedRecursively(root, true);
                inspector.OnInspectorGUI();
            } else { tree?.Draw(false); }
            if (Event.current.type is EventType.Repaint) {
                settledRepaints++;
                if (afterCapture is not null) capturedRepaints++;
            }
        }

    }
}