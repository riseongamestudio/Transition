using System;
using System.IO;
using System.Linq;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Build.Pipeline.Utilities;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class S4ContentBuild {
    public static int Callbacks;
    public static void Setup() {
        RiseOn.Transitions.TestFixtures.EditorFixtureHooks.Prepare();
        S4Fixtures.Add();
        Prepare();
    }
    public static void Prepare() {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("S4 content host").AddComponent<S4ContentHost>();
        EditorSceneManager.SaveScene(scene, "Assets/S4Content.unity");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
        var group = settings.FindGroup("S4 content");
        if (!group) group = settings.CreateGroup("S4 content", false, false, false, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
        group.GetSchema<BundledAssetGroupSchema>().IncludeInBuild = true;
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/S4Content.unity"), group).address = "S4ContentScene";
        AssetDatabase.SaveAssets();
    }
    public static void Clean() {
        AddressableAssetSettings.CleanPlayerContent();
        var path = Path.GetFullPath(UnityEngine.AddressableAssets.Addressables.BuildPath);
        if (!path.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unexpected content output path");
        if (Directory.Exists(path)) Directory.Delete(path, true);
        var delivered = Path.GetFullPath("Build/S4Content/Content_Data/StreamingAssets/aa");
        if (!delivered.StartsWith(Path.GetFullPath("Build/S4Content") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unexpected delivery path");
        if (Directory.Exists(delivered)) Directory.Delete(delivered, true);
        BuildCache.PurgeCache(false);
        Debug.Log("S4_CONTENT_CLEAN_PASS");
    }
    public static void Purge() { BuildCache.PurgeCache(false); }
    public static void Deliver() {
        var source = Path.GetFullPath(UnityEngine.AddressableAssets.Addressables.BuildPath);
        var target = Path.GetFullPath("Build/S4Content/Content_Data/StreamingAssets/aa");
        Directory.CreateDirectory(target);
        foreach (var path in Directory.GetFiles(source, "*", SearchOption.AllDirectories)) {
            var destination = Path.Combine(target, Path.GetRelativePath(source, path));
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(path, destination, true);
        }
        Debug.Log("S4_CONTENT_DELIVER_PASS source=" + source);
    }
    public static void Content() {
        var before = Callbacks;
        AddressableAssetSettings.BuildPlayerContent(out var result);
        if (!string.IsNullOrEmpty(result.Error)) throw new BuildFailedException(result.Error);
        Debug.Log("S4_CONTENT_BUILD_PASS callbacks=" + (Callbacks - before));
    }
    public static void Player() {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.High);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/S1LinkerFixtures/Closed.unity" }, target = BuildTarget.StandaloneWindows64,
            locationPathName = "Build/S4Content/Content.exe", options = BuildOptions.None
        });
        if (report.summary.result is not BuildResult.Succeeded) throw new BuildFailedException("Content Player " + report.summary.result);
        File.Copy("Library/RiseOn.Transitions/link.xml", "D:/Temp/transitions-1.1/logs/f-content-" + (Environment.GetEnvironmentVariable("S4_CONTENT_LABEL") ?? "link") + ".xml", true);
        Debug.Log($"S4_CONTENT_PLAYER_BUILD_PASS size={report.summary.totalSize} seconds={report.summary.totalTime.TotalSeconds}");
    }
}

[BuildCallbackVersion(2)] public sealed class S4ContentProcessor : IProcessSceneWithReport {
    public int callbackOrder => int.MaxValue;
    public void OnProcessScene(Scene scene, BuildReport report) {
        if (report is not null || scene.path is not "Assets/S4Content.unity" || EditorApplication.isPlayingOrWillChangePlaymode) return;
        S4ContentBuild.Callbacks++;
        if (Environment.GetEnvironmentVariable("S6_FAIL_CONTENT") is "1") throw new InvalidOperationException("S6 injected content build failure");
        var host = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<S4ContentHost>()).Single();
        // The source scene carries a node on this object; the processor removes it, so it never ships (review12 finding 4).
        foreach (var removed in scene.GetRootGameObjects().Where(root => root.name is "S6 removed by processor").ToArray()) UnityEngine.Object.DestroyImmediate(removed);
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var bracket = assemblies.Single(assembly => assembly.GetName().Name is "Reviewer.Dot[Payload]");
        var type = Environment.GetEnvironmentVariable("S4_CONTENT_GENERIC") is "1" ? assemblies.Single(assembly => assembly.GetName().Name is "Reviewer.GenericPayload").GetType("ReviewerGeneric.GenericPayload`1").MakeGenericType(typeof(long)) : bracket.GetType(Environment.GetEnvironmentVariable("S4_CONTENT_NESTED") is "1" ? "ReviewerBracket.NestedPayload" : "ReviewerBracket.ArrayPayload");
        host.Payload = (IReviewerPayload)Activator.CreateInstance(type);
        if (type.IsGenericType) {
            type.GetField("Tag").SetValue(host.Payload, 37L);
            type.GetField("Nested").SetValue(host.Payload, Activator.CreateInstance(bracket.GetType("ReviewerBracket.GenericLeaf")));
        }
        var branch = new TransitionBranch<S4ContentHost, IReviewerPayload>(nameof(S4ContentHost.Child));
        branch.Nodes.Add((ITransitionNode<IReviewerPayload>)LinkerProbe.Node<IReviewerPayload>(nameof(IReviewerPayload.Value)));
        host.Node = branch;
    }
}