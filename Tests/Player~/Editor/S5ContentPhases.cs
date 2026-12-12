using System;
using System.IO;
using System.Xml;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.Build;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Tasks;
using UnityEditor.Build.Pipeline.Utilities;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad, BuildCallbackVersion(1)] public sealed class S5ContentPhases : IProcessSceneWithReport {
    private static bool active;
    private static bool writing;
    public int callbackOrder => int.MaxValue;
    static S5ContentPhases() {
        var scripts = ContentPipeline.BuildCallbacks.PostScriptsCallbacks;
        ContentPipeline.BuildCallbacks.PostScriptsCallbacks = (parameters, results) => {
            var result = scripts?.Invoke(parameters, results) ?? ReturnCode.Success;
            writing = false;
            return result;
        };
        var dependency = ContentPipeline.BuildCallbacks.PostDependencyCallback;
        ContentPipeline.BuildCallbacks.PostDependencyCallback = (parameters, data) => {
            var result = dependency?.Invoke(parameters, data) ?? ReturnCode.Success;
            writing = true;
            return result;
        };
    }
    public void OnProcessScene(Scene scene, BuildReport report) {
        if (!active || report is not null || scene.path is not "Assets/S4Content.unity") return;
        var host = new GameObject("S5 phase-specific node").AddComponent<LinkerSceneHost>();
        host.Node = LinkerProbe.Node<LinkerTarget>(writing ? nameof(LinkerTarget.Closed) : nameof(LinkerTarget.BuildOnly));
        Debug.Log("S5_PHASE_PROCESS writing=" + writing);
    }
    public static void Verify() {
        try {
            var descriptor = UnityEngine.AddressableAssets.Addressables.BuildPath + "/AddressablesLink/transitions.xml";
            active = true;
            S4ContentBuild.Purge(); S4ContentBuild.Content();
            var cold = File.ReadAllText(descriptor);
            AssertFinal(cold);
            var before = S4ContentBuild.Callbacks;
            S4ContentBuild.Content();
            if (S4ContentBuild.Callbacks != before || File.ReadAllText(descriptor) != cold) throw new Exception("Phase probe warm cache differs");
            // Remove only the public CalculateSceneDependencyData cache entry. Its writing entry remains.
            using (var cache = new BuildCache()) {
                var version = new CalculateSceneDependencyData().Version;
                if (AddressableAssetSettingsDefaultObject.Settings.NonRecursiveBuilding) version = -version;
                var path = Path.GetFullPath(cache.GetCachedInfoFile(cache.GetCacheEntry(new GUID(AssetDatabase.AssetPathToGUID("Assets/S4Content.unity")), version)));
                if (!path.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) throw new Exception("Public SBP dependency cache entry unavailable: " + path);
                File.Delete(path);
            }
            before = S4ContentBuild.Callbacks; S4ContentBuild.Content();
            var partial = S4ContentBuild.Callbacks - before;
            AssertFinal(File.ReadAllText(descriptor));
            if (partial is not 1 || File.ReadAllText(descriptor) != cold) throw new Exception("Partial SBP cache must retain the writing snapshot; callbacks=" + partial);
            Debug.Log("S5_CONTENT_PHASES_PASS cold=2 warm=0 dependency_only=1 final_only=Closed");
        } finally {
            active = false;
            S4ContentBuild.Purge();
        }

        static void AssertFinal(string text) {
            var xml = new XmlDocument(); xml.LoadXml(text);
            var target = xml.SelectSingleNode("/linker/assembly/type[@fullname='RiseOn.Transitions.TestFixtures.LinkerTarget']");
            if (target.SelectSingleNode("property[@name='Closed']") is null || target.SelectSingleNode("property[@name='BuildOnly']") is not null) throw new Exception("The dependency pass replaced the final writing snapshot");
        }
    }
}