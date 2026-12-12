using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NUnit.Framework;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class MemberReadAuditTests {
        [Test] public void WriteProductionReaderInventory() {
            var loaded = AppDomain.CurrentDomain.GetAssemblies();
            var resolver = new DefaultAssemblyResolver();
            foreach (var assembly in loaded.Where(assembly => !assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location))) resolver.AddSearchDirectory(Path.GetDirectoryName(assembly.Location));
            var modules = loaded.Where(assembly => (assembly.GetName().Name.StartsWith("RiseOn.Transitions", StringComparison.Ordinal) || assembly.GetName().Name.StartsWith("RiseOn.Serializables", StringComparison.Ordinal)) && !assembly.GetName().Name.Contains("Tests") && !assembly.GetName().Name.Contains("TestFixtures"))
                .Select(assembly => AssemblyDefinition.ReadAssembly(assembly.Location, new ReaderParameters { AssemblyResolver = resolver })).ToArray();
            try {
                var types = modules.SelectMany(assembly => assembly.MainModule.GetTypes()).ToArray();
                var fields = types.SelectMany(type => type.Fields).ToArray();
                var methods = types.SelectMany(type => type.Methods).ToArray();
                var reads = new Dictionary<string, HashSet<string>>();
                var writes = new Dictionary<string, HashSet<string>>();
                foreach (var method in methods.Where(method => method.HasBody)) foreach (var instruction in method.Body.Instructions) {
                    if (instruction.Operand is FieldReference field) {
                        var definition = field.Resolve();
                        if (definition is null) continue;
                        var bookkeeping = instruction.OpCode.Code is Code.Ldfld or Code.Ldsfld
                            && instruction.Next?.OpCode.Code is Code.Ldc_I4_1
                            && instruction.Next?.Next?.OpCode.Code is Code.Add
                            && instruction.Next?.Next?.Next?.Operand is FieldReference stored && stored.FullName == field.FullName;
                        var map = instruction.OpCode.Code is Code.Stfld or Code.Stsfld || bookkeeping ? writes : reads;
                        Add(map, definition.FullName, method.FullName);
                    } else if (instruction.Operand is MethodReference called) {
                        var definition = called.Resolve();
                        if (definition is not null) Add(reads, definition.FullName, method.FullName);
                    }
                }
                var lines = new List<string> { "kind\tmember\tproductionReaders\tproductionWriters\tpublicApi\tserializedOrCallback" };
                foreach (var field in fields) lines.Add($"field\t{field.FullName}\t{Join(reads, field.FullName)}\t{Join(writes, field.FullName)}\t{field.IsPublic}\t{!field.IsStatic && !field.IsNotSerialized && (field.IsPublic || field.CustomAttributes.Any(attribute => attribute.AttributeType.Name is "SerializeField" or "SerializeReference"))}");
                foreach (var method in methods) lines.Add($"method\t{method.FullName}\t{Join(reads, method.FullName)}\t\t{method.IsPublic}\t{method.IsVirtual || method.IsConstructor || method.CustomAttributes.Count is > 0}");
                foreach (var property in types.SelectMany(type => type.Properties)) lines.Add($"property\t{property.FullName}\t{Join(reads, property.GetMethod?.FullName)}\t{Join(reads, property.SetMethod?.FullName)}\t{property.GetMethod?.IsPublic}\t{property.CustomAttributes.Count is > 0}");
                var folder = Environment.GetEnvironmentVariable("FIX5_AUDIT_DIRECTORY") ?? Path.GetFullPath("Temp");
                Directory.CreateDirectory(folder);
                File.WriteAllLines(Path.Combine(folder, "production-readers.tsv"), lines);
                Assert.That(modules.Length, Is.GreaterThanOrEqualTo(4));
                Assert.That(fields.Length, Is.GreaterThan(100));
                var unread = fields.Where(field => !field.IsPublic && !field.IsLiteral && !reads.ContainsKey(field.FullName)
                    && (field.IsStatic || field.IsNotSerialized || !field.CustomAttributes.Any(attribute => attribute.AttributeType.Name is "SerializeField" or "SerializeReference")))
                    .Select(field => field.FullName).ToArray();
                Assert.That(unread, Is.Empty, "Private fields require a production consumer. Incrementing bookkeeping is a write, not a consumer.");
            } finally {
                foreach (var module in modules) module.Dispose();
                resolver.Dispose();
            }

            static void Add(Dictionary<string, HashSet<string>> map, string key, string value) {
                if (!map.TryGetValue(key, out var values)) map.Add(key, values = new HashSet<string>());
                values.Add(value);
            }
            static string Join(Dictionary<string, HashSet<string>> map, string key) => key is not null && map.TryGetValue(key, out var values) ? string.Join(" | ", values.OrderBy(value => value, StringComparer.Ordinal)) : string.Empty;
        }
    }
}