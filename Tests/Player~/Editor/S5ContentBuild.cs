using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.Build;
using UnityEngine;
using UnityEditor.SceneManagement;
using RiseOn.Transitions.TestFixtures;
public static class S5ContentBuild {
    public static void Cache() {
        S4ContentBuild.Clean();
        S4ContentBuild.Content();
        var cold = File.ReadAllText(UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml");
        if (!cold.Contains("ReviewerBracket.ArrayPayload")) throw new Exception("Final processor payload missing");
        var before = S4ContentBuild.Callbacks;
        S4ContentBuild.Content();
        var warm = S4ContentBuild.Callbacks - before;
        if (warm is not 0) throw new Exception("SBP warm build did not reuse scenes");
        if (File.ReadAllText(UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml") != cold) throw new Exception("Warm content descriptor differs");
        var path = Path.GetFullPath("Library/RiseOn.Transitions/ContentScenes");
        if (!path.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new Exception("Invalid content journal target");
        Directory.Delete(path, true);
        before = S4ContentBuild.Callbacks;
        S4ContentBuild.Content();
        var recovered = S4ContentBuild.Callbacks - before;
        if (recovered is not 2) throw new Exception("SBP custom dependency did not invalidate both scene passes: " + recovered);
        if (File.ReadAllText(UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml") != cold) throw new Exception("Recovered descriptor differs");
        File.Copy(UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml", "D:/Temp/transitions-1.1/logs/f-content-final.xml", true);
        Debug.Log("S5_SBP_CACHE_PASS callbacks=2/0/2 xml_identical=true");
    }
    public static void DefaultPlayer() {
        AddressableAssetSettingsDefaultObject.Settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
        AssetDatabase.SaveAssets();
        S4ContentBuild.Player();
        AddressableAssetSettingsDefaultObject.Settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
        AssetDatabase.SaveAssets();
        Debug.Log("S5_DEFAULT_CONTENT_PLAYER_PASS");
    }
    public static void PrepareUpdate() {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        settings.BuildRemoteCatalog = true;
        settings.profileSettings.SetValue(settings.activeProfileId, AddressableAssetSettings.kRemoteBuildPath, "ServerData/[BuildTarget]");
        settings.profileSettings.SetValue(settings.activeProfileId, AddressableAssetSettings.kRemoteLoadPath, new Uri(Path.GetFullPath("ServerData") + Path.DirectorySeparatorChar).AbsoluteUri + "[BuildTarget]");
        settings.RemoteCatalogBuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath);
        settings.RemoteCatalogLoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath);
        AssetDatabase.SaveAssets();
    }
    public static void ChangeUpdate() {
        var scene = EditorSceneManager.OpenScene("Assets/S4Content.unity");
        if (GameObject.Find("S5 updated content") is { } prior) UnityEngine.Object.DestroyImmediate(prior);
        new GameObject("S5 updated content").AddComponent<LinkerSceneHost>().Node = LinkerProbe.Node<LinkerTarget>(nameof(LinkerTarget.ReferencedAsset));
        EditorSceneManager.SaveScene(scene);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Update();
        var xml = new System.Xml.XmlDocument(); xml.Load(UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml");
        if (xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.LinkerTarget']/property[@name='ReferencedAsset']") is null) throw new Exception("The updated scene's declaration was not collected");
        Debug.Log("S5_CONTENT_UPDATE_CHANGED_MEMBER_PASS");
    }
    public static void Update() {
        var state = ContentUpdateScript.GetContentStateDataPath(false);
        var result = ContentUpdateScript.BuildContentUpdate(AddressableAssetSettingsDefaultObject.Settings, state);
        if (result is null || !string.IsNullOrEmpty(result.Error)) throw new BuildFailedException(result?.Error ?? "Addressables content update returned no result");
        Debug.Log("S5_CONTENT_UPDATE_PASS state=" + state);
    }
    public static void AfterPlayer() {
        S4ContentBuild.Clean(); S4ContentBuild.Player();
        Environment.SetEnvironmentVariable("S4_CONTENT_NESTED", "1");
        S4ContentBuild.Content();
        Debug.Log("S5_AFTER_PLAYER_PASS");
    }
}