using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transitions.TestFixtures;
using RiseOn.Utils.Editor.SearchWindow;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class PickerInputTests {
        private const string ChoiceLabel = nameof(AssetTarget);

        [Test]
        public void AClosedPickerIsRejectedBeforeWaitingForInput() {
            Assert.That(Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>(), Is.Empty);
            var input = PublicPickerInput.Choose("missing");
            Assert.Throws<AssertionException>(() => input.MoveNext(), "An absent picker is a liveness failure, not an iterator that can wait for NUnit's timeout.");
        }

        [UnityTest]
        public IEnumerator ChoiceInputReachesOnlyAVisibleLeafAndReleasesTheButton() {
            var host = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            ChoiceSearchWindow picker = null;
            var callbacks = 0;
            var selected = 0;
            var opened = false;
            var input = new List<(bool Down, bool Valid, string Trace)>();
            VisualElement observedRoot = null;
            EventCallback<PointerDownEvent> onDown = null;
            EventCallback<PointerUpEvent> onUp = null;
            host.position = new Rect(50, 50, 340, 200);
            host.ExtraDraw = () => {
                if (opened || Event.current.type != EventType.Repaint) return;
                opened = true;
                picker = ChoiceSearchWindow.Open(new Rect(10, 10, 300, 20), "Target As",
                    new[] { new SearchChoice<int>(ChoiceLabel, 1), new SearchChoice<int>(nameof(Behaviour), 2), new SearchChoice<int>(nameof(IAssetTarget), 3), new SearchChoice<int>(nameof(MonoBehaviour), 4) },
                    (int value) => { selected = value; callbacks++; });
            };
            host.ShowUtility();
            try {
                var openingDeadline = EditorApplication.timeSinceStartup + 10;
                while (!picker && EditorApplication.timeSinceStartup < openingDeadline) { host.Repaint(); yield return null; }
                Assert.That(picker, Is.Not.Null, "The test host must open the real picker.");
                var lists = Resources.FindObjectsOfTypeAll<EditorWindow>()
                    .Where(window => window.rootVisualElement.Q(className: "search-window__content") is not null).ToArray();
                Assert.That(lists.Length, Is.EqualTo(1), "The test owns exactly one popup list.");
                var receiver = lists[0];
                observedRoot = receiver.rootVisualElement;
                onDown = evt => input.Add(Capture(evt, true, receiver, callbacks));
                onUp = evt => input.Add(Capture(evt, false, receiver, callbacks));
                observedRoot.RegisterCallback(onDown, TrickleDown.TrickleDown);
                observedRoot.RegisterCallback(onUp, TrickleDown.TrickleDown);

                var choose = PublicPickerInput.Choose(ChoiceLabel);
                try {
                    var inputDeadline = EditorApplication.timeSinceStartup + PublicPickerInput.LivenessSeconds;
                    while (choose.MoveNext()) {
                        Assert.That(input.All(sample => sample.Valid), Is.True, "Every actual pointer event must reach a row inside the native window and the panel hit area.");
                        Assert.That(EditorApplication.timeSinceStartup < inputDeadline, Is.True, "Choice input liveness deadline: the real panel must receive and finish a complete click.");
                        yield return choose.Current;
                    }
                } finally { (choose as IDisposable)?.Dispose(); }
                Assert.That(callbacks, Is.EqualTo(1), "Choose invokes the real picker callback once.");
                Assert.That(selected, Is.EqualTo(1));
                Assert.That(input.All(sample => sample.Valid), Is.True, "Every actual pointer event must reach a row inside the native window and the panel hit area.");
                Assert.That(input.Count(sample => sample.Down), Is.EqualTo(1), "Do not keep pressing the picker while it closes.");
                Assert.That(input.Count(sample => !sample.Down), Is.EqualTo(1), "A synthetic click releases its pointer button through the actual panel.");
            } finally {
                foreach (var sample in input) TestContext.WriteLine(sample.Trace);
                observedRoot?.UnregisterCallback(onDown, TrickleDown.TrickleDown);
                observedRoot?.UnregisterCallback(onUp, TrickleDown.TrickleDown);
                host.ExtraDraw = null;
                foreach (var open in Resources.FindObjectsOfTypeAll<ChoiceSearchWindow>()) open.Close();
                host.Close();
            }

            static (bool Down, bool Valid, string Trace) Capture(EventBase evt, bool down, EditorWindow receiver, int callbacks) {
                var target = evt.target as VisualElement;
                var row = target;
                while (row != null && !row.ClassListContains("search-window__row")) row = row.parent;
                var pointer = (IPointerEvent)evt;
                var point = (Vector2)pointer.position;
                var actualHit = receiver.rootVisualElement.panel?.Pick(point);
                var inRow = row is not null && (actualHit == row || actualHit is not null && row.Contains(actualHit));
                var inWindow = new Rect(Vector2.zero, receiver.position.size).Contains(point);
                return (down, inRow && inWindow,
                    $"PICKER_INPUT utc={DateTime.UtcNow:O} event={evt.GetType().Name} phase={evt.propagationPhase} current={evt.currentTarget} buttons={pointer.pressedButtons} callbacksBeforeDispatch={callbacks} target={target} point={point} actualHit={actualHit} frame={receiver.position} focused={EditorWindow.focusedWindow?.titleContent?.text} keyboard={GUIUtility.keyboardControl} hot={GUIUtility.hotControl}");
            }
        }
    }
}