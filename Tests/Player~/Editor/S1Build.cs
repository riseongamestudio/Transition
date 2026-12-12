using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class S1Build {
    public static void Run() {
        RiseOn.Transitions.TestFixtures.EditorFixtureHooks.Prepare();
        S4Fixtures.Add();
        B12Build.Prepare();
        var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
        foreach (var group in settings.groups) {
            if (!group || group.GetSchema<BundledAssetGroupSchema>() is not { } schema) continue;
            schema.IncludeInBuild = group.name is "S1 Linker" or "B12 content";
            EditorUtility.SetDirty(schema);
        }
        AssetDatabase.SaveAssets();
        var preview = EditorSceneManager.OpenPreviewScene("Assets/S1LinkerFixtures/Closed.unity");
        try {
            var host = preview.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<RiseOn.Transitions.TestFixtures.ReviewerPayloadHost>(true)).Single();
            if (host.Payload is null || UnityEditor.SerializationUtility.GetManagedReferencesWithMissingTypes(host).Length is not 0) throw new InvalidOperationException("Reviewer payload did not survive independent Editor reload");
            Debug.Log("S3_PAYLOAD_EDITOR_RELOAD missing=0 concrete=" + host.Payload.GetType());
        } finally { EditorSceneManager.ClosePreviewScene(preview); }
        S1OddFixtures.SaveNodes();
        const string Missing = "Assets/S1OddResources/Resources/ExpectedMissingEditorType.asset";
        AssetDatabase.DeleteAsset(Missing);
        if (!AssetDatabase.CopyAsset("Assets/S1OddReloadNegatives/S1.Dot[Source].asset", Missing)) throw new InvalidOperationException("Missing-type fixture copy failed");
        AssetDatabase.ImportAsset(Missing, ImportAssetOptions.ForceSynchronousImport);
        var missing = AssetDatabase.LoadAssetAtPath<RiseOn.Transitions.TestFixtures.LinkerAssetHost>(Missing);
        if (missing.Node is not null || UnityEditor.SerializationUtility.GetManagedReferencesWithMissingTypes(missing).Length is not 1) throw new InvalidOperationException("Unity did not lose the expected node on reload");
        AddressableAssetSettings.BuildPlayerContent(out var content);
        if (!string.IsNullOrEmpty(content.Error)) throw new BuildFailedException(content.Error);
        var setup = EditorSceneManager.GetSceneManagerSetup();
        var files = AssetDatabase.GetAllAssetPaths().Where(path => (path.StartsWith("Assets/S1LinkerFixtures/") || path.StartsWith("Assets/S1OddResources/") || path.StartsWith("Assets/S1OddAssemblies/")) && File.Exists(path)).ToDictionary(path => path, File.ReadAllBytes);
        var output = Environment.GetEnvironmentVariable("S1_PLAYER_OUTPUT");
        if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Set S1_PLAYER_OUTPUT");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.High);
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/S1LinkerFixtures/Closed.unity" }, locationPathName = output,
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.CleanBuildCache
        });
        if (report.summary.result is not BuildResult.Succeeded) throw new BuildFailedException("S1 build: " + report.summary.result);
        var first = File.ReadAllText("Library/RiseOn.Transitions/link.xml");
        File.WriteAllText(@"D:/Temp/transitions-1.1/logs/f-cold.xml", first);
        var count = S1BuildObserver.ProcessCount;
        if (count is not 1) throw new InvalidOperationException("Expected one processed scene, got " + count);
        var warm = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/S1LinkerFixtures/Closed.unity" }, locationPathName = output,
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
        });
        if (warm.summary.result is not BuildResult.Succeeded) throw new BuildFailedException("S3 warm build: " + warm.summary.result);
        if (S1BuildObserver.ProcessCount != count) throw new InvalidOperationException("Second build did not use the cached scene");
        var second = File.ReadAllText("Library/RiseOn.Transitions/link.xml");
        if (first != second) throw new InvalidOperationException("Cached build changed the descriptor");
        File.WriteAllText(@"D:/Temp/transitions-1.1/logs/f-warm.xml", second);
        Debug.Log("S3_CACHE_PASS cold_callbacks=1 warm_callbacks=0 xml_identical=true");
        if (!EditorSceneManager.GetSceneManagerSetup().Select(scene => (scene.path, scene.isLoaded, scene.isActive)).SequenceEqual(setup.Select(scene => (scene.path, scene.isLoaded, scene.isActive)))) throw new InvalidOperationException("Build changed open scenes");
        foreach (var pair in files) if (!File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)) throw new InvalidOperationException("Build changed " + pair.Key);
        File.Copy("Library/RiseOn.Transitions/link.xml", @"D:\Temp\transitions-1.1\logs\f-real-callback.xml", true);
        Debug.Log("S3_HIGH_BUILD_PASS scenes_and_assets_unchanged");
    }
}