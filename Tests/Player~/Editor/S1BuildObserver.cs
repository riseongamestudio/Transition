using System.IO;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using RiseOn.Transitions.TestFixtures;
[BuildCallbackVersion(3)]
public sealed class S1BuildObserver : IPostBuildPlayerScriptDLLs, IProcessSceneWithReport {
    public static int ProcessCount;
    public int callbackOrder => -100;
    public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report) {
        if (report is null || scene.path is not "Assets/S1LinkerFixtures/Closed.unity") return;
        ProcessCount++;
        var root = new UnityEngine.GameObject("Build-only transition");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        root.AddComponent<RiseOn.Transitions.TestFixtures.LinkerSceneHost>().Node = RiseOn.Transitions.TestFixtures.LinkerProbe.Node<RiseOn.Transitions.TestFixtures.LinkerTarget>("BuildOnly");
    }
    public void OnPostBuildPlayerScriptDLLs(BuildReport report) {
        File.WriteAllLines(@"D:\Temp\transitions-1.1\logs\f-staged-inputs.tsv", report.GetFiles().Where(file => file.role.Contains("Managed")).Select(file => file.role + "\t" + file.path));
    }
}

// A second report processor at the collector order must never lose its final node.
public sealed class S3SameOrderObserver : IProcessSceneWithReport {
    public int callbackOrder => int.MaxValue;
    public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report) {
        if (report is null || scene.path is not "Assets/S1LinkerFixtures/Closed.unity") return;
        var root = new GameObject("Same-order transition");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        root.AddComponent<LinkerSceneHost>().Node = LinkerProbe.Node<LinkerTarget>("Unused");
    }

}

// Unity merges the legacy interface after every report interface at equal order.
#pragma warning disable CS0618
public sealed class S3AfterInterfaces : IProcessScene {
    public int callbackOrder => int.MaxValue;
    public void OnProcessScene(UnityEngine.SceneManagement.Scene scene) {
        if (!UnityEditor.BuildPipeline.isBuildingPlayer) return;
        if (scene.path is not "Assets/S1LinkerFixtures/Closed.unity") return;
        var host = Object.FindObjectsByType<LinkerSceneHost>(FindObjectsSortMode.None).First(item => item.name is "Same-order transition");
        host.Node = LinkerProbe.Node<LinkerTarget>("SameOrder");
    }
}
#pragma warning restore CS0618