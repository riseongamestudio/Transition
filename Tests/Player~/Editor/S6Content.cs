using System;
using System.IO;
using System.Linq;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.SceneManagement;
using UnityEngine;

// Content and Player scenarios of the s6 round. Each method runs in one Editor session.
public static class S6Content {
    private static string Descriptor => UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml";

    // Bakes the processor's final state into the source scene, so a content scene whose journal is gone still has the
    // same members in its source. The extra object carries a node that the processor removes (review12 finding 4).
    public static void PrepareSource() {
        var scene = EditorSceneManager.OpenScene("Assets/S4Content.unity");
        var host = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<S4ContentHost>()).Single();
        var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(candidate => candidate.GetName().Name is "Reviewer.Dot[Payload]");
        host.Payload = (IReviewerPayload)Activator.CreateInstance(assembly.GetType("ReviewerBracket.ArrayPayload"));
        var branch = new RiseOn.Transitions.TransitionBranch<S4ContentHost, IReviewerPayload>(nameof(S4ContentHost.Child));
        branch.Nodes.Add((RiseOn.Transitions.ITransitionNode<IReviewerPayload>)LinkerProbe.Node<IReviewerPayload>(nameof(IReviewerPayload.Value)));
        host.Node = branch;
        if (!scene.GetRootGameObjects().Any(root => root.name is "S6 removed by processor")) {
            new GameObject("S6 removed by processor").AddComponent<LinkerSceneHost>().Node = LinkerProbe.Node<LinkerTarget>(nameof(LinkerTarget.Unused));
        }
        EditorSceneManager.SaveScene(scene);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Debug.Log("S6_SOURCE_PREPARED");
    }

    // Damages one record the Player reads, then builds the Player.
    public static void Damage() {
        var kind = Environment.GetEnvironmentVariable("S6_DAMAGE");
        var json = Descriptor + ".json";
        switch (kind) {
            case "xml": File.WriteAllText(Descriptor, File.ReadAllText(Descriptor).Substring(0, 120)); break;
            case "json": File.WriteAllText(json, File.ReadAllText(json).Substring(0, 20)); break;
            case "deleted": File.Delete(Descriptor); File.Delete(json); break;
            case "mismatch": File.WriteAllText(Descriptor, File.ReadAllText(Descriptor).Replace("<type fullname=\"ReviewerBracket.ArrayPayload\"", "<type fullname=\"ReviewerBracket.ArrayPayloadX\"")); break;
            case "scene":
                // The scene changes after the content build: its journal must be rejected, not trusted.
                File.Delete(Descriptor); File.Delete(json);
                var scene = EditorSceneManager.OpenScene("Assets/S4Content.unity");
                new GameObject("S6 edited after the content build");
                EditorSceneManager.SaveScene(scene);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                break;
            case "preinstall":
                // Content built before the pack was installed: Addressables' own link.xml, no descriptor, no journal.
                File.Delete(Descriptor); File.Delete(json);
                var journal = Path.GetFullPath("Library/RiseOn.Transitions/ContentScenes");
                if (!journal.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unexpected journal path");
                if (Directory.Exists(journal)) Directory.Delete(journal, true);
                break;
            default: throw new InvalidOperationException("S6_DAMAGE=" + kind);
        }
        Debug.Log("S6_DAMAGED " + kind);
        S4ContentBuild.Player();
        if (kind is "xml" or "json" or "deleted" or "mismatch") {
            var record = JsonUtility.FromJson<DescriptorHash>(File.ReadAllText(Descriptor + ".json"));
            using var sha = System.Security.Cryptography.SHA256.Create();
            var hash = Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(Descriptor))));
            if (record is null || record.Hash != hash) throw new InvalidOperationException("S6_RECORD_REPAIR_ASSERT: content descriptor hash was not repaired.");
            Debug.Log("S6_RECORD_REPAIR_PASS kind=" + kind);
        }
    }

    [Serializable] private sealed class DescriptorHash { public string Hash; }

    // The content scene is also in the Player build list: both builds use that scene's own dependency.
    public static void BothPlayer() {
        S6BothObserver.Count = 0;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.High);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/S1LinkerFixtures/Closed.unity", "Assets/S4Content.unity" }, target = BuildTarget.StandaloneWindows64,
            locationPathName = "Build/S6Both/Both.exe", options = BuildOptions.None
        });
        if (report.summary.result is not UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new BuildFailedException("Both " + report.summary.result);
        File.Copy("Library/RiseOn.Transitions/link.xml", "D:/Temp/transitions-1.1/logs/f-both-" + Environment.GetEnvironmentVariable("S6_PHASE") + ".xml", true);
        Debug.Log("S6_BOTH count=" + S6BothObserver.Count);
    }

    public static void ProbeHash() {
        var scene = "Assets/S4Content.unity";
        var guid = AssetDatabase.AssetPathToGUID(scene);
        var journal = File.ReadAllText("Library/RiseOn.Transitions/ContentScenes/StandaloneWindows64/" + guid + ".json");
        var revision = journal.Split(new[] { "\"Revision\":\"" }, StringSplitOptions.None)[1].Split('"')[0];
        Debug.Log("S6_PROBE journal=" + journal.Split(new[] { "\"Output\":\"" }, StringSplitOptions.None)[1].Split('"')[0] + " before=" + AssetDatabase.GetAssetDependencyHash(scene));
        AssetDatabase.RegisterCustomDependency(RiseOn.Transitions.Editor.LinkerSceneCache.DependencyKey(BuildTarget.StandaloneWindows64, guid, false), Hash128.Compute(revision));
        Debug.Log("S6_PROBE after=" + AssetDatabase.GetAssetDependencyHash(scene));
        AssetDatabase.Refresh();
        Debug.Log("S6_PROBE refreshed=" + AssetDatabase.GetAssetDependencyHash(scene));
    }

    // One method, one call stack: the content build and the Player build.
    public static void Combined() {
        S4ContentBuild.Content();
        S4ContentBuild.Player();
        Debug.Log("S6_COMBINED_PASS");
    }

    // A content build that is canceled by SBP after its scope opened, then the Player in the same call stack.
    public static void Canceled() {
        var previous = ContentPipeline.BuildCallbacks.PostScriptsCallbacks;
        ContentPipeline.BuildCallbacks.PostScriptsCallbacks = (parameters, results) => {
            previous?.Invoke(parameters, results);
            return ReturnCode.Canceled;
        };
        try {
            AddressableAssetSettings.BuildPlayerContent(out var result);
            Debug.Log("S6_CONTENT_CANCELED error=" + result.Error);
        } finally { ContentPipeline.BuildCallbacks.PostScriptsCallbacks = previous; }
        S4ContentBuild.Player();
        Debug.Log("S6_CANCELED_PASS");
    }

    // A content build whose scene processor throws, then the Player in the same call stack.
    public static void Failed() {
        Environment.SetEnvironmentVariable("S6_FAIL_CONTENT", "1");
        try {
            AddressableAssetSettings.BuildPlayerContent(out var result);
            Debug.Log("S6_CONTENT_FAILED error=" + result.Error);
        } finally { Environment.SetEnvironmentVariable("S6_FAIL_CONTENT", null); }
        S4ContentBuild.Player();
        Debug.Log("S6_FAILED_PASS");
    }
}

[UnityEditor.Build.BuildCallbackVersion(1)] public sealed class S6BothObserver : UnityEditor.Build.IProcessSceneWithReport {
    public static int Count;
    public int callbackOrder => 0;
    public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, UnityEditor.Build.Reporting.BuildReport report) {
        if (report is not null && scene.path is "Assets/S4Content.unity") Count++;
    }
}