using System;
using System.Collections;
using System.Linq;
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
    public sealed class ObjectFieldActivationTests {
        [UnityTest]
        public IEnumerator PreviewAndOwnedTargetFieldsInterceptMouseAndKeyDownOnly() {
            var root = EditorResourcesAttribute.Keep(new GameObject("Picker owner"));
            var host = root.AddComponent<DrawerAuditHost>();
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
            var property = tree.GetPropertyAtPath(nameof(DrawerAuditHost.transition));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            window.position = new Rect(40, 40, 340, 160);
            var field = new Rect(8, 8, 300, 22);
            var own = false;
            var before = Resources.FindObjectsOfTypeAll<EditorWindow>();
            window.ExtraDraw = () => {
                TargetFieldUtils.Draw<AssetTarget>(field, null, out _, onPicked: _ => { }, property: own ? property : null);
            };
            window.ShowUtility(); window.Focus();
            try {
                foreach (var owned in new[] { false, true }) foreach (var keyboard in new[] { false, true }) {
                    own = owned;
                    var deadline = EditorApplication.timeSinceStartup + 5;
                    for (var frame = 0; frame < 8; frame++) { window.Repaint(); yield return null; }
                    if (keyboard) {
                        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = new Vector2(40, 16) });
                        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = 1, mousePosition = new Vector2(40, 16) });
                        // Commands remain on Unity's native ObjectField path; only mouse and KeyDown are intercepted.
                        foreach (var kind in new[] { EventType.ValidateCommand, EventType.ExecuteCommand })
                            window.SendEvent(new Event { type = kind, commandName = "SelectObject" });
                        Assert.That(Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>(), Is.Empty, "Validation cannot open a pack popup.");
                        window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return });
                    } else {
                        window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = new Vector2(field.xMax - 9, 16) });
                        window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = 1, mousePosition = new Vector2(field.xMax - 9, 16) });
                    }
                    while (!Resources.FindObjectsOfTypeAll<EditorWindow>().Except(before).Any(w => w != window)
                           && EditorApplication.timeSinceStartup < deadline) { window.Repaint(); yield return null; }
                    var popups = Resources.FindObjectsOfTypeAll<EditorWindow>().Except(before).Where(w => w != window).ToArray();
                    Assert.That(popups, Is.Not.Empty, $"Activation must open its picker within five seconds: owned={owned}, keyboard={keyboard}.");
                    Assert.That(Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>().Length, Is.EqualTo(owned ? 1 : 0), "Preview uses native selection; an owned field opens exactly one pack picker.");
                    foreach (var popup in popups) if (popup) popup.Close();
                    for (var frame = 0; frame < 8; frame++) yield return null;
                    window.Focus();
                }
            } finally {
                window.ExtraDraw = null;
                foreach (var popup in Resources.FindObjectsOfTypeAll<EditorWindow>().Except(before).Where(w => w != window)) if (popup) popup.Close();
                window.Close();
            }
        }

        [UnityTest]
        public IEnumerator AssetFieldCommandsStayNativeAndKeyDownOpensOnce() {
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            var opens = 0;
            window.position = new Rect(40, 40, 340, 160);
            window.ExtraDraw = () => {
                TransitionAssetPicker.ObjectField(new Rect(8, 8, 300, 22), null, typeof(TransitionSingle), _ => { }, _ => opens++, value => value);
            };
            window.ShowUtility(); window.Focus();
            try {
                for (var frame = 0; frame < 8; frame++) { window.Repaint(); yield return null; }
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = new Vector2(40, 16) });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = 1, mousePosition = new Vector2(40, 16) });
                foreach (var command in new[] { "SelectObject", "ObjectSelector" }) foreach (var kind in new[] { EventType.ValidateCommand, EventType.ExecuteCommand })
                    window.SendEvent(new Event { type = kind, commandName = command });
                Assert.That(opens, Is.Zero);
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Space });
                Assert.That(opens, Is.EqualTo(1));
            } finally { window.ExtraDraw = null; window.Close(); }
        }
    }
}