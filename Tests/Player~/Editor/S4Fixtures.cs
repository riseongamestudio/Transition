using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class S4Fixtures {
    public static void Add() {
        var scene = EditorSceneManager.OpenScene("Assets/S1LinkerFixtures/Closed.unity");
        var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name is "Reviewer.Dot[Payload]");
        foreach (var kind in new[] { "nested", "list", "array", "generic" }) {
            var host = new GameObject("S4 payload " + kind).AddComponent<S4FixtureHost>();
            var leaf = LinkerProbe.Node<IReviewerPayload>(nameof(IReviewerPayload.Value));
            if (kind is "nested" or "generic") {
                var type = kind is "nested" ? assembly.GetType("ReviewerBracket.NestedPayload") : AppDomain.CurrentDomain.GetAssemblies().Single(candidate => candidate.GetName().Name is "Reviewer.GenericPayload").GetType("ReviewerGeneric.GenericPayload`1");
                if (type.IsGenericTypeDefinition) type = type.MakeGenericType(typeof(int));
                host.Payload = (IReviewerPayload)Activator.CreateInstance(type);
                if (kind is "generic") {
                    type.GetField("Nested").SetValue(host.Payload, Activator.CreateInstance(assembly.GetType("ReviewerBracket.GenericLeaf")));
                    type.GetField("Tag").SetValue(host.Payload, 37);
                }
                host.Nodes = new object[] { new TransitionBranch<S4FixtureHost, IReviewerPayload>(nameof(S4FixtureHost.Child)), leaf };
            } else {
                var payload = (IReviewerPayload)Activator.CreateInstance(assembly.GetType(kind is "list" ? "ReviewerBracket.ListPayload" : "ReviewerBracket.ArrayPayload"));
                if (kind is "list") {
                    host.List = new List<IReviewerPayload> { payload };
                    host.Nodes = new object[] { new TransitionProperty<S4FixtureHost, List<IReviewerPayload>>(nameof(S4FixtureHost.Items), null), leaf };
                } else {
                    host.Array = new[] { payload };
                    host.Nodes = new object[] { new TransitionProperty<S4FixtureHost, IReviewerPayload[]>(nameof(S4FixtureHost.Elements), null), leaf };
                }
            }
        }
        var used = new GameObject("S4 used getter").AddComponent<S4FixtureHost>();
        used.Nodes = new[] { LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.PlayOnly)), LinkerProbe.Node<S4FixtureHost>(nameof(S4FixtureHost.SideEffect)) };
        new GameObject("S4 unrelated throwing getter").AddComponent<S4FixtureHost>().Throw = true;
        var events = new GameObject("S4 event hiding").AddComponent<S4FixtureHost>();
        events.Nodes = new object[] {
            LinkerProbe.Node<S4FixtureHost.Derived>(nameof(S4FixtureHost.Base.Value)),
            new TransitionBranch<S4FixtureHost.Derived, S4FixtureHost.Leaf>(nameof(S4FixtureHost.Base.Child))
        };
        var excluded = new GameObject("S4 excluded parent") { tag = "EditorOnly" };
        var child = new GameObject("S4 excluded child");
        child.transform.SetParent(excluded.transform);
        child.AddComponent<S4FixtureHost>().Nodes = new[] { LinkerProbe.Node<S4FixtureHost.Excluded>(nameof(S4FixtureHost.Excluded.FromEditorOnly)) };
        AssetDatabase.CreateFolder("Assets/S1LinkerFixtures", "Editor");
        var hidden = ScriptableObject.CreateInstance<LinkerAssetHost>();
        hidden.Node = LinkerProbe.Node<S4FixtureHost.Excluded>(nameof(S4FixtureHost.Excluded.FromEditorFolder));
        AssetDatabase.CreateAsset(hidden, "Assets/S1LinkerFixtures/Editor/Hidden.asset");
        var root = ScriptableObject.CreateInstance<LinkerAssetHost>();
        root.Next = hidden;
        AssetDatabase.CreateAsset(root, "Assets/S1LinkerFixtures/EditorReference.asset");
        var references = new GameObject("S4 excluded reference").AddComponent<S4FixtureHost>();
        references.Reference = root;
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Debug.Log("S4_FIXTURES_PREPARED");
    }
}