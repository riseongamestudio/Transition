using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using RiseOn.Core.Editor.SearchWindow;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class ObjectFieldActivationTests {
        [UnityTest] public IEnumerator PreviewTargetMouseActivation() => PreviewAndOwnedTargetFieldsInterceptMouseAndKeyDownOnly(false, false);
        [UnityTest] public IEnumerator PreviewTargetKeyboardActivation() => PreviewAndOwnedTargetFieldsInterceptMouseAndKeyDownOnly(false, true);
        [UnityTest] public IEnumerator OwnedTargetMouseActivation() => PreviewAndOwnedTargetFieldsInterceptMouseAndKeyDownOnly(true, false);
        [UnityTest] public IEnumerator OwnedTargetKeyboardActivation() => PreviewAndOwnedTargetFieldsInterceptMouseAndKeyDownOnly(true, true);

        private IEnumerator PreviewAndOwnedTargetFieldsInterceptMouseAndKeyDownOnly(bool owned, bool keyboard) {
            var root = EditorResourcesAttribute.Keep(new GameObject("Picker owner"));
            var host = root.AddComponent<DrawerAuditHost>();
            var target = root.AddComponent<AssetTarget>();
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
            var property = tree.GetPropertyAtPath(nameof(DrawerAuditHost.transition));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            window.position = new Rect(40, 40, 340, 160);
            var field = new Rect(8, 8, 300, 22);
            var own = owned;
            using var opening = new CapturedPicker<Object>();
            var nativeEvents = new System.Collections.Generic.List<EventType>();
            using var nativeField = NativeFieldCapture.Own((rect, current) => {
                nativeEvents.Add(Event.current.type);
                GUI.TextField(rect, string.Empty); // A real focusable IMGUI control, without Unity's object selector.
                return current;
            });
            EditorResourcesAttribute.current?.Own(nativeField);
            Object[] received = null; var callbacks = 0;
            window.ExtraDraw = () => {
                TargetFieldUtils.Draw<AssetTarget>(field, null, out _, onPicked: values => { received = values; callbacks++; }, property: own ? property : null);
            };
            window.ShowUtility(); window.Focus();
            try {
                for (var frame = 0; frame < 8; frame++) { window.Repaint(); yield return null; }
                if (keyboard) {
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = new Vector2(40, 16) });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = 1, mousePosition = new Vector2(40, 16) });
                    // Commands reach the captured native-field adapter; only mouse and KeyDown request the pack picker.
                    foreach (var kind in new[] { EventType.ValidateCommand, EventType.ExecuteCommand })
                        window.SendEvent(new Event { type = kind, commandName = "SelectObject" });
                    Assert.That(opening.Opens, Is.Zero, "Validation cannot request a pack popup.");
                    window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return });
                } else {
                    window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = new Vector2(field.xMax - 9, 16) });
                    window.SendEvent(new Event { type = EventType.MouseUp, button = 0, clickCount = 1, mousePosition = new Vector2(field.xMax - 9, 16) });
                }
                Assert.That(opening.Opens, Is.EqualTo(owned ? 1 : 0), "Only an owned target field requests the pack transport.");
                Assert.That(callbacks, Is.Zero, "Requesting a picker cannot assign a target.");
                if (owned) {
                    Assert.That(opening.Under.width, Is.GreaterThan(0));
                    Assert.That(opening.Choices.Any(value => value.Value == target), Is.True);
                    // The resolver is the callback captured from the actual Draw branch.
                    opening.Select(target);
                    Assert.That(callbacks, Is.EqualTo(1));
                    Assert.That(received, Is.EqualTo(new Object[] { target }));
                    Assert.Throws<InvalidOperationException>(() => opening.Select(target));
                } else {
                    Assert.That(nativeEvents, Does.Contain(keyboard ? EventType.KeyDown : EventType.MouseDown), "Preview forwards activation to its native-field adapter.");
                }
            } finally {
                window.ExtraDraw = null;
                window.Close();
            }
        }

        [UnityTest]
        public IEnumerator AssetFieldCommandsStayNativeAndKeyDownOpensOnce() {
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            var opens = 0;
            var nativeEvents = new System.Collections.Generic.List<EventType>();
            using var nativeField = AssetNativeFieldCapture.Own((rect, current, type) => {
                nativeEvents.Add(Event.current.type);
                GUI.TextField(rect, string.Empty);
                return current;
            });
            EditorResourcesAttribute.current?.Own(nativeField);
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
                Assert.That(nativeEvents, Does.Contain(EventType.ValidateCommand));
                Assert.That(nativeEvents, Does.Contain(EventType.ExecuteCommand));
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Space });
                Assert.That(opens, Is.EqualTo(1));
            } finally { window.ExtraDraw = null; window.Close(); }
        }
    }
}