using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.Compilation;

public static class FCompile {
    public static void Run() {
        var target = EditorUserBuildSettings.activeBuildTarget;
        var editor = CompilationPipeline.GetAssemblies(AssembliesType.Editor);
        foreach (var name in new[] { "RiseOn.Transitions", "RiseOn.Transitions.Editor", "RiseOn.Serializables", "RiseOn.Serializables.Editor" }) {
            if (!editor.Any(assembly => assembly.name == name && File.Exists(assembly.outputPath))) throw new Exception("Missing active-target Editor assembly " + name);
        }
        var output = Path.Combine(Environment.GetEnvironmentVariable("S1_WORK_DIRECTORY") ?? Path.GetFullPath("Temp"), "compile-" + target);
        Directory.CreateDirectory(output);
        var player = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings { target = target, group = BuildPipeline.GetBuildTargetGroup(target), options = ScriptCompilationOptions.None }, output);
        if (!player.assemblies.Any(path => Path.GetFileNameWithoutExtension(path) is "RiseOn.Transitions")) throw new Exception("Runtime Player assembly missing for " + target);
        if (!player.assemblies.Any(path => Path.GetFileNameWithoutExtension(path) is "RiseOn.Serializables")) throw new Exception("Serializables Runtime Player assembly missing for " + target);
        var message = $"F_COMPILE_RESULT total=1 equal=1 intendedExtra=0 fail=0 active={target} editor=RiseOn.Transitions.Editor,RiseOn.Serializables.Editor runtime=RiseOn.Transitions,RiseOn.Serializables playerScripts={player.assemblies.Count}";
        File.WriteAllText(Path.Combine(output, "result.txt"), message);
        UnityEngine.Debug.Log(message);
    }
}