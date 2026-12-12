using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;

namespace RiseOn.Transitions.Editor {
    /// <summary>Writes persistent build records atomically and owns temporary linker inputs until the build ends.</summary>
    [InitializeOnLoad]
    internal sealed class FileUtils : IPreprocessBuildWithContext, IPostprocessBuildWithContext {
        internal static string TemporaryDirectory => Path.GetFullPath("Temp/RiseOn.Transitions/LinkerInputs");
        public int callbackOrder => int.MinValue;

        static FileUtils() {
            EditorApplication.quitting += Cleanup;
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
            EditorApplication.update += () => { if (!BuildPipeline.isBuildingPlayer) Cleanup(); };
        }

        // Context callbacks run on success, failure, and cancellation, before BuildPlayer returns.
        public void OnPreprocessBuild(BuildCallbackContext context) => Cleanup();
        public void OnPostprocessBuild(BuildCallbackContext context) => Cleanup();

        internal static void Cleanup() {
            if (!Directory.Exists(TemporaryDirectory)) return;
            foreach (var directory in Directory.GetDirectories(TemporaryDirectory)) {
                try {
                    File.Delete(Path.Combine(directory, "link.xml.tmp"));
                    File.Delete(Path.Combine(directory, "link.xml"));
                    Directory.Delete(directory);
                } catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            try { Directory.Delete(TemporaryDirectory); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static string WriteLinkerInput(string path, string text) {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                WriteAtomic(path, text);
                return path;
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                var fallback = Path.Combine(TemporaryDirectory, Guid.NewGuid().ToString("N"), "link.xml");
                try {
                    Directory.CreateDirectory(Path.GetDirectoryName(fallback));
                    WriteAtomic(fallback, text);
                    return fallback;
                } catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) {
                    throw new BuildFailedException($"RiseOn Transitions cannot write linker input to '{path}' or '{fallback}': {failure.Message}");
                }
            }
        }

        internal static void WriteAtomic(string path, string text) {
            var temporary = path + ".tmp";
            try {
                File.WriteAllText(temporary, text);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            } finally {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}