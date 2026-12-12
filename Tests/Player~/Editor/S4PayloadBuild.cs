using System;
using System.Collections.Generic;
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

public static class S4PayloadBuild {
    public static void Run() {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var schemas = settings is null ? Array.Empty<BundledAssetGroupSchema>() : settings.groups.Where(group => group).Select(group => group.GetSchema<BundledAssetGroupSchema>()).Where(schema => schema).ToArray();
        var included = schemas.Select(schema => schema.IncludeInBuild).ToArray();
        try {
            foreach (var schema in schemas) schema.IncludeInBuild = false;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(candidate => candidate.GetName().Name is "Reviewer.Dot[Payload]");
            foreach (var kind in new[] { "nested", "list", "array", "generic" }) {
                var host = new GameObject("S4 isolated payload " + kind).AddComponent<S4FixtureHost>();
                var leaf = LinkerProbe.Node<IReviewerPayload>(nameof(IReviewerPayload.Value));
                if (kind is "nested" or "generic") {
                    var type = kind is "nested" ? assembly.GetType("ReviewerBracket.NestedPayload") : AppDomain.CurrentDomain.GetAssemblies().Single(candidate => candidate.GetName().Name is "Reviewer.GenericPayload").GetType("ReviewerGeneric.GenericPayload`1").MakeGenericType(typeof(int));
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
            EditorSceneManager.SaveScene(scene, "Assets/S4Payloads.unity");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.High);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/S4Payloads.unity" }, target = BuildTarget.StandaloneWindows64, locationPathName = "Build/S4Payloads/Payloads.exe", options = BuildOptions.CleanBuildCache });
            if (report.summary.result is not BuildResult.Succeeded) throw new BuildFailedException("Payload build " + report.summary.result);
            var xml = new XmlDocument(); xml.Load("Library/RiseOn.Transitions/link.xml");
            if (xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.S4FixtureHost' and @preserve='nothing']") is null) throw new InvalidOperationException("Payload fixture used conservative full preservation");
            if (Environment.GetEnvironmentVariable("S4_PAYLOAD_MUTANT") is not "1") {
                foreach (var name in new[] { "NestedPayload", "NestedLeaf", "ListPayload", "ArrayPayload", "GenericLeaf" }) {
                    if (xml.SelectSingleNode("/linker/assembly[@fullname='Reviewer.Dot[Payload]']/type[@fullname='ReviewerBracket." + name + "' and @preserve='all']") is null) throw new InvalidOperationException("Missing payload descriptor: " + name);
                }
            }
            if (Environment.GetEnvironmentVariable("S4_PAYLOAD_XML") is { } evidence) File.Copy("Library/RiseOn.Transitions/link.xml", evidence, true);
            Debug.Log("S4_PAYLOAD_BUILD_PASS narrow=true");
        } finally {
            for (var i = 0; i < schemas.Length; i++) schemas[i].IncludeInBuild = included[i];
            AssetDatabase.SaveAssets();
        }
    }
}