using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class ReviewRound6Tests {
        [TestCase(false, false)] [TestCase(true, false)] [TestCase(false, true)] [TestCase(true, true)]
        public void ForeignPasteStaysWrittenAndInspectorFixMapsExactly(bool twoInspectors, bool multi) {
            var first = EditorResourcesAttribute.Keep(new GameObject("Copy source")); var second = EditorResourcesAttribute.Keep(new GameObject("Destination"));
            var a = first.AddComponent<DrawerAuditHost>(); var b = second.AddComponent<DrawerAuditHost>();
            a.assigned.Source = TransitionSource.Custom;
            a.assigned.Custom.Add(first.transform);
            using var single = twoInspectors ? EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(a)) : null;
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(multi ? new Object[] { a, b } : new Object[] { b }));
            try {
                Undo.IncrementCurrentGroup();
                using (var serialized = EditorResourcesAttribute.Serialized(b)) { serialized.FindProperty(nameof(DrawerAuditHost.assigned)).boxedValue = JsonUtility.FromJson<AssignedTransition>(JsonUtility.ToJson(a.assigned)); serialized.ApplyModifiedProperties(); }
                tree.UpdateTree();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(first.transform), "Paste is never intercepted.");
                var issues = TransitionUses.Inspect(b).Where(issue => issue.FieldPath == nameof(DrawerAuditHost.assigned)).ToArray();
                Assert.That(issues.Length, Is.EqualTo(1)); Assert.That(issues[0].Message, Does.Contain("outside"));
                issues[0].Fix();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(second.transform));
                Assert.That(((IUntypedTarget)a.assigned.Custom.Targets[0]).Object, Is.SameAs(first.transform));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(first.transform), "One Undo restores only the repair.");
                Undo.PerformRedo();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(second.transform));
            } finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); }
        }
        [Test]
        public void MultiOwnerFixMapsEachHierarchyAndMissingCounterpartOpensPickerWithoutWriting() {
            var first = EditorResourcesAttribute.Keep(new GameObject("Source")); var second = EditorResourcesAttribute.Keep(new GameObject("B")); var third = EditorResourcesAttribute.Keep(new GameObject("C"));
            var a = first.AddComponent<DrawerAuditHost>(); var b = second.AddComponent<DrawerAuditHost>(); var c = third.AddComponent<DrawerAuditHost>();
            var child = EditorResourcesAttribute.Keep(new GameObject("Child")); child.transform.SetParent(first.transform);
            var otherChild = EditorResourcesAttribute.Keep(new GameObject("Child")); otherChild.transform.SetParent(second.transform);
            foreach (var host in new[] { a, b, c }) { host.assigned.Source = TransitionSource.Custom; host.assigned.Custom.Add(child.transform); }
            try {
                var beforeB = EditorJsonUtility.ToJson(b); var beforeC = EditorJsonUtility.ToJson(c);
                var calls = 0;
                TransitionUseRepair.Repair(new Object[] { b, c }, nameof(DrawerAuditHost.assigned), (owner, type, pick) => { calls++; Assert.That(owner, Is.SameAs(c)); });
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(EditorJsonUtility.ToJson(b), Is.EqualTo(beforeB)); Assert.That(EditorJsonUtility.ToJson(c), Is.EqualTo(beforeC));
                var last = EditorResourcesAttribute.Keep(new GameObject("Child")); last.transform.SetParent(third.transform);
                TransitionUses.Inspect(b, new Object[] { b, c }).Single(issue => issue.FieldPath == nameof(DrawerAuditHost.assigned)).Fix();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(otherChild.transform));
                Assert.That(((IUntypedTarget)c.assigned.Custom.Targets[0]).Object, Is.SameAs(last.transform));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(EditorJsonUtility.ToJson(b), Is.EqualTo(beforeB)); Assert.That(EditorJsonUtility.ToJson(c), Is.EqualTo(beforeC));
            } finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(third); }
        }

        [Test]
        public void PackPickerCancelWritesNeitherBytesNorUndoAndNamesOldToNew() {
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
            asset.Set(new TransitionUnboundTarget<AssetTarget>().Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(37))));
            var editor = (TransitionAssetEditor)EditorResourcesAttribute.Keep(UnityEditor.Editor.CreateEditor(asset));
            var other = EditorResourcesAttribute.Keep(new GameObject("Undo marker"));
            try {
                Undo.IncrementCurrentGroup(); Undo.RegisterCompleteObjectUndo(other, "Marker"); other.name = "Marker written"; Undo.FlushUndoRecordObjects();
                var group = Undo.GetCurrentGroup(); var before = EditorJsonUtility.ToJson(asset); var calls = 0;
                Assert.That(editor.ChangeType(typeof(GameObject), (title, message) => {
                    calls++; Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(before));
                    Assert.That(title, Does.Contain("AssetTarget")); Assert.That(title, Does.Contain("GameObject")); Assert.That(message, Does.Contain("removed")); return false;
                }), Is.False);
                Assert.That(calls, Is.EqualTo(1)); Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group)); Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(before));
                Undo.PerformUndo(); Assert.That(other.name, Is.EqualTo("Undo marker"), "Cancel must not add an Undo operation.");
                Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(before));
            } finally { Object.DestroyImmediate(editor); Object.DestroyImmediate(asset); Object.DestroyImmediate(other); }
        }

        [Test]
        public void StandardReplacementHasNoPackDialogAndOneUndoRestoresData() {
            var go = EditorResourcesAttribute.Keep(new GameObject("Standard replacement")); var host = go.AddComponent<DrawerAuditHost>();
            host.property = new TransitionProperty<Transform, Vector3>("localPosition", new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one * 37)));
            try {
                var before = EditorJsonUtility.ToJson(host);
                Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup();
                RiseOn.Core.Editor.ReplaceTypeTool.Replace(new Object[] { host }, nameof(DrawerAuditHost.property) + "." + nameof(TransitionProperty<Transform, Vector3>.modifier), typeof(BlendModifier<object, Vector3>));
                Undo.FlushUndoRecordObjects();
                using (var serialized = EditorResourcesAttribute.Serialized(host)) Assert.That(serialized.FindProperty(nameof(DrawerAuditHost.property) + "." + nameof(TransitionProperty<Transform, Vector3>.modifier)).managedReferenceValue, Is.TypeOf<BlendModifier<object, Vector3>>());
                Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group + 1), "Utils creates exactly its own standard group.");
                Undo.PerformUndo(); Assert.That(EditorJsonUtility.ToJson(host), Is.EqualTo(before));
                Undo.PerformRedo(); using (var serialized = EditorResourcesAttribute.Serialized(host)) Assert.That(serialized.FindProperty(nameof(DrawerAuditHost.property) + "." + nameof(TransitionProperty<Transform, Vector3>.modifier)).managedReferenceValue, Is.TypeOf<BlendModifier<object, Vector3>>());
            } finally { Object.DestroyImmediate(go); }
        }
        [TestCase(false, false)] [TestCase(true, false)] [TestCase(false, true)] [TestCase(true, true)]
        public void ForeignUseDetectionFollowsThePlayerGraphAndRuntimeContract(bool custom, bool build) {
            if (build) FixtureProject.Require();
            var setup = UnityEditor.SceneManagement.EditorSceneManager.GetSceneManagerSetup();
            const string Scene = "Assets/Review6Foreign.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var first = EditorResourcesAttribute.Keep(new GameObject("A")); var second = EditorResourcesAttribute.Keep(new GameObject("B"));
            var a = first.AddComponent<DrawerAuditHost>(); var b = second.AddComponent<DrawerAuditHost>();
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); asset.Set(new TransitionUnboundTarget<Transform>());
            const string Asset = "Assets/Review6Foreign.asset";
            try {
                EditorResourcesAttribute.CreateAsset(asset, Asset);
                foreach (var host in new[] { a, b }) {
                    host.supplied.Source = TransitionSource.Custom;
                    host.assigned.Source = custom ? TransitionSource.Custom : TransitionSource.Asset;
                    host.assigned.Asset = asset; host.assigned.Target = first.transform;
                    host.assigned.Custom.Add(first.transform).Add(value => value.localPosition, new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one * 37)));
                }
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, Scene);
                Assert.That(TransitionUses.Inspect(b).Single().Message, Does.Contain("outside"));
                if (build) {
                    Assert.That(TransitionUses.Scan(new[] { Scene }).Single().Message, Does.Contain("outside"), "Check uses the same scanner.");
                    Assert.That(TransitionUses.BuildIssues(new[] { Scene }).Single().Message, Does.Contain("outside"));
                    Assert.Throws<UnityEditor.Build.BuildFailedException>(() => TransitionUses.ValidateScene(scene));
                }
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("outside its owner"));
                var before = first.transform.localPosition;
                using (var one = b.assigned.Begin(b)) { Assert.That(one.IsValid, Is.False); one.Apply(0); }
                using (var two = b.assigned.Begin(b)) { Assert.That(two.IsValid, Is.False); two.Apply(0); }
                Assert.That(first.transform.localPosition, Is.EqualTo(before)); UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
                TransitionUses.Inspect(b).Single().Fix();
                var target = custom ? ((IUntypedTarget)b.assigned.Custom.Targets[0]).Object : b.assigned.Target;
                Assert.That(target, Is.SameAs(second.transform)); Assert.That(TransitionUses.Inspect(b), Is.Empty);
            } finally {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                if (setup.Length > 0) UnityEditor.SceneManagement.EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.DeleteAsset(Scene); AssetDatabase.DeleteAsset(Asset);
            }
        }
        [Test]
        public void PrefabRepairIsAnOverrideAndOneUndoRestoresForeignReference() {
            const string Prefab = "Assets/Review6Repair.prefab";
            var source = EditorResourcesAttribute.Keep(new GameObject("Source")); var a = source.AddComponent<DrawerAuditHost>();
            a.assigned.Source = TransitionSource.Custom; a.assigned.Custom.Add(source.transform);
            GameObject instance = null;
            try {
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, Prefab);
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab); var b = instance.GetComponent<DrawerAuditHost>();
                string holderPath = null;
                // Use the actual serialized holder path; wrapper names are intentionally not assumed.
                using (var serialized = EditorResourcesAttribute.Serialized(b)) {
                    using var iterator = serialized.GetIterator();
                    while (iterator.Next(true)) if (iterator.propertyType is SerializedPropertyType.ObjectReference && iterator.objectReferenceValue == instance.transform) { holderPath = iterator.propertyPath; break; }
                    Assert.That(holderPath, Is.Not.Null, "Find the actual serialized holder by its object identity.");
                    serialized.FindProperty(holderPath).objectReferenceValue = source.transform; serialized.ApplyModifiedProperties();
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                TransitionUses.Inspect(b).Single(issue => issue.FieldPath == nameof(DrawerAuditHost.assigned)).Fix(); Undo.FlushUndoRecordObjects();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(instance.transform));
                Undo.PerformUndo(); Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(source.transform));
                Undo.PerformRedo(); Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(instance.transform));
            } finally { if (instance) Object.DestroyImmediate(instance); Object.DestroyImmediate(source); AssetDatabase.DeleteAsset(Prefab); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator OdinValueEntryTypeChangeUsesOrdinaryUndoWithoutPackInterception() {
            var go = EditorResourcesAttribute.Keep(new GameObject("Odin type change")); var host = go.AddComponent<DrawerAuditHost>();
            host.noneNode = new TransitionProperty<Transform, Vector3>("localPosition", new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one * 37)));
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            var changed = false; Exception failure = null;
            var before = EditorJsonUtility.ToJson(host);
            try {
                tree.UpdateTree();
                var node = tree.GetPropertyAtPath(nameof(DrawerAuditHost.noneNode));
                Assert.That(node, Is.Not.Null, "The Odin type-change fixture must expose noneNode; retain ShowInInspector on its SerializeReference field.");
                Assert.That(node.BaseValueEntry, Is.Not.Null, "The ordinary Odin replacement must use the field's base value entry.");
                Assert.That(node.BaseValueEntry.BaseValueType, Is.EqualTo(typeof(ITransitionNode<Transform>)));
                Assert.That(node.BaseValueEntry.ValueCount, Is.EqualTo(1));
                Assert.That(node.BaseValueEntry.WeakValues[0], Is.SameAs(host.noneNode));
                using (var serialized = tree.UnitySerializedObject.FindProperty(nameof(DrawerAuditHost.noneNode))) {
                    Assert.That(serialized, Is.Not.Null, "ShowInInspector must expose an existing Unity-serialized field.");
                    Assert.That(serialized.propertyType, Is.EqualTo(SerializedPropertyType.ManagedReference));
                }
                window.ExtraDraw = () => {
                    tree.BeginDraw(true);
                    try {
                        var property = tree.GetPropertyAtPath(nameof(DrawerAuditHost.noneNode));
                        Assert.That(property, Is.Not.Null, "noneNode must remain available during the ordinary Odin draw cycle.");
                        property.Draw();
                        if (!changed && Event.current.type is EventType.Repaint) {
                            Undo.IncrementCurrentGroup();
                            property.BaseValueEntry.WeakValues[0] = new TransitionBranch<Transform, Transform>("parent");
                            property.BaseValueEntry.WeakValues.ForceMarkDirty(); changed = true;
                        }
                    } catch (Exception error) { failure = error; }
                    finally { tree.EndDraw(); }
                };
                window.ShowUtility();
                var deadline = EditorApplication.timeSinceStartup + 600;
                while (!changed && failure is null && EditorApplication.timeSinceStartup < deadline) { window.Repaint(); yield return null; }
                window.ExtraDraw = null;
                if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                Assert.That(changed, Is.True, "Liveness: an explicit Editor repaint must arrive.");
                Undo.FlushUndoRecordObjects();
                Assert.That(host.noneNode, Is.TypeOf<TransitionBranch<Transform, Transform>>());
                Undo.PerformUndo(); Assert.That(EditorJsonUtility.ToJson(host), Is.EqualTo(before), "One standard Undo restores the complete original node.");
                Undo.PerformRedo(); Assert.That(host.noneNode, Is.TypeOf<TransitionBranch<Transform, Transform>>());
            } finally { window.ExtraDraw = null; window.Close(); Object.DestroyImmediate(go); }
        }
        [Test]
        public void PickerFallbackLeavesASelectionMembersDifferentBrokenUseUntouched() {
            var first = EditorResourcesAttribute.Keep(new GameObject("Source")); var second = EditorResourcesAttribute.Keep(new GameObject("B")); var third = EditorResourcesAttribute.Keep(new GameObject("C"));
            var a = first.AddComponent<DrawerAuditHost>(); var b = second.AddComponent<DrawerAuditHost>(); var c = third.AddComponent<DrawerAuditHost>();
            var child = EditorResourcesAttribute.Keep(new GameObject("Child")); child.transform.SetParent(first.transform);
            foreach (var host in new[] { a, b, c }) host.assigned.Source = TransitionSource.Custom;
            a.assigned.Custom.Add(child.transform); c.assigned.Custom.Add(child.transform);
            b.assigned.Custom.Targets.Add(new TransitionTarget<AssetTarget>(null));
            try {
                var before = EditorJsonUtility.ToJson(b);
                var calls = 0;
                TransitionUseRepair.Repair(new Object[] { c, b }, nameof(DrawerAuditHost.assigned), (owner, type, pick) => {
                    calls++;
                    Assert.That(owner, Is.SameAs(c));
                    pick(third.transform);
                });
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(EditorJsonUtility.ToJson(b), Is.EqualTo(before), "Fix target must not write a missing target reported by a different use.");
                Assert.That(((IUntypedTarget)c.assigned.Custom.Targets[0]).Object, Is.SameAs(third.transform));
            } finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(third); }
        }
        [Test]
        public void TargetDrawerNormalizesLogicalPointsAndSnapsEveryPaintedRect() {
            using var module = Mono.Cecil.ModuleDefinition.ReadModule(typeof(TargetFieldUtils).Assembly.Location);
            var type = module.GetType(typeof(TargetFieldUtils).FullName);
            var calls = type.Methods.Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
                .Select(instruction => instruction.Operand).OfType<Mono.Cecil.MethodReference>().ToArray();
            Assert.That(calls.Count(call => call.DeclaringType.FullName == typeof(InspectorRects).FullName && call.Name == nameof(InspectorRects.Draw)),
                Is.EqualTo(2), "The Odin field and title use the common drawing normalization; the ellipsized label is drawn once.");
            var normalization = module.GetType(typeof(InspectorRects).FullName).Methods.Single(method => method.Name == nameof(InspectorRects.Draw));
            var steps = normalization.Body.Instructions.Select(instruction => instruction.Operand).OfType<Mono.Cecil.MethodReference>().Select(method => method.Name).ToArray();
            Assert.That(steps, Is.EqualTo(new[] { nameof(InspectorRects.Whole), nameof(RiseOn.Core.Editor.PixelUtility.Snap) }));
            var whole = module.GetType(typeof(InspectorRects).FullName).Methods.Single(method => method.Name == nameof(InspectorRects.Whole));
            Assert.That(whole.Body.Instructions.Select(instruction => instruction.Operand).OfType<Mono.Cecil.MethodReference>().Count(call =>
                call.DeclaringType.FullName == typeof(Mathf).FullName && call.Name == nameof(Mathf.Round)), Is.GreaterThanOrEqualTo(4));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator AssignedAndPriorityObjectFieldsDrawAndHitTestThePixelSnappedColumns() {
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());
            var rows = new System.Collections.Generic.List<(float Width, Rect Field, Rect Button, Rect Title, Rect Type, Vector2 Origin, float Scale)>();
            var widths = new[] { 340f, 700f };
            var requested = new Rect(12.38f, 9.31f, 0, 18.63f);
            var opens = 0;
            Rect anchor = default;
            window.ExtraDraw = () => {
                for (var i = 0; i < widths.Length; i++) {
                    var width = widths[i];
                    var sample = new Rect(requested.x, requested.y + 25 * i, width - 25.6f, requested.height);
                    TransitionAssetPicker.ObjectField(sample, null, i is 0 ? typeof(Transform) : typeof(TransitionSingle),
                        _ => Assert.Fail("Clicking the picker must not write the field."), rect => { opens++; anchor = rect; }, value => value,
                        secondary: "Secondary column",
                        observe: (field, button, title, type) => rows.Add((width, field, button, title, type, GUIUtility.GUIToScreenPoint(Vector2.zero), EditorGUIUtility.pixelsPerPoint)));
                }
            };
            try {
                window.position = new Rect(20, 40, 700, 150);
                window.ShowUtility();
                var deadline = EditorApplication.timeSinceStartup + 600;
                while (rows.Count < 2 && EditorApplication.timeSinceStartup < deadline) { window.Repaint(); yield return null; }
                Assert.That(rows.Count, Is.GreaterThanOrEqualTo(2), "The two sampled object fields must repaint.");
                foreach (var row in rows.Take(2)) {
                    foreach (var rect in new[] { row.Field, row.Button, row.Title, row.Type }) {
                        foreach (var edge in new[] { (rect.xMin + row.Origin.x) * row.Scale, (rect.xMax + row.Origin.x) * row.Scale,
                            (rect.yMin + row.Origin.y) * row.Scale, (rect.yMax + row.Origin.y) * row.Scale })
                            Assert.That(edge, Is.EqualTo(Mathf.Round(edge)).Within(.001f), "Every painted or hit-tested edge is on the pixel grid.");
                    }
                    Assert.That(row.Field.xMin, Is.EqualTo(Mathf.Round((Mathf.Round(requested.x) + row.Origin.x) * row.Scale) / row.Scale - row.Origin.x).Within(.001f),
                        "The field starts at a whole logical point before snapping.");
                    Assert.That(row.Button.xMax, Is.EqualTo(row.Field.xMax));
                    Assert.That(row.Title.xMax, Is.LessThan(row.Type.xMin));
                    Assert.That(row.Type.xMax, Is.LessThan(row.Button.xMin));
                    Assert.That(row.Title.width, Is.GreaterThan(0));
                    Assert.That(row.Type.width, Is.GreaterThan(0));
                    TestContext.WriteLine($"FIX11_DRAW width={row.Width} scale={row.Scale} field={row.Field} picker={row.Button} title={row.Title} type={row.Type}");
                }
                var first = rows[0];
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = first.Button.center });
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = first.Button.center });
                Assert.That(opens, Is.EqualTo(1));
                Assert.That(anchor, Is.EqualTo(first.Field), "The picker uses the same pixel-snapped rect used to paint the field.");
            } finally { window.ExtraDraw = null; window.Close(); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator TwoDrawnInspectorsKeepPasteAndRepairEverySelectedOwnerInOneUndo() {
            var first = EditorResourcesAttribute.Keep(new GameObject("A")); var second = EditorResourcesAttribute.Keep(new GameObject("B")); var third = EditorResourcesAttribute.Keep(new GameObject("C"));
            var a = first.AddComponent<DrawerAuditHost>(); var b = second.AddComponent<DrawerAuditHost>(); var c = third.AddComponent<DrawerAuditHost>();
            foreach (var host in new[] { a, b, c }) { host.assigned.Source = TransitionSource.Custom; host.assigned.Custom.Add(first.transform); }
            using var single = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(b)); using var multi = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { b, c }));
            var window = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>()); var onePaint = 0; var multiPaint = 0;
            try {
                // Separate trees keep independent drawer/context state in one native host.
                window.ExtraDraw = () => {
                    GUILayout.BeginHorizontal();
                    try {
                        GUILayout.BeginVertical(GUILayout.Width(340));
                        try { single.Draw(false); if (Event.current.type is EventType.Repaint) onePaint++; }
                        finally { GUILayout.EndVertical(); }
                        GUILayout.BeginVertical(GUILayout.Width(700));
                        try { multi.Draw(false); if (Event.current.type is EventType.Repaint) multiPaint++; }
                        finally { GUILayout.EndVertical(); }
                    } finally { GUILayout.EndHorizontal(); }
                };
                window.position = new Rect(20, 40, 1060, 500);
                window.ShowUtility();
                var deadline = EditorApplication.timeSinceStartup + 600;
                while ((onePaint is 0 || multiPaint is 0) && EditorApplication.timeSinceStartup < deadline) { window.Repaint(); yield return null; }
                Assert.That(onePaint, Is.GreaterThan(0)); Assert.That(multiPaint, Is.GreaterThan(0));
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(first.transform)); Assert.That(((IUntypedTarget)c.assigned.Custom.Targets[0]).Object, Is.SameAs(first.transform));
                var beforeB = EditorJsonUtility.ToJson(b); var beforeC = EditorJsonUtility.ToJson(c);
                TransitionUses.Inspect(b, new Object[] { b, c }).Single(issue => issue.FieldPath == nameof(DrawerAuditHost.assigned)).Fix();
                single.UpdateTree(); multi.UpdateTree();
                Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object, Is.SameAs(second.transform)); Assert.That(((IUntypedTarget)c.assigned.Custom.Targets[0]).Object, Is.SameAs(third.transform));
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(EditorJsonUtility.ToJson(b), Is.EqualTo(beforeB)); Assert.That(EditorJsonUtility.ToJson(c), Is.EqualTo(beforeC));
            } finally {
                window.ExtraDraw = null; window.Close();
                Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(third);
            }
        }
        [Test]
        public void MissingAssetKeepsNavigationInsteadOfOfferingAnUnusableTargetFix() {
            var go = EditorResourcesAttribute.Keep(new GameObject("Missing asset")); var host = go.AddComponent<DrawerAuditHost>();
            try { Assert.That(TransitionUses.Inspect(host).Single(issue => issue.FieldPath == nameof(DrawerAuditHost.assigned)).FixLabel, Is.EqualTo("Select owner")); }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void PickerFallbackChecksEachOwnersOwnTargetTypeBeforeWriting() {
            var outside = EditorResourcesAttribute.Keep(new GameObject("Foreign"));
            var a = EditorResourcesAttribute.Keep(new GameObject("A")).AddComponent<DrawerAuditHost>();
            var b = EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>();
            a.assigned.Source = b.assigned.Source = TransitionSource.Custom;
            a.assigned.Custom.Add(outside.transform);
            b.assigned.Custom.Add(outside.AddComponent<AssetTarget>());
            Action<Object> pick = null;
            TransitionUseRepair.Repair(new Object[] { a, b }, nameof(DrawerAuditHost.assigned), (_, _, callback) => pick = callback);
            Assert.That(pick, Is.Not.Null);
            var before = new[] { EditorJsonUtility.ToJson(a), EditorJsonUtility.ToJson(b) };
            var undo = Undo.GetCurrentGroup();
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "Cannot assign transition target: the explicit component is not AssetTarget under every selected owner. Selection was not changed.");
            pick(a.transform);
            Assert.That(new[] { EditorJsonUtility.ToJson(a), EditorJsonUtility.ToJson(b) }, Is.EqualTo(before));
            Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(undo));
        }

        [Test]
        public void PickerFallbackRechecksLiveOwnerTypesWhenTheChoiceWrites() {
            var first = EditorResourcesAttribute.Keep(new GameObject("Source")); var second = EditorResourcesAttribute.Keep(new GameObject("B")); var third = EditorResourcesAttribute.Keep(new GameObject("C"));
            var a = first.AddComponent<DrawerAuditHost>(); var b = second.AddComponent<DrawerAuditHost>(); var c = third.AddComponent<DrawerAuditHost>();
            var child = EditorResourcesAttribute.Keep(new GameObject("Child")); child.transform.SetParent(first.transform);
            foreach (var host in new[] { a, b, c }) { host.assigned.Source = TransitionSource.Custom; host.assigned.Custom.Add(child.transform); }
            try {
                var beforeC = EditorJsonUtility.ToJson(c); string beforeB = null; var group = Undo.GetCurrentGroup();
                TransitionUseRepair.Repair(new Object[] { c, b }, nameof(DrawerAuditHost.assigned), (owner, type, pick) => {
                    b.assigned.Custom.Targets.Clear(); b.assigned.Custom.Targets.Add(new TransitionTarget<AssetTarget>(null)); beforeB = EditorJsonUtility.ToJson(b);
                    pick(third.transform);
                });
                Assert.That(Undo.GetCurrentGroup(), Is.EqualTo(group), "A stale picker must preflight the live field type before entering Undo.");
                Assert.That(EditorJsonUtility.ToJson(b), Is.EqualTo(beforeB)); Assert.That(EditorJsonUtility.ToJson(c), Is.EqualTo(beforeC));
            } finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); Object.DestroyImmediate(third); }
        }
        [Test]
        public void FindUsesIncludesStoredAssetsInBothCustomFieldFormsWhileIssuesStayActiveOnly() {
            FixtureProject.Require();
            const string Asset = "Assets/Review6StoredSingle.asset";
            const string Prefab = "Assets/Review6StoredUses.prefab";
            var single = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>()); single.Set(new TransitionUnboundTarget<AssetTarget>());
            var go = EditorResourcesAttribute.Keep(new GameObject("Stored uses")); var target = go.AddComponent<AssetTarget>(); var host = go.AddComponent<AssetUseHost>();
            host.assigned.Asset = single; host.assigned.Target = target; host.assigned.Source = TransitionSource.Custom;
            host.supplied.Asset = single; host.supplied.Source = TransitionSource.Custom;
            try {
                EditorResourcesAttribute.CreateAsset(single, Asset); PrefabUtility.SaveAsPrefabAsset(go, Prefab);
                Assert.That(TransitionUses.Inspect(host), Is.Empty, "Inactive branches stay out of current validation.");
                Assert.That(TransitionUses.Scan(new[] { Prefab }, single).Count(), Is.EqualTo(2), "Both stored references are future runtime sources.");
                Assert.That(TransitionUses.Find(single).Count(issue => issue.Message.Contains(Prefab)), Is.EqualTo(2));
                Assert.That(TransitionUses.BuildIssues(new[] { Prefab }), Is.Empty);
            } finally { Object.DestroyImmediate(go); AssetDatabase.DeleteAsset(Prefab); AssetDatabase.DeleteAsset(Asset); }
        }
    }
}