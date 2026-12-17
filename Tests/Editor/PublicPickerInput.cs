using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using RiseOn.Core.Editor.SearchWindow;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseOn.Transition.Tests {
    internal static class PublicPickerInput {
        internal const double LivenessSeconds = 10;

        internal static IEnumerator Choose(SinglePickerPanel panel, string label, Func<bool> completed) {
            if (panel is null || !panel.Host || !panel.Controller) Assert.Fail("Expected one live owned production panel.");
            var picker = panel.Controller;
            var deadline = EditorApplication.timeSinceStartup + LivenessSeconds;
            var submitted = false;
            while (EditorApplication.timeSinceStartup < deadline) {
                panel.AssertOwned();
                if (!picker || !panel.Host) Assert.Fail("Owned picker panel closed before input completed.");
                EditorApplication.QueuePlayerLoopUpdate();
                panel.Host.Repaint();
                if (submitted) { Assert.That(completed(), Is.True, "The actual panel callback must finish the single click."); yield break; }

                var search = picker.rootVisualElement.Q<ToolbarSearchField>();
                if (search is not null && search.value != label) {
                    search.value = label;
                    yield return null;
                    continue;
                }

                foreach (var window in new[] { panel.Host }) {
                    if (window.rootVisualElement.Q(className: "search-window__content") is null) continue;
                    foreach (var item in window.rootVisualElement.Query<Label>().ToList()) {
                        if (item.parent is not { } row || row.userData is not int || !Match(item.text, label)) continue;
                        var arrow = row.Q(className: "search-window__row-arrow");
                        if (arrow is not null && arrow.resolvedStyle.display is not DisplayStyle.None) continue;
                        if (!row.visible || !row.enabledInHierarchy || row.panel is not { } hitPanel) continue;
                        var point = item.worldBound.center;
                        // A dropdown lays out full rows while its native list window is
                        // still unfolding. Those rows cannot receive a real click yet.
                        if (!new Rect(Vector2.zero, window.position.size).Contains(point)) continue;
                        var hit = hitPanel.Pick(point);
                        if (hit is null || hit != row && !row.Contains(hit)) continue;

                        using var press = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = point });
                        press.target = hit;
                        try {
                            var received = Dispatch(row, press);
                            if (!received || !ReachedRow(press, row)) {
                                Debug.Log($"PICKER_BAD_INPUT label={label} target={press.target} frame={window.position} point={point}");
                                Assert.Fail("Picker press did not reach the requested leaf. " + WindowState());
                            }
                        } finally {
                            if (row.panel is not null) {
                                using var release = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, clickCount = 1, mousePosition = point });
                                release.target = hit;
                                var released = Dispatch(row, release);
                                if (!released || !ReachedRow(release, row)) {
                                    Debug.Log($"PICKER_BAD_INPUT release label={label} target={release.target} frame={window.position} point={point}");
                                    Assert.Fail("Picker release did not reach the requested leaf. " + WindowState());
                                }
                            }
                        }
                        submitted = true;
                        break;
                    }
                    if (submitted) break;
                }
                yield return null;
            }
            Assert.Fail($"Picker input liveness deadline: choice={label}, submitted={submitted}. " + WindowState());

            static bool Dispatch<T>(VisualElement row, T evt) where T : EventBase<T>, new() {
                var received = false;
                EventCallback<T> acknowledge = _ => received = true;
                row.RegisterCallback(acknowledge, TrickleDown.TrickleDown);
                try { row.SendEvent(evt); return received; }
                finally { row.UnregisterCallback(acknowledge, TrickleDown.TrickleDown); }
            }

            static bool ReachedRow(EventBase evt, VisualElement row) => evt.target is VisualElement delivered && (delivered == row || row.Contains(delivered));

            static bool Match(string text, string label) {
                text = text.Replace("<b>", string.Empty).Replace("</b>", string.Empty).Replace("<color=#888888>", string.Empty).Replace("</color>", string.Empty);
                return text == label || text.EndsWith("/" + label, StringComparison.Ordinal) || text.EndsWith(" \u203a " + label, StringComparison.Ordinal);
            }
        }

        private static string WindowState() {
            return $"focused={EditorWindow.focusedWindow?.titleContent?.text}, keyboard={GUIUtility.keyboardControl}, hot={GUIUtility.hotControl}; " +
                string.Join(" | ", Resources.FindObjectsOfTypeAll<EditorWindow>().Select(window =>
                    $"{window.GetType().FullName}#{window.GetEntityId()} title={window.titleContent?.text} frame={window.position} panel={window.rootVisualElement.panel is not null} focus={window.rootVisualElement.focusController?.focusedElement}"));
        }
    }
}