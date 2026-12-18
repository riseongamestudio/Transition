using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    // Automatic production-object coverage. No GUI frame, window, picker UI or focus.
    // Native slider/event assertions are retained separately in Manual~ (see coverage.json).
    [EditorResources]
    public sealed class TransitionInputRegressionTests {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private GameObject root;
        private DrawerAuditHost host;
        private AssetTarget target;
        private PropertyTree tree;
        private InspectorProperty property;
        private TransitionDrawer bound;
        private TransitionUnboundTargetDrawer<AssetTarget> unbound;
        private TransitionInput input;
        private bool oldEnabled;

        [SetUp] public void Setup() {
            oldEnabled = GUI.enabled;
            GUI.enabled = true;
            TransitionMixer.Clear();
            root = EditorResourcesAttribute.Keep(new GameObject("Nonwindow input regression"));
            host = root.AddComponent<DrawerAuditHost>();
            target = root.AddComponent<AssetTarget>();
            target.Value = 12f;
            tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
            tree.UpdateTree();
            property = tree.GetPropertyAtPath(nameof(DrawerAuditHost.transition));
            bound = new TransitionDrawer(); bound.Initialize(property);
            unbound = new TransitionUnboundTargetDrawer<AssetTarget>();
            unbound.Initialize(tree.GetPropertyAtPath(nameof(DrawerAuditHost.unbound)));
            input = Input(bound); input.Update(property);
        }

        [TearDown] public void Teardown() {
            try { unbound?.Dispose(); }
            finally {
                try { bound?.Dispose(); }
                finally { GUI.enabled = oldEnabled; TransitionMixer.Clear(); }
            }
        }

        private static TransitionInput Input(object drawer) =>
            (TransitionInput)drawer.GetType().GetField("input", PrivateInstance).GetValue(drawer);
        private static void Call(object drawer, string method, params object[] args) {
            var types = args.Select(value => value.GetType()).ToArray();
            var member = drawer.GetType().GetMethod(method, PrivateStatic, null, types, null);
            Assert.That(member, Is.Not.Null, "Production method contract changed: " + method);
            member.Invoke(null, args);
        }
        private object Begin(bool free) {
            object drawer;
            if (free) {
                host.unbound.Add(value => value.Value,
                    new AdditionModifier<object, float>(new ConstantSource<float>(4f), LitMotion.Ease.Linear));
                tree.UpdateTree(); drawer = unbound;
                Assert.That(Input(drawer).Update(tree.GetPropertyAtPath(nameof(DrawerAuditHost.unbound))), Is.True);
                Call(drawer, "BeginPreview", drawer, target);
            } else {
                host.transition.Add(target).Add(value => value.Value,
                    new AdditionModifier<object, float>(new ConstantSource<float>(4f), LitMotion.Ease.Linear));
                tree.UpdateTree(); drawer = bound;
                Assert.That(Input(drawer).Update(property), Is.True);
                Call(drawer, "BeginPreview", drawer);
            }
            Call(drawer, "Apply", drawer, .25f);
            Assert.That(target.Value, Is.EqualTo(15f), "Real drawer, target, modifier and preview journal must apply.");
            return drawer;
        }

        [TestCase(false)] [TestCase(true)]
        public void ActualPreviewEndRestoresJournalAndCanRestart(bool free) {
            var drawer = Begin(free);
            drawer.GetType().GetMethod("EndPreview", PrivateInstance).Invoke(drawer, null);
            Assert.That(target.Value, Is.EqualTo(12f));
            // Start the same journal again without adding a second modifier.
            if (free) Call(drawer, "BeginPreview", drawer, target);
            else Call(drawer, "BeginPreview", drawer);
            Call(drawer, "Apply", drawer, .75f);
            Assert.That(target.Value, Is.EqualTo(13f));
            drawer.GetType().GetMethod("EndPreview", PrivateInstance).Invoke(drawer, null);
            Assert.That(target.Value, Is.EqualTo(12f));
        }

        [TestCase(false)] [TestCase(true)]
        public void ActualPreviewDisposeRestoresJournalAndRevokesPermission(bool free) {
            var drawer = Begin(free);
            ((IDisposable)drawer).Dispose();
            Assert.That(target.Value, Is.EqualTo(12f));
            var prop = tree.GetPropertyAtPath(free ? nameof(DrawerAuditHost.unbound) : nameof(DrawerAuditHost.transition));
            Assert.That(Input(drawer).CanEdit(prop), Is.False);
            ((IDisposable)drawer).Dispose();
            Assert.That(target.Value, Is.EqualTo(12f));
        }

        [Test] public void DisabledDropRestoresActualPreviewAndClearsHighlight() {
            Begin(false);
            var highlight = typeof(TransitionDrawer).GetField("isDropHighlighted", PrivateInstance);
            highlight.SetValue(bound, true); GUI.enabled = false;
            // This production branch returns before any Event/DragAndDrop/drawing API.
            TransitionDrawer.HandleDrop(bound, EventType.DragPerform, new Rect(0, 0, 200, 20));
            Assert.That(target.Value, Is.EqualTo(12f));
            Assert.That(highlight.GetValue(bound), Is.False);
            Assert.That(host.transition.Targets.Count, Is.EqualTo(1));
        }

        private void Open(CapturedPicker<(Object Holder, Type Type)> picker) {
            Call(bound, "ShowTypes", bound, new Rect(0, 0, 200, 20), new Object[] { root });
            Assert.That(picker.Opens, Is.EqualTo(1));
        }
        private IList Queue() {
            for (var type = tree.GetType(); type != null; type = type.BaseType) {
                var field = type.GetField("delayedRepaintActions", PrivateInstance | BindingFlags.DeclaredOnly);
                if (field != null) return (IList)field.GetValue(tree);
            }
            throw new InvalidOperationException("Odin repaint queue contract changed; do not silently skip coverage.");
        }
        private void Drain() {
            // Execute Odin's real stored production closures without inventing a GUI repaint.
            // This proves closure guards/Add, not Odin's native repaint scheduling.
            var queue = Queue(); var actions = queue.Cast<Action>().ToArray(); queue.Clear();
            foreach (var action in actions) action();
        }
        private void Revoke() {
            GUI.enabled = false; input.Update(property);
            GUI.enabled = true; input.Update(property);
        }

        [TestCase(false)] [TestCase(true)]
        public void ActualPickerCallbackIsRevokedBeforeQueue(bool dispose) {
            using var picker = new CapturedPicker<(Object Holder, Type Type)>(); Open(picker);
            var queued = Queue().Count;
            if (dispose) bound.Dispose(); else Revoke();
            picker.Select((root, typeof(GameObject)));
            Assert.That(Queue().Count, Is.EqualTo(queued), "Stale callback must not enqueue an Add.");
            Drain(); Assert.That(host.transition.Targets.Count, Is.Zero);
        }

        [TestCase(false)] [TestCase(true)]
        public void QueuedActualAddChecksLatestPermission(bool accept) {
            using var picker = new CapturedPicker<(Object Holder, Type Type)>(); Open(picker);
            var queued = Queue().Count;
            picker.Select((root, typeof(GameObject)));
            Assert.That(host.transition.Targets.Count, Is.Zero, "Selection waits for repaint work.");
            Assert.That(Queue().Count, Is.EqualTo(queued + 1), "The shipping callback queued exactly one action.");
            if (!accept) Revoke();
            Drain(); Assert.That(host.transition.Targets.Count, Is.EqualTo(accept ? 1 : 0));
            Drain(); Assert.That(host.transition.Targets.Count, Is.EqualTo(accept ? 1 : 0), "Add runs once.");
        }

        [Test] public void InputPermissionIsPerDrawerAndRevokesCallbacks() {
            var a = new TransitionInput(); var b = new TransitionInput(); var old = GUI.enabled;
            try {
                GUI.enabled = true; a.Update(property); b.Update(property); var revision = a.Revision;
                GUI.enabled = false; a.Update(property);
                Assert.That(a.CanEdit(property, revision), Is.False);
                Assert.That(b.CanEdit(property), Is.True);
                GUI.enabled = true; a.Update(property);
                Assert.That(a.CanEdit(property, revision), Is.False);
                a.Invalidate(); Assert.That(a.CanEdit(property), Is.False);
            } finally { GUI.enabled = old; }
        }
    }
}