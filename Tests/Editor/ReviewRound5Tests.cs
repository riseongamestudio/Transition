using System;
using System.Linq;
using System.Collections;
using System.Reflection;
using Mono.Cecil;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using RiseOn.Core;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.OdinInspector.Editor.Drawers;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class ReviewRound5Tests {
        [Test]
        public void UseRootSetIncludesEveryReadablePackageAssetWithoutVendorNameFiltering() {
            var roots = PlayerGraph.UsePaths().ToHashSet(StringComparer.Ordinal);
            var packageAssets = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Packages/", StringComparison.Ordinal)
                && !AssetDatabase.IsValidFolder(path) && PlayerGraph.IsPath(path)
                && (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))).ToArray();
            Assert.That(packageAssets.All(roots.Contains), Is.True, "Every readable package asset must use the shared root set.");
        }

        [Test]
        public void FindUsesIncludesAConsumerPackagePrefabReadByTheScanner() {
            const string Package = "Packages/com.example.transitions.fix6";
            FixtureProject.RequireSetup(AssetDatabase.IsValidFolder(Package), "Register the com.example.transitions.fix6 fixture package for the consumer-package root regression.");
            FixtureProject.Require();
            var single = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
            single.Set(new TransitionUnboundTarget<AssetTarget>());
            var source = EditorResourcesAttribute.Keep(new GameObject("Consumer use"));
            const string AssetPath = "Assets/Review5Single.asset";
            const string PrefabPath = Package + "/Consumer.prefab";
            try {
                EditorResourcesAttribute.CreateAsset(single, AssetPath);
                source.AddComponent<AssetUseHost>().assigned.Asset = single;
                PrefabUtility.SaveAsPrefabAsset(source, PrefabPath);
                var scanned = TransitionUses.Scan(new[] { PrefabPath }, single).Select(issue => issue.Message).ToArray();
                Assert.That(scanned.Length, Is.EqualTo(1), "The build scanner reads the registered consumer prefab.");
                Assert.That(TransitionUses.Find(single).Select(issue => issue.Message), Does.Contain(scanned.Single()));
                Assert.That(TransitionUses.BuildIssues(new[] { PrefabPath }), Is.Not.Empty, "The same prefab is also an invalid use until its target is assigned.");
            } finally {
                Object.DestroyImmediate(source);
                AssetDatabase.DeleteAsset(PrefabPath);
                AssetDatabase.DeleteAsset(AssetPath);
            }
        }

        [Test]
        public void ModifierAndSourceContractsKeepUtilsReplaceTypeVisible() {
            Assert.That(typeof(ITransitionModifier<,>).IsDefined(typeof(HideReplaceTypeAttribute), true), Is.False);
            Assert.That(typeof(ITransitionSource<,>).IsDefined(typeof(HideReplaceTypeAttribute), true), Is.False);
        }

        [Test]
        public void UtilsReplacementUsesPublicDrawerExtensionWithoutPackSuppression() {
            var owner = EditorResourcesAttribute.Keep(new GameObject("Modifier source 37"));
            var host = owner.AddComponent<DrawerAuditHost>();
            try {
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
                var modifier = tree.GetPropertyAtPath(nameof(DrawerAuditHost.property)).Children[nameof(TransitionProperty<object, float>.modifier)];
                foreach (var property in new[] { modifier, modifier.Children[nameof(AdditionModifier<object, float>.from)] }) {
                    property.GetActiveDrawerChain();
                    Assert.That(property.GetAttribute<HideReplaceTypeAttribute>(), Is.Null);
                    var menu = new GenericMenu();
                    property.PopulateGenericMenu(menu);
                    Assert.That(menu.GetItemCount(), Is.GreaterThan(0), "The public drawer extension adds its standard actions.");
                }
            } finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void SingleCallerPrivateHelpersStayInsideTheirServingFunction() {
            var loaded = AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location)).ToArray();
            using var resolver = new DefaultAssemblyResolver();
            foreach (var assembly in loaded) resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(assembly.Location));
            // Unity may load a filtered test assembly for a focused run. Audit the complete
            // compiled pack assemblies, so direct test and optional-assembly callers count too.
            var directory = System.IO.Path.GetDirectoryName(typeof(Transition).Assembly.Location);
            resolver.AddSearchDirectory(directory);
            var modules = System.IO.Directory.GetFiles(directory, "RiseOn.*.dll")
                .Where(path => System.IO.Path.GetFileName(path).StartsWith("RiseOn.Transition", StringComparison.Ordinal)
                    || System.IO.Path.GetFileName(path).StartsWith("RiseOn.Serialization", StringComparison.Ordinal))
                .Select(path => AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = resolver, InMemory = true })).ToArray();
            try {
                var methods = modules.SelectMany(assembly => assembly.MainModule.GetTypes()).SelectMany(type => type.Methods).ToArray();
                var callers = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.HashSet<string>>();
                foreach (var method in methods.Where(method => method.HasBody)) foreach (var instruction in method.Body.Instructions) {
                    if (instruction.Operand is not MethodReference reference) continue;
                    var called = reference.Resolve();
                    if (called is null) continue;
                    if (!callers.TryGetValue(called.FullName, out var values)) callers.Add(called.FullName, values = new());
                    values.Add(Root(method));
                }
                System.IO.File.WriteAllLines("Library/SingleCallerAudit.txt", methods.Where(method => !method.IsConstructor && !IsTest(method)
                    && (method.IsPrivate || method.IsAssembly) && !method.Name.StartsWith("<", StringComparison.Ordinal))
                    .Select(method => method.FullName + "\t" + (callers.TryGetValue(method.FullName, out var values)
                        ? string.Join(" | ", values.Where(caller => caller != Root(method)).OrderBy(value => value, StringComparer.Ordinal)) : string.Empty)));
                // Test assemblies count as callers, but only shipped helpers are audited.
                var single = methods.Where(method => !IsTest(method) && (method.IsPrivate || method.IsAssembly) && !method.IsConstructor && !method.IsGetter && !method.IsSetter
                    && !method.Name.StartsWith("<", StringComparison.Ordinal)
                    && method.CustomAttributes.All(attribute => attribute.AttributeType.Name is "IteratorStateMachineAttribute" or "AsyncStateMachineAttribute")
                    && callers.TryGetValue(method.FullName, out var values) && values.Where(caller => caller != Root(method)).Count() is 1
                    && (method.IsPrivate || methods.Any(caller => values.Contains(Root(caller))
                        && (caller.DeclaringType.FullName == method.DeclaringType.FullName || caller.DeclaringType.FullName.StartsWith(method.DeclaringType.FullName + "/", StringComparison.Ordinal)))))
                    .Select(method => method.FullName).ToArray();
                Assert.That(single, Is.Empty, "A single-function implementation helper belongs inside its serving function, including iterator helpers.");
            } finally { foreach (var module in modules) module.Dispose(); }

            static bool IsTest(MethodDefinition method) {
                var name = method.Module.Assembly.Name.Name;
                return name.Contains(".Tests", StringComparison.Ordinal) || name.EndsWith("Tests", StringComparison.Ordinal);
            }

            // Lambdas and iterator/async bodies belong to their source function. Counting
            // their generated methods separately can hide a helper serving only that function.
            static string Root(MethodDefinition method) {
                var type = method.DeclaringType;
                var name = method.Name;
                if (!type.Name.StartsWith("<", StringComparison.Ordinal) && !name.StartsWith("<", StringComparison.Ordinal)) return method.FullName;
                if (type.Name.StartsWith("<", StringComparison.Ordinal) && type.Name.Contains(">d__")) name = type.Name[1..type.Name.IndexOf(">d__", StringComparison.Ordinal)];
                while (type.DeclaringType is not null && type.Name.StartsWith("<", StringComparison.Ordinal)) type = type.DeclaringType;
                while (name.StartsWith("<", StringComparison.Ordinal)) {
                    var depth = 0;
                    var end = -1;
                    for (var index = 0; index < name.Length; index++) {
                        if (name[index] is '<') depth++;
                        else if (name[index] is '>' && --depth is 0) { end = index; break; }
                    }
                    if (end is < 0) break;
                    name = name[1..end];
                }
                var source = type.Methods.Where(value => value.Name == name).ToArray();
                return source.Length is 1 ? source[0].FullName : type.FullName + "::" + name;
            }
        }

        [UnityTest]
        public IEnumerator StandardMenuRetainsPrefabListAndNullActions() {
            const string Path = "Assets/Review5Menu.prefab";
            var source = EditorResourcesAttribute.Keep(new GameObject("Review5 menu"));
            GameObject instance = null;
            AssetTestWindow window = null;
            var windowShown = false;
            try {
                var host = source.AddComponent<DrawerAuditHost>();
                host.noneTarget = new TransitionTarget<Transform>(source.transform, "original");
                host.transition.Targets.Add(new TransitionTarget<Transform>(source.transform, "list"));
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, Path);
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                host = instance.GetComponent<DrawerAuditHost>();
                using (var serialized = EditorResourcesAttribute.Serialized(host)) {
                    serialized.FindProperty(nameof(DrawerAuditHost.assigned) + "." + nameof(AssignedTransition.source)).enumValueIndex = (int)TransitionSource.Custom;
                    serialized.ApplyModifiedProperties();
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(host);
                using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
                tree.UpdateTree();
                var property = tree.GetPropertyAtPath(nameof(DrawerAuditHost.noneTarget));
                Assert.That(property, Is.Not.Null, "Odin must expose the fixture's SerializeReference field before testing its menu.");
                Assert.That(host.noneTarget, Is.Not.Null, "The null action must start with a populated reference.");
                Assert.That(property.ValueEntry.WeakSmartValue, Is.SameAs(host.noneTarget));
                Assert.That(property.GetAttribute<DisableContextMenuAttribute>(), Is.Null, "Odin's complete standard context menu is enabled.");
                Assert.That(PrefabUtility.HasPrefabInstanceAnyOverrides(instance, false), Is.True);
                // These are Odin member paths, not Unity's Array.data[0] path.
                var transition = tree.GetPropertyAtPath(nameof(DrawerAuditHost.transition));
                Assert.That(transition, Is.Not.Null, "Missing Odin property: transition.");
                var targets = transition.Children[nameof(Transition.targets)];
                Assert.That(targets, Is.Not.Null, "Missing Odin property: transition.targets.");
                var items = targets.Children[nameof(RiseOn.Serialization.ListSerRef<ITransitionTarget>.items)];
                Assert.That(items, Is.Not.Null, "Missing Odin property: transition.targets.items.");
                Assert.That(items.Children.Count, Is.EqualTo(1), "The prefab must retain its target list element.");
                var element = items.Children[0];
                Assert.That(element, Is.Not.Null, "Missing Odin list element: transition.targets.items[0].");
                var value = element.Children[nameof(RiseOn.Serialization.SerRef<ITransitionTarget>.value)];
                Assert.That(value, Is.Not.Null, "The list element must expose the target reference it draws.");
                Assert.That(value.ValueEntry.WeakSmartValue, Is.SameAs(host.transition.Targets[0]));
                Assert.That(element.GetAttribute<DisableContextMenuAttribute>(), Is.Null, "List elements keep their standard actions.");
                var repaints = 0;
                // Do not allocate/register an unopened window while property assertions can fail.
                window = ScriptableObject.CreateInstance<AssetTestWindow>();
                window.ExtraDraw = () => { tree.BeginDraw(true); try { property.Draw(); element.Draw(); if (Event.current.type is EventType.Repaint) repaints++; } finally { tree.EndDraw(); } };
                window.ShowUtility();
                windowShown = true;
                EditorResourcesAttribute.Keep(window);
                var deadline = EditorApplication.timeSinceStartup + 600;
                while (repaints is 0 && EditorApplication.timeSinceStartup < deadline) { window.Repaint(); yield return null; }
                Assert.That(repaints, Is.GreaterThan(0));
                window.ExtraDraw = null;
                // Public value-entry and prefab APIs prove the actions' effects. The native
                // menu labels are verified by captures, never by reading GenericMenu internals.
                Undo.IncrementCurrentGroup(); tree.RecordUndoForChanges = true;
                property.ValueEntry.WeakSmartValue = null;
                property.ValueEntry.ApplyChanges(); tree.ApplyChanges();
                Assert.That(host.noneTarget, Is.Null);
                Undo.FlushUndoRecordObjects(); Undo.PerformUndo();
                Assert.That(host.noneTarget, Is.Not.Null);
                Assert.That(((IUntypedTarget)host.noneTarget).Object, Is.SameAs(host.transform), "Undo must restore the original prefab reference.");
                using var stored = EditorResourcesAttribute.Serialized(host);
                var label = stored.FindProperty(nameof(DrawerAuditHost.assigned) + "." + nameof(AssignedTransition.source));
                PrefabUtility.RevertPropertyOverride(label, InteractionMode.AutomatedAction);
                Assert.That(host.assigned.Source, Is.EqualTo(TransitionSource.Asset));
                stored.Update();
                label.enumValueIndex = (int)TransitionSource.Custom; stored.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(host); stored.Update();
                PrefabUtility.ApplyPropertyOverride(label, Path, InteractionMode.AutomatedAction);
                Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<DrawerAuditHost>().assigned.Source, Is.EqualTo(TransitionSource.Custom));
            } finally {
                try {
                    if (window) {
                        window.ExtraDraw = null;
                        // Unity 6000.7 Close dereferences m_Parent on a never-shown window.
                        try { if (windowShown) window.Close(); }
                        finally { if (window) Object.DestroyImmediate(window); }
                    }
                } finally {
                    try { if (instance) Object.DestroyImmediate(instance); }
                    finally {
                        try { if (source) Object.DestroyImmediate(source); }
                        finally { AssetDatabase.DeleteAsset(Path); }
                    }
                }
            }
        }
    }
}