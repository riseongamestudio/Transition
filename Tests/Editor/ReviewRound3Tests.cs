using System;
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
    [EditorResources]
    public sealed class ReviewRound3Tests {
        [TearDown] public void CloseTestWindows() {
            // EditorResources owns only resources allocated by this leaf.
        }

        [Test] public void ColdBracketAssemblyLoadsThroughThePublicAssemblyNameAPI() {
            var name = "Ser.Cold[Name]" + Guid.NewGuid().ToString("N");
            using var definition = Mono.Cecil.AssemblyDefinition.CreateAssembly(new Mono.Cecil.AssemblyNameDefinition(name, new Version(1, 0)), name, Mono.Cecil.ModuleKind.Dll);
            definition.MainModule.Types.Add(new Mono.Cecil.TypeDefinition("Cold", "Plain", Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Class, definition.MainModule.TypeSystem.Object));
            using var bytes = new System.IO.MemoryStream(); definition.Write(bytes);
            var requests = 0;
            ResolveEventHandler loader = (_, request) => {
                if (request.Name != new AssemblyName { Name = name }.FullName) return null;
                requests++; return Assembly.Load(bytes.ToArray());
            };
            Assert.That(AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == name), Is.False);
            AppDomain.CurrentDomain.AssemblyResolve += loader;
            try {
                var identity = JsonUtility.FromJson<RiseOn.Serialization.SerType>("{\"localName\":\"Plain\",\"namespaceName\":\"Cold\",\"assemblyName\":\"" + name + "\"}");
                Assert.That(identity.Type, Is.Not.Null); Assert.That(identity.Type.Assembly.GetName().Name, Is.EqualTo(name)); Assert.That(requests, Is.EqualTo(1));
            } finally { AppDomain.CurrentDomain.AssemblyResolve -= loader; }
        }
        [Test] public void PlayerValidationAndCollectorHaveExactlyTheSameRoots() {
            Func<System.Collections.Generic.IEnumerable<string>> content = () => new[] { "Assets/UnbuiltBroken.asset" };
            new LinkerAssets().OnPreprocessBuild(null);
            PlayerGraph.ContentInputs += content;
            try { Assert.That(TransitionUses.BuildInputs(EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path)), Is.EquivalentTo(LinkerAssets.Inputs(null))); }
            finally { PlayerGraph.ContentInputs -= content; }
        }
        [TestCase(1, true)] [TestCase(3, true)] [TestCase(1, false)] [TestCase(3, false)]
        public void NestedUsesFollowTheActiveSourceAtEveryDepth(int depth, bool active) {
            var go = EditorResourcesAttribute.Keep(new GameObject("Owner")); var host = go.AddComponent<AssetUseHost>(); var target = go.AddComponent<AssetTarget>();
            var single = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); single.Set(new TransitionUnboundTarget<AssetTarget>());
            try {
                host.supplied.Source = TransitionSource.Custom;
                var field = host.assigned;
                for (var i = 0; i < depth; i++) {
                    field.Source = active ? TransitionSource.Custom : TransitionSource.Asset; field.Asset = single; field.Target = target;
                    var node = new ActiveUseNode(); var payload = new TransitionTarget<AssetTarget>(target); payload.Nodes.Add(node); field.Custom.Targets.Add(payload); field = node.nested;
                }
                Assert.That(TransitionUses.Inspect(host).Length, Is.EqualTo(active ? 1 : 0));
            } finally { Object.DestroyImmediate(go); Object.DestroyImmediate(single); }
        }
        [TestCase(1)] [TestCase(2)] public void HiddenSourcesBelowActiveNodesStayHidden(int hiddenDepth) {
            var go = EditorResourcesAttribute.Keep(new GameObject("Owner")); var host = go.AddComponent<AssetUseHost>(); var target = go.AddComponent<AssetTarget>();
            var single = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); single.Set(new TransitionUnboundTarget<AssetTarget>());
            host.supplied.Source = TransitionSource.Custom;
            try {
                var field = host.assigned;
                for (var i = 0; i < 3; i++) {
                    field.Source = i == hiddenDepth ? TransitionSource.Asset : TransitionSource.Custom; field.Asset = single; field.Target = target;
                    var node = new ActiveUseNode(); var payload = new TransitionTarget<AssetTarget>(target); payload.Nodes.Add(node); field.Custom.Targets.Add(payload); field = node.nested;
                }
                Assert.That(TransitionUses.Inspect(host), Is.Empty);
            } finally { Object.DestroyImmediate(go); Object.DestroyImmediate(single); }
        }
        [TestCase(0)] [TestCase(1)] [TestCase(2)] public void PriorityItemSourcesApplyTheSameNestedRule(int source) {
            var go = EditorResourcesAttribute.Keep(new GameObject("Owner")); var host = go.AddComponent<AssetUseHost>();
            var single = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); single.Set(new TransitionUnboundTarget<AssetTarget>());
            host.assigned.Source = host.supplied.Source = TransitionSource.Custom;
            var payload = new TransitionUnboundTarget<AssetTarget>(); payload.Nodes.Add(new ActiveUseNode());
            var item = TransitionPriorityItem.Inline(payload); item.Asset = single; item.Source = (TransitionItemSource)source; host.supplied.Custom.Items.Add(item);
            try { Assert.That(TransitionUses.Inspect(host).Length, Is.EqualTo(source is 0 ? 0 : 1)); }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(single); }
        }
        [Test] public void MissingCounterpartRefusesTheWholeSelectionBeforeWriting() {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")); var b = EditorResourcesAttribute.Keep(new GameObject("B")); var left = a.AddComponent<AssetUseHost>(); var right = b.AddComponent<AssetUseHost>();
            var child = EditorResourcesAttribute.Keep(new GameObject("Content")); child.transform.SetParent(a.transform); var target = child.AddComponent<AssetTarget>();
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { left, right }));
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "Cannot assign transition target: no exact hierarchy and component counterpart under every selected owner. Selection was not changed.");
                TransitionFieldDrawing.SetTarget(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), target); tree.ApplyChanges();
                Assert.That(left.assigned.Target, Is.Null); Assert.That(right.assigned.Target, Is.Null);
            } finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }
        [Test] public void MappingChecksEverySelectedAssetsTargetTypeBeforeWriting() {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")); var b = EditorResourcesAttribute.Keep(new GameObject("B")); var left = a.AddComponent<AssetUseHost>(); var right = b.AddComponent<AssetUseHost>(); var target = a.AddComponent<AssetTarget>(); b.AddComponent<AssetTarget>();
            var one = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); one.Set(new TransitionUnboundTarget<AssetTarget>());
            var two = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); two.Set(new TransitionUnboundTarget<GameObject>());
            left.assigned.Asset = one; right.assigned.Asset = two;
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { left, right }));
                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "Cannot assign transition target: the mapped object does not match every selected field's asset type. Selection was not changed.");
                TransitionFieldDrawing.SetTarget(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned)), target); tree.ApplyChanges();
                Assert.That(left.assigned.Target, Is.Null); Assert.That(right.assigned.Target, Is.Null);
            } finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(one); Object.DestroyImmediate(two); }
        }
        [Test] public void AmbiguousObjectDropDoesNotPickTheFirstComponent() {
            var go = EditorResourcesAttribute.Keep(new GameObject("Ambiguous")); go.AddComponent<AssetTarget>(); go.AddComponent<AssetTarget>();
            try { UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "Cannot assign transition target: multiple matching components. Choose a component explicitly. Selection was not changed."); Assert.That(TransitionFieldDrawing.Preflight(new Object[] { go }, go, _ => typeof(AssetTarget)), Is.Null); }
            finally { Object.DestroyImmediate(go); }
        }
        [Test] public void DuplicateSiblingMappingPreservesSiblingAndComponentIndex() {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")); var b = EditorResourcesAttribute.Keep(new GameObject("B"));
            try {
                var left = Enumerable.Range(0, 2).Select(_ => Child(a)).ToArray(); var right = Enumerable.Range(0, 2).Select(_ => Child(b)).ToArray();
                Assert.That(TransitionFieldDrawing.MapTarget(a, b, left[1]), Is.SameAs(right[1]));
                Object.DestroyImmediate(right[1].gameObject);
                Assert.That(TransitionFieldDrawing.MapTarget(a, b, left[1]), Is.Null);
            } finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
            static AssetTarget Child(GameObject parent) { var child = EditorResourcesAttribute.Keep(new GameObject("Content")); child.transform.SetParent(parent.transform); return child.AddComponent<AssetTarget>(); }
        }
        [UnityEngine.TestTools.UnityTest] public System.Collections.IEnumerator NoneTargetPickerCallbackMapsAndUndoesEveryOwner() {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")); var b = EditorResourcesAttribute.Keep(new GameObject("B")); var left = a.AddComponent<AssetUseHost>(); var right = b.AddComponent<AssetUseHost>(); var ta = a.AddComponent<AssetTarget>(); var tb = b.AddComponent<AssetTarget>();
            left.assigned.Source = right.assigned.Source = left.supplied.Source = right.supplied.Source = TransitionSource.Custom;
            left.assigned.Custom.Targets.Add(null); right.assigned.Custom.Targets.Add(null);
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { left, right }));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); window.Tree = tree; window.ShowUtility();
            try {
                var property = tree.EnumerateTree(true).First(value => value.ValueEntry?.TypeOfValue == typeof(ITransitionTarget));
                var drawer = new NoneTargetDrawer(); drawer.Initialize(property);
                using var opening = new CapturedPicker<(Object Holder, Type Type)>();
                drawer.input.Update(property); // Picker callbacks need the permission a draw grants.
                NoneTargetDrawer.ShowPicker(drawer, new Rect(40, 40, 340, 20));
                Assert.That(opening.Opens, Is.EqualTo(1));
                var choice = opening.Choices.Single(value => value.Value.Holder == ta && value.Value.Type == typeof(AssetTarget));
                Assert.That(left.assigned.Custom.Targets[0], Is.Null); Assert.That(right.assigned.Custom.Targets[0], Is.Null);
                Undo.IncrementCurrentGroup();
                opening.Select(choice.Value);
                Assert.That(left.assigned.Custom.Targets[0], Is.Null); Assert.That(right.assigned.Custom.Targets[0], Is.Null);
                for (var i = 0; i < 8; i++) { window.Repaint(); yield return null; }
                Assert.That(((IUntypedTarget)left.assigned.Custom.Targets[0]).Object, Is.SameAs(ta)); Assert.That(((IUntypedTarget)right.assigned.Custom.Targets[0]).Object, Is.SameAs(tb));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                for (var i = 0; i < 4; i++) { window.Repaint(); yield return null; }
                Assert.That(left.assigned.Custom.Targets[0], Is.Null); Assert.That(right.assigned.Custom.Targets[0], Is.Null);
            } finally { window.Tree = null; window.Close(); Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }
        [Test] public void ActualCustomAddCallbackMapsEveryOwner() {
            var a = EditorResourcesAttribute.Keep(new GameObject("A")); var b = EditorResourcesAttribute.Keep(new GameObject("B")); var left = a.AddComponent<AssetUseHost>(); var right = b.AddComponent<AssetUseHost>(); var ta = a.AddComponent<AssetTarget>(); var tb = b.AddComponent<AssetTarget>();
            left.assigned.Source = right.assigned.Source = TransitionSource.Custom;
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { left, right }));
                var drawer = new TransitionDrawer(); drawer.Initialize(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.AssetUseHost.assigned) + "." + nameof(AssignedTransition.custom)));
                TransitionDrawer.Add(drawer, ta, typeof(AssetTarget)); tree.ApplyChanges();
                Assert.That(left.assigned.Custom.Targets.Cast<IUntypedTarget>().Single().Object, Is.SameAs(ta));
                Assert.That(right.assigned.Custom.Targets.Cast<IUntypedTarget>().Single().Object, Is.SameAs(tb));
            } finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }
    }
}