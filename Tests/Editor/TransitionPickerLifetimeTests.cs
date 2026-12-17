using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    // Actual shipping drawer closures and Odin owner/queue; picker transport is captured,
    // never shown. Draining the stored Actions does not certify GUI repaint scheduling.
    [EditorResources]
    public sealed class TransitionPickerLifetimeTests {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        GameObject root;
        DrawerAuditHost host;
        AssetTarget target;
        PropertyTree tree;
        TransitionDrawer bound;
        TransitionUnboundTargetDrawer<AssetTarget> unbound;
        bool enabled;

        [SetUp] public void Setup() {
            enabled = GUI.enabled; GUI.enabled = true;
            root = EditorResourcesAttribute.Keep(new GameObject("Picker lifetime owner"));
            host = root.AddComponent<DrawerAuditHost>(); target = root.AddComponent<AssetTarget>();
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host)); tree.UpdateTree();
            bound = new TransitionDrawer(); bound.Initialize(Property(false));
            unbound = new TransitionUnboundTargetDrawer<AssetTarget>(); unbound.Initialize(Property(true));
            Input(false).Update(Property(false)); Input(true).Update(Property(true));
        }
        [TearDown] public void Teardown() {
            try { unbound?.Dispose(); } finally { try { bound?.Dispose(); } finally { GUI.enabled = enabled; } }
        }
        InspectorProperty Property(bool free) => tree.GetPropertyAtPath(free ? nameof(DrawerAuditHost.unbound) : nameof(DrawerAuditHost.transition));
        object Drawer(bool free) => free ? (object)unbound : bound;
        TransitionInput Input(bool free) => (TransitionInput)Drawer(free).GetType().GetField("input", Instance).GetValue(Drawer(free));
        int Count(bool free) => free ? host.unbound.nodes.Count : host.transition.Targets.Count;
        static IEnumerable<TestCaseData> Routes() {
            foreach (bool free in new[] {false, true}) foreach (bool preset in new[] {false, true})
                yield return new TestCaseData(free, preset).SetCategory(preset ? "TRPreset" : "TRShowAdd").SetName("{m}_" + (free ? "Unbound" : "Bound") + (preset ? "Preset" : "ShowAdd"));
        }
        static IEnumerable<TestCaseData> Revocations() {
            foreach (bool free in new[] {false, true}) foreach (bool preset in new[] {false, true}) for (int mode = 0; mode < 3; mode++)
                yield return new TestCaseData(free, preset, mode).SetCategory(preset ? "TRPreset" : "TRShowAdd").SetName("{m}_" + (free ? "Unbound" : "Bound") + (preset ? "Preset" : "ShowAdd") + new[] {"Disabled", "Reenabled", "Disposed"}[mode]);
        }
        void Revoke(bool free, int mode) {
            if (mode == 2) { ((IDisposable)Drawer(free)).Dispose(); return; }
            GUI.enabled = false; Assert.That(Input(free).Update(Property(free)), Is.False);
            if (mode == 1) { GUI.enabled = true; Assert.That(Input(free).Update(Property(free)), Is.True); }
        }
        IList Queue() {
            for (var type = tree.GetType(); type != null; type = type.BaseType) {
                var field = type.GetField("delayedRepaintActions", Instance | BindingFlags.DeclaredOnly);
                if (field != null) return (IList)field.GetValue(tree);
            }
            throw new InvalidOperationException("Odin actual repaint queue contract changed.");
        }
        void Drain() { var queue = Queue(); var work = queue.Cast<Action>().ToArray(); queue.Clear(); foreach (var action in work) action(); }
        void OpenAdd(bool free) {
            var drawer = Drawer(free); var type = drawer.GetType();
            // C# local functions have compiler-generated names; match the production
            // signature, supporting a future ordinary method without an extracted model.
            var method = type.GetMethods(Static).Single(m => (m.Name == "ShowAdd" || m.Name.Contains("g__ShowAdd|")) &&
                m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] {type, typeof(Rect)}));
            method.Invoke(null, new object[] {drawer, new Rect(0, 0, 200, 20)});
        }
        void OpenPreset(bool free) {
            var menu = new GenericMenu(); ((IDefinesGenericMenuItems)Drawer(free)).PopulateGenericMenu(Property(free), menu);
            var list = typeof(GenericMenu).GetProperty("menuItems", Instance);
            Assert.That(list, Is.Not.Null, "Unity GenericMenu actual items property changed.");
            var items = (IEnumerable)list.GetValue(menu);
            var item = items.Cast<object>().Single(value => ((GUIContent)value.GetType().GetField("content", Instance).GetValue(value)).text == "Apply Preset");
            ((Delegate)item.GetType().GetField("func", Instance).GetValue(item)).DynamicInvoke();
            var pending = Drawer(free).GetType().GetField("pendingWindow", Instance);
            var callback = (Action<Rect>)pending.GetValue(Drawer(free)); pending.SetValue(Drawer(free), null);
            Assert.That(callback, Is.Not.Null); callback(new Rect(0, 0, 200, 20));
        }
        // Opens the actual route, returns its one selected completion and capture owner.
        (IDisposable Capture, Action Select) Open(bool free, bool preset, bool none = false) {
            if (preset && free) {
                var picker = new CapturedPicker<TransitionTargetPreset>(); OpenPreset(true);
                var value = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionTargetPreset>());
                value.name = "Native unbound preset";
                var role = new TransitionTarget<AssetTarget>(null);
                role.Add(v => v.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4f), LitMotion.Ease.Linear)); value.target = role;
                Assert.That(picker.Opens, Is.EqualTo(1)); return (picker, () => picker.Select(value));
            }
            if (preset) {
                var picker = new CapturedPicker<TransitionPreset>(); OpenPreset(false);
                var value = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPreset>());
                value.name = "Native transition preset"; value.transition.Add(target);
                Assert.That(picker.Opens, Is.EqualTo(1)); return (picker, () => picker.Select(value));
            }
            if (free) {
                var picker = new CapturedPicker<NodeUtils.Pick>(); OpenAdd(true);
                var pick = none ? null : picker.Choices.Select(c => c.Value).Single(p => p != null && !p.IsBranch && p.Member.Name == nameof(AssetTarget.Value));
                Assert.That(picker.Opens, Is.EqualTo(1)); return (picker, () => picker.Select(pick));
            }
            {
                var picker = new CapturedPicker<(Object Holder, Type Type)?>(); OpenAdd(false);
                Assert.That(picker.Opens, Is.EqualTo(1)); return (picker, () => picker.Select(none ? null : ((Object)root, typeof(GameObject))));
            }
        }
        [TestCaseSource(nameof(Revocations))] public void RevokedBeforeSelection(bool free, bool preset, int mode) {
            var request = Open(free, preset); using (request.Capture) {
                int queued = Queue().Count; Revoke(free, mode); request.Select();
                Assert.That(Queue().Count, Is.EqualTo(queued), "Revoked picker must not enqueue a mutation.");
                Drain(); Assert.That(Count(free), Is.Zero);
            }
        }
        [TestCaseSource(nameof(Revocations))] public void RevokedAfterSelection(bool free, bool preset, int mode) {
            var request = Open(free, preset); using (request.Capture) {
                int queued = Queue().Count; request.Select(); Assert.That(Queue().Count, Is.EqualTo(queued + 1));
                Assert.That(Count(free), Is.Zero); Revoke(free, mode); Drain(); Assert.That(Count(free), Is.Zero, "Queued mutation must recheck its original owner revision.");
            }
        }
        [TestCaseSource(nameof(Routes))] public void ValidSelectionMutatesRealOwnerExactlyOnce(bool free, bool preset) {
            var request = Open(free, preset); using (request.Capture) {
                request.Select(); Assert.That(Count(free), Is.Zero); Drain(); Assert.That(Count(free), Is.EqualTo(1)); Drain(); Assert.That(Count(free), Is.EqualTo(1));
            }
        }
        [TestCaseSource(nameof(Routes))] public void ReenableAcceptsFreshRequestAndRejectsOldRequest(bool free, bool preset) {
            var stale = Open(free, preset); using (stale.Capture) { Revoke(free, 1); stale.Select(); Drain(); Assert.That(Count(free), Is.Zero); }
            var fresh = Open(free, preset); using (fresh.Capture) { fresh.Select(); Drain(); Assert.That(Count(free), Is.EqualTo(1)); }
        }
        [TestCaseSource(nameof(Routes))] public void OtherOwnerRevocationDoesNotInvalidateThisRequest(bool free, bool preset) {
            var request = Open(free, preset); using (request.Capture) { Revoke(!free, 1); request.Select(); Drain(); Assert.That(Count(free), Is.EqualTo(1)); }
        }
        [TestCase(false)] [TestCase(true)] public void NoneSelectionAddsOneEmptyEntry(bool free) {
            var request = Open(free, false, true); using (request.Capture) { request.Select(); Drain(); Assert.That(Count(free), Is.EqualTo(1)); }
        }
    }
}