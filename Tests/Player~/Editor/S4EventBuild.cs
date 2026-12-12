using System;
using System.IO;
using System.Linq;
using System.Xml;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class S4EventBuild {
    public static void Run() {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var schemas = settings.groups.Where(group => group).Select(group => group.GetSchema<BundledAssetGroupSchema>()).Where(schema => schema).ToArray();
        var included = schemas.Select(schema => schema.IncludeInBuild).ToArray();
        try {
            foreach (var schema in schemas) schema.IncludeInBuild = false;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var host = new GameObject("Event hiding").AddComponent<S4FixtureHost>();
            host.Nodes = new object[] { LinkerProbe.Node<S4FixtureHost.Derived>(nameof(S4FixtureHost.Base.Value)), new TransitionBranch<S4FixtureHost.Derived, S4FixtureHost.Leaf>(nameof(S4FixtureHost.Base.Child)) };
            EditorSceneManager.SaveScene(scene, "Assets/S4Events.unity");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.High);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/S4Events.unity" }, target = BuildTarget.StandaloneWindows64, locationPathName = "Build/S4Events/Events.exe", options = BuildOptions.None });
            if (report.summary.result is not BuildResult.Succeeded) throw new BuildFailedException("Event build " + report.summary.result);
            var xml = new XmlDocument(); xml.Load("Library/RiseOn.Transitions/link.xml");
            var type = xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.S4FixtureHost/Derived']");
            if (Environment.GetEnvironmentVariable("S4_EVENT_MUTANT") is not "1" && (type?.Attributes["preserve"]?.Value is not "nothing" || type.SelectNodes("event").Count is not 2)) throw new InvalidOperationException("Event fixture must use narrow event roots, without the conservative content fallback");
            File.Copy("Library/RiseOn.Transitions/link.xml", "D:/Temp/transitions-1.1/logs/f-event-" + (Environment.GetEnvironmentVariable("S4_EVENT_MUTANT") is "1" ? "mutant" : "narrow") + ".xml", true);
            Debug.Log("S4_EVENT_BUILD_PASS narrow=true");
        } finally {
            for (var i = 0; i < schemas.Length; i++) schemas[i].IncludeInBuild = included[i];
            AssetDatabase.SaveAssets();
        }
    }
}