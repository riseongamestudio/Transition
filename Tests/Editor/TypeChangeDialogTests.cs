using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using RiseOn.Utils.Editor.SearchWindow;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class TypeChangeDialogTests {
        public IEnumerator InspectorPickerNamesBothTypesAndCancelPreservesThePayload() {
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); asset.Set(new TransitionUnboundTarget<AssetTarget>());
            asset.transition.TryAdd(new TransitionProperty<AssetTarget, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), LitMotion.Ease.Linear)));
            var inspector = EditorResourcesAttribute.Keep(UnityEditor.Editor.CreateEditor(asset));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Inspector = inspector; window.ShowUtility();
            try {
                yield return null;
                var opened = false;
                window.ExtraDraw = () => {
                    inspector.OnInspectorGUI();
                    if (opened || Event.current.type is not EventType.Repaint) return;
                    opened = true;
                    TransitionAssetEditor.OpenType((TransitionAssetEditor)inspector, new Rect(40, 40, 340, 20));
                };
                yield return PublicPickerInput.WaitForOpen(window);
                window.ExtraDraw = null;
                var picker = Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>().Single();
                string title = null; string message = null; var observed = new System.Collections.Generic.List<string>();
                Assert.That(asset.transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
                using var observing = new CancellationTokenSource();
                var watcher = new Thread(() => {
                    var until = DateTime.UtcNow.AddSeconds(2 * PublicPickerInput.LivenessSeconds);
                    while (!observing.IsCancellationRequested && DateTime.UtcNow < until && title is null) {
                        EnumWindows((handle, _) => {
                            if (observing.IsCancellationRequested || DateTime.UtcNow >= until) return false;
                            GetWindowThreadProcessId(handle, out var process);
                            if (process != (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return true;
                            var text = ReadText(handle);
                            var body = new StringBuilder();
                            EnumChildWindows(handle, (child, _) => { if (observing.IsCancellationRequested || DateTime.UtcNow >= until) return false; var value = ReadText(child); body.AppendLine(value); return true; }, IntPtr.Zero);
                            observed.Add(text + " | " + body);
                            if (!(text + " " + body).Contains("GameObject")) return true;
                            title = text + " " + body; message = body.ToString(); PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero); return false;
                        }, IntPtr.Zero);
                        Thread.Sleep(30);
                    }
                }) { IsBackground = true };
                watcher.Start();
                try { var input = PublicPickerInput.Choose(nameof(GameObject)); while (input.MoveNext()) yield return input.Current; }
                finally { observing.Cancel(); }
                var deadline = UnityEditor.EditorApplication.timeSinceStartup + PublicPickerInput.LivenessSeconds;
                while (watcher.IsAlive && UnityEditor.EditorApplication.timeSinceStartup < deadline) yield return null;
                Assert.That(watcher.IsAlive, Is.False, "The native dialog observer has a hard deadline.");
                Debug.Log("B4_INSPECTOR_DIALOG title=" + title + " message=" + message + " target=" + asset.TargetType + " windows=" + string.Join(";;", observed.Distinct()));
                Assert.That(title, Is.Not.Null);
                Assert.That(title, Does.Contain("AssetTarget")); Assert.That(title, Does.Contain("GameObject"));
                Assert.That(asset.TargetType, Is.EqualTo(typeof(AssetTarget))); Assert.That(asset.transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
                picker.Close();
            } finally {
                foreach (var picker in Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>()) picker.Close();
                window.Inspector = null; window.Close(); Object.DestroyImmediate(inspector); Object.DestroyImmediate(asset);
            }
        }
        public IEnumerator InlinePickerNamesEveryOldTypeAndCancelPreservesBothPayloads() {
            var first = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            var second = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            first.SetTargetType<UnityEngine.Object>(); second.SetTargetType<UnityEngine.Object>();
            first.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>().Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), LitMotion.Ease.Linear))));
            second.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<Transform>().Add(value => value.localPosition, new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), LitMotion.Ease.Linear))));
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { first, second }));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<Round4TreeWindow>()); window.Tree = tree; window.Path = nameof(TransitionPriorityList.priority);
            window.position = new Rect(40, 40, 500, 350); window.ShowUtility();
            try {
                for (var i = 0; i < 8; i++) yield return null;
                foreach (var property in tree.EnumerateTree(true)) property.State.Expanded = true;
                for (var i = 0; i < 12; i++) { tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority)).Children[nameof(TransitionPriority.items)].Children[0].State.Expanded = true; window.Repaint(); yield return null; }
                // The section header, item header and indented Target type are the
                // first three layout rows. Dispatch the actual dropdown mouse event.
                ChoiceSearchWindow picker = null;
                var inlineOpeningDeadline = EditorApplication.timeSinceStartup + PublicPickerInput.LivenessSeconds;
                for (var y = 42; y < 65 && !picker && EditorApplication.timeSinceStartup < inlineOpeningDeadline; y += 4) {
                    tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority)).Children[nameof(TransitionPriority.items)].Children[0].State.Expanded = true;
                    window.Focus();
                    Debug.Log("FIX5_INLINE_SEND y=" + y);
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(250, y) });
                    // Release even when the press itself opened the dropdown.
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = new Vector2(250, y) });
                    picker = Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>().FirstOrDefault();
                    if (!picker) yield return null;
                }
                Assert.That(picker, Is.Not.Null, "The real inline Target type dropdown must receive a complete click and open within its liveness deadline.");
                string observed = null;
                using var observing = new CancellationTokenSource();
                var watcher = new Thread(() => {
                    var until = DateTime.UtcNow.AddSeconds(2 * PublicPickerInput.LivenessSeconds);
                    while (!observing.IsCancellationRequested && DateTime.UtcNow < until && observed is null) {
                        EnumWindows((handle, _) => {
                            if (observing.IsCancellationRequested || DateTime.UtcNow >= until) return false;
                            GetWindowThreadProcessId(handle, out var process);
                            if (process != (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return true;
                            var body = new StringBuilder(ReadText(handle));
                            EnumChildWindows(handle, (child, _) => { if (observing.IsCancellationRequested || DateTime.UtcNow >= until) return false; body.AppendLine(ReadText(child)); return true; }, IntPtr.Zero);
                            if (!body.ToString().Contains("GameObject")) return true;
                            observed = body.ToString(); PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero); return false;
                        }, IntPtr.Zero);
                        Thread.Sleep(30);
                    }
                }) { IsBackground = true };
                watcher.Start();
                try { var input = PublicPickerInput.Choose(nameof(GameObject)); while (input.MoveNext()) yield return input.Current; }
                finally { observing.Cancel(); }
                var deadline = EditorApplication.timeSinceStartup + PublicPickerInput.LivenessSeconds;
                while (watcher.IsAlive && EditorApplication.timeSinceStartup < deadline) yield return null;
                Assert.That(watcher.IsAlive, Is.False);
                Debug.Log("B4_INLINE_DIALOG " + observed);
                Assert.That(observed, Does.Contain("AssetTarget")); Assert.That(observed, Does.Contain("Transform")); Assert.That(observed, Does.Contain("→ GameObject"));
                Assert.That(first.Priority.Items[0].TargetType, Is.EqualTo(typeof(AssetTarget))); Assert.That(second.Priority.Items[0].TargetType, Is.EqualTo(typeof(Transform)));
                Assert.That(first.Priority.Items[0].transition.Nodes.Cast<object>().Count(), Is.EqualTo(1)); Assert.That(second.Priority.Items[0].transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
            } finally {
                foreach (var picker in Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>()) picker.Close();
                window.Tree = null; window.Close(); Object.DestroyImmediate(first); Object.DestroyImmediate(second);
            }
        }

        private delegate bool Enumerate(IntPtr handle, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(Enumerate callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, Enumerate callback, IntPtr data);
        private static string ReadText(IntPtr handle) {
            var text = new StringBuilder(2048);
            SendMessageTimeout(handle, 0x000D, (UIntPtr)text.Capacity, text, 2, 250, out _);
            return text.ToString();

            [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, ExactSpelling = true)]
            static extern IntPtr SendMessageTimeout(IntPtr handle, uint message, UIntPtr count, StringBuilder text, uint flags, uint timeout, out UIntPtr result);
        }
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    }
}