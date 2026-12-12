using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using Mono.Cecil;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;

namespace RiseOn.Transitions.Editor {
    /// <summary>Keeps marked Player declarations and members reached by Unity-deserialized transitions.</summary>
    internal sealed class TransitionLinkerProcessor : IUnityLinkerProcessor {
        public int callbackOrder => 0;

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data) {
            LinkerAssets.ReadProcessedScenes(report);
            var inputs = PlayerInputs(report);
            var path = Path.GetFullPath("Library/RiseOn.Transitions/link.xml");
            return FileUtils.WriteLinkerInput(path, BuildLinkXml(inputs, LinkerAssets.ReadMembers(LinkerAssets.Inputs(report), true)));

            static IEnumerable<string> PlayerInputs(BuildReport report) {
                return report.GetFiles().Where(file => file.role is "ManagedLibrary" or "DependentManagedLibrary" or "ManagedEngineAPI").Select(file => file.path).Distinct(StringComparer.OrdinalIgnoreCase);
            }
        }

        internal static bool HasAssemblySelector(string name) {
            return name is not "*" && !name.Contains(',') && name.Trim() == name && name.All(XmlConvert.IsXmlChar);
        }

        internal static string BuildLinkXml(IEnumerable<string> inputs, IEnumerable<MemberInfo> members, bool scanMarked = true, ISet<Type> payloads = null, bool warn = true) {
            payloads ??= LinkerAssets.payloadTypes;
            var kept = new HashSet<(string Assembly, string Type, string Name, string Kind)>();
            Dictionary<string, string> selectors;
            selectors = new Dictionary<string, string>(StringComparer.Ordinal);
            if (scanMarked) {
                using var metadata = new Metadata(inputs);
                selectors = metadata.selectors;
                foreach (var assembly in metadata.Assemblies) {
                    foreach (var type in assembly.MainModule.GetTypes()) {
                        foreach (var field in type.Fields.Where(IsMarked)) {
                            Keep(kept, type.Module.Assembly.Name.Name, MetadataName(type), field.Name, "field");
                            AddMetadataType(kept, field.FieldType);
                        }
                        foreach (var property in type.Properties.Where(IsMarked)) {
                            Keep(kept, type.Module.Assembly.Name.Name, MetadataName(type), property.Name, "property");
                            AddMetadataType(kept, property.PropertyType);
                        }
                    }
                }
            }
            foreach (var member in members) {
                if (member is TypeInfo concrete) {
                    if (warn && payloads.Contains(concrete)) LinkerAssets.WarnPayload(concrete);
                    // Workaround for Unity stripping live SerializeReference payloads in bracket-named assemblies.
                    // Preserve their data and default constructor; Unity issue ID pending submission.
                    kept.Add((concrete.Assembly.GetName().Name, TypeName(concrete), null, payloads.Contains(concrete) ? "all" : null));
                    AddLiveType(kept, concrete);
                    continue;
                }
                var declaring = member.DeclaringType;
                Keep(kept, declaring.Assembly.GetName().Name, TypeName(declaring), member.Name, member is FieldInfo ? "field" : member is EventInfo ? "event" : member is MethodBase ? "method" : "property");
                if (member is FieldInfo or PropertyInfo) AddLiveType(kept, member.ValueType());
            }
            var text = new StringBuilder();
            using (var xml = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = true, NewLineChars = "\r\n", NewLineHandling = NewLineHandling.Entitize })) {
                xml.WriteStartElement("linker");
                xml.WriteStartElement("assembly");
                xml.WriteAttributeString("fullname", "mscorlib");
                xml.WriteStartElement("type");
                xml.WriteAttributeString("fullname", "System.Type");
                xml.WriteStartElement("method");
                xml.WriteAttributeString("name", "GetType");
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteEndElement();
                foreach (var assembly in kept.GroupBy(member => member.Assembly).OrderBy(group => group.Key, StringComparer.Ordinal)) {
                    var selector = selectors.TryGetValue(assembly.Key, out var filename) ? filename : assembly.Key;
                    if (!HasAssemblySelector(selector)) {
                        if (warn) foreach (var member in assembly.Where(member => member.Name is not null)) LinkerAssets.WarnAssembly(member.Assembly, member.Name);
                        continue;
                    }
                    xml.WriteStartElement("assembly");
                    xml.WriteAttributeString("fullname", selector);
                    xml.WriteAttributeString("ignoreIfMissing", "1");
                    foreach (var type in assembly.GroupBy(member => member.Type).OrderBy(group => group.Key, StringComparer.Ordinal)) {
                        xml.WriteStartElement("type");
                        xml.WriteAttributeString("fullname", type.Key);
                        var wholeType = type.Any(member => member.Name is null && member.Kind is "all" || member.Name is not null && !member.Name.All(XmlConvert.IsXmlChar));
                        xml.WriteAttributeString("preserve", wholeType ? "all" : "nothing");
                        foreach (var member in type.Where(member => !wholeType && member.Name is not null).OrderBy(member => member.Name, StringComparer.Ordinal).ThenBy(member => member.Kind, StringComparer.Ordinal)) {
                            xml.WriteStartElement(member.Kind);
                            xml.WriteAttributeString("name", member.Name);
                            xml.WriteEndElement();
                        }
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
            return text.ToString();

            static void Keep(HashSet<(string Assembly, string Type, string Name, string Kind)> kept, string assembly, string type, string name, string kind) {
                kept.Add((assembly, type, null, null));
                if (name is not null) kept.Add((assembly, type, name, kind));
            }

            static void AddMetadataType(HashSet<(string Assembly, string Type, string Name, string Kind)> kept, TypeReference type) {
                if (type is GenericParameter) return;
                if (type is GenericInstanceType generic) foreach (var argument in generic.GenericArguments) AddMetadataType(kept, argument);
                if (type is TypeSpecification specification) { AddMetadataType(kept, specification.ElementType); return; }
                var definition = type.Resolve() ?? throw new BuildFailedException($"RiseOn Transitions could not resolve marked value type '{type.FullName}'.");
                Keep(kept, definition.Module.Assembly.Name.Name, MetadataName(definition), null, null);
            }

            static void AddLiveType(HashSet<(string Assembly, string Type, string Name, string Kind)> kept, Type type) {
                if (type.IsGenericParameter) return;
                if (type.HasElementType) { AddLiveType(kept, type.GetElementType()); return; }
                Keep(kept, type.Assembly.GetName().Name, TypeName(type), null, null);
                if (type.IsGenericType) foreach (var argument in type.GetGenericArguments()) AddLiveType(kept, argument);
            }

            static bool IsMarked(Mono.Cecil.ICustomAttributeProvider member) {
                return member.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == typeof(TransitionMemberAttribute).FullName
                    && (attribute.AttributeType.Scope is AssemblyNameReference reference ? reference.Name : attribute.AttributeType.Module.Assembly.Name.Name) == typeof(TransitionMemberAttribute).Assembly.GetName().Name);
            }

            static string MetadataName(TypeDefinition type) {
                var pattern = false;
                for (var current = type; current is not null; current = current.DeclaringType) pattern |= current.Name.Contains('.') || current.Name.Contains('/') || current.Namespace.Contains('/');
                return Selector(type.FullName, pattern);
            }

            static string TypeName(Type type) {
                if (type.IsGenericType) type = type.GetGenericTypeDefinition();
                var pattern = false;
                for (var current = type; current is not null; current = current.DeclaringType) pattern |= current.Name.Contains('.') || current.Name.Contains('/') || (current.Namespace?.Contains('/') ?? false);
                return Selector(Name(type), pattern);

                static string Name(Type type) {
                    return type.IsNested ? Name(type.DeclaringType) + "/" + type.Name : string.IsNullOrEmpty(type.Namespace) ? type.Name : type.Namespace + "." + type.Name;
                }
            }

            static string Selector(string name, bool pattern) {
                if (!pattern && !name.Contains('*') && name.All(XmlConvert.IsXmlChar)) return name;
                // UnityLinker expands '*' to '(.*)'. Encode literal UTF-16 units and anchor both ends;
                // the final wildcard selects its pattern path but can only match empty text after \z.
                var text = new StringBuilder(@"\A");
                foreach (var character in name) text.Append(@"\u").Append(((int)character).ToString("X4"));
                return text.Append(@"\z*").ToString();
            }
        }

        private sealed class Metadata : IAssemblyResolver {
            private readonly Dictionary<string, AssemblyDefinition> assemblies = new(StringComparer.Ordinal);
            internal IEnumerable<AssemblyDefinition> Assemblies => assemblies.Values;
            internal readonly Dictionary<string, string> selectors = new(StringComparer.Ordinal);

            internal Metadata(IEnumerable<string> inputs) {
                try {
                    foreach (var path in inputs.Distinct(StringComparer.OrdinalIgnoreCase)) {
                        var assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = this, InMemory = true, ReadSymbols = false });
                        var selector = Path.GetFileNameWithoutExtension(path);
                        if (HasAssemblySelector(selector)) selectors.TryAdd(assembly.Name.Name, selector);
                        if (!assemblies.TryAdd(assembly.Name.Name, assembly)) assembly.Dispose();
                    }
                    if (assemblies.Count is 0) throw new BuildFailedException("RiseOn Transitions received no managed Player linker inputs.");
                } catch { Dispose(); throw; }
            }
            public AssemblyDefinition Resolve(AssemblyNameReference name) {
                return assemblies.TryGetValue(name.Name, out var assembly) ? assembly : throw new AssemblyResolutionException(name);
            }
            public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) { return Resolve(name); }
            public void Dispose() { foreach (var assembly in assemblies.Values) assembly.Dispose(); }
        }
    }
}