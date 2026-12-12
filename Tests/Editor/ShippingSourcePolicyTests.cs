using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class ShippingSourcePolicyTests {
        [Test]
        public void EveryShippedSourceUsesTypedPublicOrExplicitGameFeatureAccess() {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(RiseOn.Transitions.Transition).Assembly);
            Assert.That(package, Is.Not.Null);
            var root = Environment.GetEnvironmentVariable("RISEON_SOURCE_AUDIT_TRANSITIONS") ?? package.resolvedPath;
            foreach (var part in new[] { "Runtime", "Editor" }) {
                var installed = Path.Combine(package.resolvedPath, part);
                var checkout = Path.Combine(root, part);
                var installedFiles = Directory.GetFiles(installed, "*.cs", SearchOption.AllDirectories).Select(path => path.Substring(installed.Length)).OrderBy(path => path, StringComparer.Ordinal).ToArray();
                var checkoutFiles = Directory.GetFiles(checkout, "*.cs", SearchOption.AllDirectories).Select(path => path.Substring(checkout.Length)).OrderBy(path => path, StringComparer.Ordinal).ToArray();
                Assert.That(checkoutFiles, Is.EqualTo(installedFiles), "Audited production files must match the installed package.");
                foreach (var path in installedFiles) Assert.That(File.ReadAllBytes(checkout + path), Is.EqualTo(File.ReadAllBytes(installed + path)), path);
            }
            var directory = Path.GetFullPath(Path.Combine("Library", "ShippingSourceAudit", package.name, Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(directory);
            var source = Path.Combine(package.resolvedPath, "Tests", "Editor", "SourceAudit~", "SourceAudit.cs");
            Assert.That(File.Exists(source), Is.True, "Install the whole package, including shipped tool sources.");
            var data = Path.Combine(EditorApplication.applicationContentsPath, "NetCoreRuntime");
            var dotnet = Path.Combine(data, "dotnet.exe");
            var framework = Directory.GetDirectories(Path.Combine(data, "shared", "Microsoft.NETCore.App")).OrderBy(value => value, StringComparer.Ordinal).Last();
            var roslyn = Path.Combine(EditorApplication.applicationContentsPath, "DotNetSdkRoslyn");
            var references = Directory.GetFiles(framework, "*.dll").Where(path =>
                Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal) && !Path.GetFileName(path).Contains(".Native")
                || Path.GetFileName(path) is "mscorlib.dll" or "netstandard.dll" or "Microsoft.CSharp.dll")
                .Concat(new[] { Path.Combine(roslyn, "Microsoft.CodeAnalysis.dll"), Path.Combine(roslyn, "Microsoft.CodeAnalysis.CSharp.dll") }).ToArray();
            var program = Path.Combine(directory, "SourceAudit.dll");
            var response = Path.Combine(directory, "compile.rsp");
            File.WriteAllLines(response, new[] { "-nologo", "-target:exe", "-langversion:preview", "-out:" + Quote(program), Quote(source) }.Concat(references.Select(path => "-r:" + Quote(path))));
            Assert.That(Execute(dotnet, Quote(Path.Combine(roslyn, "csc.dll")) + " @" + Quote(response), directory), Is.EqualTo(0), "The Roslyn auditor must compile.");
            foreach (var name in new[] { "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll" }) File.Copy(Path.Combine(roslyn, name), Path.Combine(directory, name), true);
            File.Copy(Path.Combine(roslyn, "csc.runtimeconfig.json"), Path.Combine(directory, "SourceAudit.runtimeconfig.json"), true);
            var output = Path.Combine(directory, "violations.json");
            var metadata = AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location)).Select(assembly => Path.GetDirectoryName(assembly.Location))
                .Concat(UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Editor).SelectMany(assembly => assembly.compiledAssemblyReferences).Select(Path.GetDirectoryName))
                .Where(Directory.Exists).Select(Path.GetFullPath).Distinct().ToArray();
            // Compile the probes together, separately from the shipping compilation.
            // Their independent paths let the test check each policy rule.
            var probes = new[] {
                "using System; class Probe { void Run() { typeof(string).GetField(\"missing\"); } }",
                "using System; using System.Reflection; class Probe { void Run() { var flags = BindingFlags.NonPublic | BindingFlags.Instance; typeof(string).GetField(nameof(string.Empty), flags); } }",
                "using UnityEditor; class Probe { void Run(SerializedObject value) { value.FindProperty(\"field\"); } }",
                "using UnityEditor; class Probe { void Run(SerializedObject value) { var path = \"field\"; value.FindProperty(path); } }",
                "using UnityEditor; class Probe { void Run(SerializedObject value) { foreach(var path in new[] { \"field\" }) value.FindProperty(path); } }",
                "using System; class Probe { void Run(object value) { if(value.GetType().Name.StartsWith(\"PrivateDrawer\")) {} } }",
                "using System; using System.Reflection; class Probe { void Run(Type value) { value.GetRuntimeFields(); } }",
                "using System; class Probe { void Run(Type value, bool hidden) { value.GetProperty(nameof(string.Length)).GetGetMethod(hidden); } }",
                "using System; class Probe { void Run(Type value) { if(value.Name == \"PrivateDrawer\") {} } }",
                "#if !UNITY_EDITOR\nusing System; class Probe { void Run() { typeof(string).GetField(\"missing\"); } }\n#endif",
                "using UnityEditor; class Probe { public int field; void Use(SerializedObject value) { value.FindProperty(\n#if UNITY_EDITOR\n nameof(field)\n#else\n \"field\"\n#endif\n ); } }",
                "using UnityEditor; class Probe { static string Path() => \"field\"; void Use(SerializedObject value) { value.FindProperty(Path()); } }",
                "using UnityEditor; class Probe { static string Path() { return Other(); } static string Other() => \"field\"; void Use(SerializedObject value) { value.FindProperty(Path()); } }",
                "using System; using System.Reflection; using UnityEditor; class Probe { void Use() { Func<string, BindingFlags, FieldInfo> get = typeof(GenericMenu).GetField; get(nameof(string.Empty), BindingFlags.Instance | BindingFlags.NonPublic); } }",
                "using System; using System.Reflection; using UnityEditor; class Probe { static Func<string, BindingFlags, FieldInfo> Getter() => typeof(GenericMenu).GetField; void Use() { var get = Getter(); get.Invoke(nameof(string.Empty), BindingFlags.Instance | BindingFlags.NonPublic); } }"
            };
            var probeRoot = Path.Combine(directory, "probes");
            var probeDirectory = Path.Combine(probeRoot, "tools", "fixtures~", "Player~", "Samples~");
            Directory.CreateDirectory(probeDirectory);
            for (var index = 0; index < probes.Length; index++) {
                var name = "Probe" + index;
                File.WriteAllText(Path.Combine(probeDirectory, name + ".cs"), probes[index].Replace("class Probe", "class " + name));
            }
            var runtimeDirectory = Path.Combine(probeRoot, "Runtime");
            Directory.CreateDirectory(runtimeDirectory);
            const string InternalProbe = "PrivateOrigin.cs";
            const string PublicProbe = "PublicControl.cs";
            File.WriteAllText(Path.Combine(runtimeDirectory, InternalProbe), "using System; namespace ProbePack { internal class Hidden { public void Run() {} } class Probe { void Run() { typeof(Hidden).GetMethod(nameof(Hidden.Run)); } } }");
            File.WriteAllText(Path.Combine(probeDirectory, PublicProbe), "using System; using UnityEditor; class PublicProbe { public int field; void Run(SerializedObject value) { typeof(string).GetField(nameof(string.Empty)); value.FindProperty(nameof(field)); } }");

            var controls = new[] { "ConditionalControl.cs", "HelperControl.cs", "DelegateControl.cs" };
            File.WriteAllText(Path.Combine(probeDirectory, controls[0]), "using UnityEditor; class ConditionalControl { public int first, second; void Use(SerializedObject value) { value.FindProperty(\n#if UNITY_EDITOR\n nameof(first)\n#else\n nameof(second)\n#endif\n ); } }");
            File.WriteAllText(Path.Combine(probeDirectory, controls[1]), "using UnityEditor; class HelperControl { public int field; static string Path() => nameof(field); void Use(SerializedObject value) { value.FindProperty(Path()); } }");
            File.WriteAllText(Path.Combine(probeDirectory, controls[2]), "using System; using System.Reflection; class DelegateControl { void Use() { Func<string, BindingFlags, FieldInfo> get = typeof(string).GetField; get(nameof(string.Empty), BindingFlags.Static | BindingFlags.Public); } }");
            var linkerProbe = Path.Combine(probeRoot, "Editor", "Linker");
            Directory.CreateDirectory(linkerProbe);
            File.WriteAllText(Path.Combine(linkerProbe, "LinkerSceneCache.cs"),
                "using System.Reflection; using UnityEditor; class LinkerSceneCache { void Resolve() { var type = typeof(GenericMenu); const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic; type.GetMembers(Flags); } }");

            // Exercise exactly the same Git and export-ignore inventory as the sandbox builder.
            Assert.That(Execute("git", "init -q", probeRoot), Is.EqualTo(0));
            File.WriteAllText(Path.Combine(probeRoot, ".gitignore"), "IgnoredProbe.cs\n");
            File.WriteAllText(Path.Combine(probeRoot, ".gitattributes"), "ExportIgnoredProbe.cs export-ignore\n");
            var forbidden = "using System; class IgnoredProbe { void Run() { typeof(string).GetField(\"missing\"); } }";
            File.WriteAllText(Path.Combine(probeRoot, "IgnoredProbe.cs"), forbidden);
            File.WriteAllText(Path.Combine(probeRoot, "ExportIgnoredProbe.cs"), forbidden.Replace("IgnoredProbe", "ExportIgnoredProbe"));

            var arguments = Quote(program) + " " + Quote(root) + " " + Quote(output) + " --probes " + Quote(probeRoot) + " " + string.Join(" ", metadata.Select(Quote));
            var code = Execute(dotnet, arguments, directory);
            Assert.That(File.Exists(output), Is.True, "The auditor must publish a fresh structured report, including on a policy violation.");
            if (code != 0) TestContext.WriteLine(File.ReadAllText(output));
            Assert.That(code, Is.EqualTo(0), "Shipped C# source policy violations are listed above, including tools and fixture folders.");

            var probeReport = JsonUtility.FromJson<ProbeReport>(File.ReadAllText(output + ".probes.json"));
            var violations = probeReport.hits.Select(hit => Path.GetFileName(hit.file)).ToArray();
            for (var index = 0; index < probes.Length; index++) {
                var name = "Probe" + index + ".cs";
                Assert.That(violations, Does.Contain(name), name + " must fail by a source violation.");
            }
            Assert.That(violations, Does.Not.Contain("IgnoredProbe.cs"), "Git-ignored files are not shipped.");
            Assert.That(violations, Does.Not.Contain("ExportIgnoredProbe.cs"), "Package export-ignore files are not shipped.");
            Assert.That(violations, Does.Contain(InternalProbe), "An internal production type needs a direct hook even if its method is public.");
            Assert.That(violations, Does.Not.Contain(PublicProbe), "Typed public access is the control.");
            foreach (var control in controls) Assert.That(violations, Does.Not.Contain(control), control + " uses only typed public access.");
            Assert.That(violations, Does.Contain("LinkerSceneCache.cs"), "The allowance for reading a game token is not an allowance for a UnityEditor receiver.");

            static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
            static int Execute(string file, string arguments, string directory) {
                const int LivenessDeadlineMilliseconds = 1200000;
                var start = new ProcessStartInfo(file, arguments) { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                start.EnvironmentVariables["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false";
                start.EnvironmentVariables["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
                using var process = Process.Start(start);
                var clock = Stopwatch.StartNew();
                var created = process.StartTime;
                TestContext.WriteLine("AUDIT_PROCESS pid=" + process.Id + " start=" + created.ToUniversalTime().ToString("O"));
                process.OutputDataReceived += (_, data) => { if (data.Data is not null) TestContext.WriteLine(data.Data); };
                process.ErrorDataReceived += (_, data) => { if (data.Data is not null) TestContext.WriteLine(data.Data); };
                process.BeginOutputReadLine(); process.BeginErrorReadLine();
                if (!process.WaitForExit(LivenessDeadlineMilliseconds)) {
                    if (process.StartTime == created) process.Kill();
                    Assert.Fail("Roslyn audit liveness deadline exceeded.");
                }
                process.WaitForExit();
                TestContext.WriteLine($"AUDIT_PROCESS_EXIT pid={process.Id} exit={process.ExitCode} elapsedMs={clock.ElapsedMilliseconds}");
                return process.ExitCode;
            }
        }

        [Serializable] private sealed class ProbeReport {
            public ProbeHit[] hits = Array.Empty<ProbeHit>();
        }

        [Serializable] private sealed class ProbeHit {
            public string file = string.Empty;
        }
    }
}