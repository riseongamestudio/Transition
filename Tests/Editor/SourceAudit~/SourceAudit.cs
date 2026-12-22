using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

internal static class SourceAudit {
    private static int Main(string[] args) {
        var roots = args.Length > 2 && args[2] == "--probes" ? new[] { args[0], args[3] } : new[] { args[0] };
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Concat(args.Skip(roots.Length == 2 ? 4 : 2).SelectMany(directory => Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly)))
            .GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            // Use the same facade as Unity's script compiler. Managed/UnityEditor.dll
            // also defines the modular editor types, causing ambiguous receiver symbols.
            .Select(group => group.Key is "UnityEditor.dll" or "UnityEngine.dll"
                ? group.OrderByDescending(path => Path.GetFileName(Path.GetDirectoryName(path)) is "UnityEngine").First() : group.First())
            .Select(path => { try { return MetadataReference.CreateFromFile(path); } catch (BadImageFormatException) { return null; } }).Where(value => value is not null).ToArray();
        var code = Audit(Path.GetFullPath(roots[0]), args[1], references);
        if (roots.Length == 2) Audit(Path.GetFullPath(roots[1]), args[1] + ".probes.json", references);
        return code;

        static int Audit(string root, string output, MetadataReference[] references) {
            var clock = Stopwatch.StartNew();
            var paths = Files(root);
            var options = new CSharpParseOptions(LanguageVersion.Preview);
            var sources = paths.Select(File.ReadAllText).ToArray();
            var baseline = paths.Select((path, index) => CSharpSyntaxTree.ParseText(sources[index], options, path)).ToArray();
            // Only symbols read by shipped C# can change its syntax. Cover both states of
            // every such symbol, including asmdef constraints/version defines and host
            // defines. Configurations with identical active branches share one compilation.
            var conditional = baseline.Select(tree => tree.GetRoot().DescendantTrivia(descendIntoTrivia: true)
                .Select(trivia => trivia.GetStructure()).OfType<ConditionalDirectiveTriviaSyntax>().ToArray()).ToArray();
            var symbols = conditional.SelectMany(directives => directives).SelectMany(directive => directive.Condition.DescendantNodesAndSelf()
                .OfType<IdentifierNameSyntax>()).Select(identifier => identifier.Identifier.ValueText).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            var profiles = new HashSet<string>(StringComparer.Ordinal);
            var hits = new Dictionary<(string File, int Start, string Reason), object>();
            var accesses = new Dictionary<(string File, int Start), object>();
            var parseTime = clock.ElapsedMilliseconds;
            long flowTime = 0;
            foreach (var profile in Profiles(symbols, 0, new List<string>())) {
                var profileOptions = options.WithPreprocessorSymbols(profile);
                var trees = baseline.Select((tree, index) => conditional[index].Length is 0 ? tree
                    : CSharpSyntaxTree.ParseText(sources[index], profileOptions, paths[index])).ToArray();
                var route = string.Concat(trees.Where((_, index) => conditional[index].Length is not 0)
                    .SelectMany(tree => tree.GetRoot().DescendantTrivia(descendIntoTrivia: true).Select(trivia => trivia.GetStructure()).OfType<ConditionalDirectiveTriviaSyntax>())
                    .Select(directive => directive.BranchTaken ? "1" : "0"));
                if (profiles.Add(route)) Analyze(trees, profile);
            }

            File.WriteAllText(output, JsonSerializer.Serialize(new { root, files = paths.Length, paths = paths.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).ToArray(),
                conditionalSymbols = symbols, configurations = profiles.Count, accesses = accesses.Values, hits = hits.Values }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Source audit: {paths.Length} files, {profiles.Count} configurations, {hits.Count} violations. parseMs={parseTime} flowMs={flowTime} checksAndReportMs={clock.ElapsedMilliseconds - parseTime - flowTime}. {output}");
            return hits.Count == 0 ? 0 : 1;

            static IEnumerable<string[]> Profiles(string[] symbols, int at, List<string> defined) {
                if (at == symbols.Length) { yield return defined.ToArray(); yield break; }
                foreach (var profile in Profiles(symbols, at + 1, defined)) yield return profile;
                defined.Add(symbols[at]);
                foreach (var profile in Profiles(symbols, at + 1, defined)) yield return profile;
                defined.RemoveAt(defined.Count - 1);
            }

            void Analyze(SyntaxTree[] trees, string[] profile) {
            var beginFlow = clock.ElapsedMilliseconds;
            var compilation = CSharpCompilation.Create("ShippingSourceAudit", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var models = trees.ToDictionary(tree => tree, tree => compilation.GetSemanticModel(tree, true));
            var incoming = new Dictionary<ISymbol, List<ExpressionSyntax>>(SymbolEqualityComparer.Default);
            foreach (var sourceTree in trees) {
                var semantic = models[sourceTree];
                foreach (var assignment in sourceTree.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>()) {
                    var key = semantic.GetSymbolInfo(assignment.Left).Symbol;
                    if (key is not (ILocalSymbol or IFieldSymbol or IParameterSymbol or IPropertySymbol)) continue;
                    if (key is IParameterSymbol parameter && parameter.ContainingSymbol is IMethodSymbol method) key = parameter.OriginalDefinition;
                    if (!incoming.TryGetValue(key, out var values)) incoming.Add(key, values = new());
                    values.Add(assignment.Right);
                }
                foreach (var invocation in sourceTree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()) {
                    var target = semantic.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
                    if (target is null || target.DeclaringSyntaxReferences.Length is 0) continue;
                    for (var index = 0; index < invocation.ArgumentList.Arguments.Count; index++) {
                        var argument = invocation.ArgumentList.Arguments[index];
                        var parameter = argument.NameColon is null ? target.Parameters.ElementAtOrDefault(index) : target.Parameters.FirstOrDefault(value => value.Name == argument.NameColon.Name.Identifier.ValueText);
                        if (parameter is null) continue;
                        var key = parameter.OriginalDefinition;
                        if (!incoming.TryGetValue(key, out var values)) incoming.Add(key, values = new());
                        values.Add(argument.Expression);
                    }
                }
            }
            flowTime += clock.ElapsedMilliseconds - beginFlow;
            foreach (var tree in trees) {
                var model = models[tree];
                var file = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()) {
                    var info = model.GetSymbolInfo(call);
                    var invoked = (model.GetOperation(call) as IInvocationOperation)?.TargetMethod ?? info.Symbol as IMethodSymbol ?? info.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
                    var methods = invoked?.MethodKind is MethodKind.DelegateInvoke
                        ? DelegateTargets(call.Expression is MemberAccessExpressionSyntax group && group.Name.Identifier.ValueText is "Invoke" ? group.Expression : call.Expression,
                            model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming).Distinct(SymbolEqualityComparer.Default).OfType<IMethodSymbol>()
                        : new[] { invoked };
                    foreach (var method in methods) {
                    var name = method?.Name ?? (call.Expression switch {
                        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
                        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
                        SimpleNameSyntax identifier => identifier.Identifier.ValueText,
                        _ => null
                    });
                    var lookup = name is "GetMethod" or "GetMethods" or "GetField" or "GetFields" or "GetProperty" or "GetProperties" or "GetMember" or "GetMembers" or "GetNestedType" or "GetNestedTypes" or "GetConstructor" or "GetConstructors" or "GetGetMethod" or "GetSetMethod" or "GetAccessors" or "GetType" or "GetTypes" or "GetExportedTypes" or "InvokeMember" or "CreateInstance" or "CreateDelegate" or "GetRuntimeField" or "GetRuntimeFields" or "GetRuntimeMethod" or "GetRuntimeMethods" or "GetRuntimeProperty" or "GetRuntimeProperties" or "GetDeclaredField" or "GetDeclaredMethod" or "GetDeclaredProperty" or "GetInterfaceMap";
                    var propertyPath = name is "FindProperty" or "FindPropertyRelative" or "GetPropertyAtPath" or "GetPropertyAtUnityPath";
                    if (!lookup && !propertyPath && name is not ("StartsWith" or "Equals" or "Contains" or "Replace")) continue;
                    var type = method?.ContainingType.ToDisplayString() ?? "unresolved";
                    var reflection = type is "System.Delegate" or "System.Type" or "System.Reflection.Assembly" or "System.Reflection.Module" or "System.Activator" || type.StartsWith("System.Reflection.", StringComparison.Ordinal);
                    if (lookup && reflection && (call.ArgumentList.Arguments.Count > 0 || name is not "GetType")) accesses.TryAdd((file, call.SpanStart), new { file, line = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1, symbol = method?.ToDisplayString(), expression = call.ToString() });
                    if (lookup && reflection && call.Expression is MemberAccessExpressionSyntax { Expression: TypeOfExpressionSyntax own }) {
                        var target = model.GetTypeInfo(own.Type).Type;
                        if (target is INamedTypeSymbol { DeclaredAccessibility: not Accessibility.Public } named && named.DeclaringSyntaxReferences.Any(reference => {
                            var relative = Path.GetRelativePath(root, reference.SyntaxTree.FilePath).Replace('\\', '/');
                            return relative.StartsWith("Runtime/", StringComparison.Ordinal) || relative.StartsWith("Editor/", StringComparison.Ordinal);
                        })) Add("reflection on an internal production type; call its typed internal hook");
                    }
                    if (lookup && (reflection || method is null) && call.ArgumentList.Arguments.Count > 0) {
                        var nonPublic = call.ArgumentList.Arguments.Any(argument => HasNonPublic(argument.Expression, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default))) || call.ArgumentList.Arguments.Any(argument => {
                            var argumentType = model.GetTypeInfo(argument.Expression).Type;
                            var constant = model.GetConstantValue(argument.Expression);
                            return argumentType?.ToDisplayString() == "System.Reflection.BindingFlags" && constant.HasValue && (Convert.ToInt64(constant.Value) & 32) != 0
                                || name is "CreateInstance" or "GetGetMethod" or "GetSetMethod" or "GetAccessors" && argumentType?.SpecialType == SpecialType.System_Boolean && constant.HasValue && constant.Value is true;
                        });
                        var unprovenFlags = call.ArgumentList.Arguments.Any(argument => model.GetTypeInfo(argument.Expression).Type?.ToDisplayString() == "System.Reflection.BindingFlags" && !model.GetConstantValue(argument.Expression).HasValue);
                        nonPublic |= unprovenFlags || call.ArgumentList.Arguments.Any(argument => name is "CreateInstance" or "GetGetMethod" or "GetSetMethod" or "GetAccessors" && model.GetTypeInfo(argument.Expression).Type?.SpecialType == SpecialType.System_Boolean && (!model.GetConstantValue(argument.Expression).HasValue || model.GetConstantValue(argument.Expression).Value is not false)) || name is "GetRuntimeFields" or "GetRuntimeMethods" or "GetRuntimeProperties" or "GetDeclaredField" or "GetDeclaredMethod" or "GetDeclaredProperty" or "GetInterfaceMap";
                        var literal = call.ArgumentList.Arguments.Where((argument, index) => {
                            var parameter = argument.NameColon is null ? method?.Parameters.ElementAtOrDefault(index) : method?.Parameters.FirstOrDefault(value => value.Name == argument.NameColon.Name.Identifier.ValueText);
                            // String values in Activator constructor argument arrays are data, not
                            // reflection names. Resolve the actual overload before classifying them.
                            return parameter?.Type.SpecialType == SpecialType.System_String || method is null && model.GetTypeInfo(argument.Expression).Type?.SpecialType == SpecialType.System_String;
                        }).Any(argument => HasLiteral(argument.Expression, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming));
                        if ((nonPublic || literal) && !Allowed(file, model, call, method, nonPublic)) Add(nonPublic ? "non-public reflection" : "literal reflection member/type name");
                    }
                    if (name is "GetRuntimeFields" or "GetRuntimeMethods" or "GetRuntimeProperties" && reflection && call.ArgumentList.Arguments.Count is 0 && !Allowed(file, model, call, method, true)) Add("runtime member enumeration includes non-public members");
                    if (name is "GetTypes" or "GetExportedTypes" or "GetNestedTypes" && reflection && !Allowed(file, model, call, method, false)) Add("type scanning; use a direct type or an explicit product-feature exception");
                    if (name is "StartsWith" or "Equals" or "Contains" && call.ArgumentList.Arguments.Any(argument => HasLiteral(argument.Expression, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming))) {
                        var subject = call.Expression is MemberAccessExpressionSyntax member ? member.Expression : call.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault()?.Expression;
                        if (subject is not null && subject.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(access => access.Name.Identifier.ValueText is "Name" or "FullName" or "Namespace" && model.GetTypeInfo(access.Expression).Type?.ToDisplayString() is "System.Type" or "System.Reflection.TypeInfo"))
                            Add("string-based runtime type lookup");
                    }
                    if (propertyPath && call.ArgumentList.Arguments.Count > 0 && HasLiteral(call.ArgumentList.Arguments[0].Expression, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming)) Add("literal serialized/Inspector property path");
                    if (type == "RiseOn.Core.Editor.ReplaceTypeTool" && name == "Replace" && call.ArgumentList.Arguments.Count > 1 && HasLiteral(call.ArgumentList.Arguments[1].Expression, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming)) Add("literal Replace Type property path");

                    void Add(string reason) => Hit(call, reason, method?.ToDisplayString());
                    }
                }
                foreach (var comparison in tree.GetRoot().DescendantNodes().OfType<BinaryExpressionSyntax>().Where(value => value.IsKind(SyntaxKind.EqualsExpression) || value.IsKind(SyntaxKind.NotEqualsExpression))) {
                    var names = comparison.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(access => access.Expression is not TypeOfExpressionSyntax && access.Name.Identifier.ValueText is "Name" or "FullName" or "Namespace" && model.GetTypeInfo(access.Expression).Type?.ToDisplayString() is "System.Type" or "System.Reflection.TypeInfo");
                    // Public script-drop discovery matches game type names to script files;
                    // synthetic payload controls match generated fixture type identities.
                    var productNames = (file, Key(comparison)) is ("Editor/SerType/SerTypeCatalog.cs", "type.Name==fileName")
                        or ("Tests/Editor/S4LinkerTests.cs", "type.FullName==name");
                    if (!productNames && names.Any() && (HasLiteral(comparison.Left, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming) || HasLiteral(comparison.Right, model, new HashSet<ISymbol>(SymbolEqualityComparer.Default), incoming)))
                        Hit(comparison, "string-based runtime type lookup", null);
                }
                foreach (var access in tree.GetRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>()) {
                    if (access.Name.Identifier.ValueText is "DeclaredFields" or "DeclaredMethods" or "DeclaredProperties" or "DeclaredMembers" or "DeclaredNestedTypes"
                        && model.GetSymbolInfo(access).Symbol is IPropertySymbol property && property.ContainingType.ToDisplayString() == "System.Reflection.TypeInfo")
                        Hit(access, "TypeInfo declared-member enumeration includes non-public members", property.ToDisplayString());
                }

                void Hit(ExpressionSyntax expression, string reason, string symbol) =>
                    hits.TryAdd((file, expression.SpanStart, reason), new { file, line = expression.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                        reason, symbol, expression = expression.ToString(), defines = profile });
            }
            }
        }

        static string[] Files(string directory) {
            if (!Directory.Exists(Path.Combine(directory, ".git")) && !File.Exists(Path.Combine(directory, ".git")))
                return Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            var start = new System.Diagnostics.ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "-C", directory, "ls-files", "--cached", "--others", "--exclude-standard", "-z" }) start.ArgumentList.Add(argument);
            using var process = System.Diagnostics.Process.Start(start);
            var created = process.StartTime;
            Console.WriteLine("AUDIT_GIT_PROCESS pid=" + process.Id + " start=" + created.ToUniversalTime().ToString("O"));
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            const int LivenessDeadlineMilliseconds = 600000;
            if (!process.WaitForExit(LivenessDeadlineMilliseconds)) {
                if (process.StartTime == created) process.Kill();
                throw new TimeoutException("Repository inventory liveness deadline.");
            }
            if (process.ExitCode != 0) throw new InvalidOperationException("Cannot inventory shipping source: " + error.GetAwaiter().GetResult());
            var files = output.GetAwaiter().GetResult().Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal).ToArray();
            var paths = files.SelectMany(path => {
                var parts = path.Replace('\\', '/').Split('/');
                return Enumerable.Range(1, parts.Length).Select(length => string.Join("/", parts.Take(length)));
            }).Distinct(StringComparer.Ordinal).ToArray();
            var attributes = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "-C", directory, "check-attr", "-z", "--stdin", "export-ignore" }) attributes.ArgumentList.Add(argument);
            using var check = Process.Start(attributes);
            var result = check.StandardOutput.ReadToEndAsync();
            var errors = check.StandardError.ReadToEndAsync();
            check.StandardInput.Write(string.Join("\0", paths) + "\0"); check.StandardInput.Close();
            if (!check.WaitForExit(LivenessDeadlineMilliseconds)) { check.Kill(); throw new TimeoutException("Export attribute inventory liveness deadline."); }
            if (check.ExitCode is not 0) throw new InvalidOperationException(errors.GetAwaiter().GetResult());
            var fields = result.GetAwaiter().GetResult().Split('\0');
            var excluded = Enumerable.Range(0, (fields.Length - 1) / 3).Where(i => fields[i * 3 + 2] is "set").Select(i => fields[i * 3]).ToArray();
            return files.Where(path => !excluded.Any(skip => path == skip || path.StartsWith(skip + "/", StringComparison.Ordinal)))
                .Select(path => Path.Combine(directory, path)).Where(File.Exists).OrderBy(path => path, StringComparer.Ordinal).ToArray();
        }

        static IEnumerable<ExpressionSyntax> Values(ISymbol symbol, IReadOnlyDictionary<ISymbol, List<ExpressionSyntax>> incoming) {
            if (incoming.TryGetValue(symbol.OriginalDefinition, out var assigned))
                foreach (var input in assigned) yield return input;
            foreach (var declaration in symbol.DeclaringSyntaxReferences) {
                var syntax = declaration.GetSyntax();
                var origin = syntax switch {
                    VariableDeclaratorSyntax { Initializer: { } value } => value.Value,
                    ParameterSyntax { Default: { } value } => value.Value,
                    PropertyDeclarationSyntax { Initializer: { } value } => value.Value,
                    ForEachStatementSyntax loop => loop.Expression,
                    _ => null
                };
                if (origin is not null) yield return origin;
                if (symbol is IMethodSymbol or IPropertySymbol) {
                    foreach (var node in syntax.DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))) {
                        if (node is ReturnStatementSyntax { Expression: { } returned }) yield return returned;
                        else if (node is ArrowExpressionClauseSyntax arrow) yield return arrow.Expression;
                    }
                }
            }
        }

        static IEnumerable<IMethodSymbol> DelegateTargets(ExpressionSyntax expression, SemanticModel model, HashSet<ISymbol> visited,
            IReadOnlyDictionary<ISymbol, List<ExpressionSyntax>> incoming) {
            if (expression is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax) yield break;
            var operation = model.GetOperation(expression);
            if (operation is IDelegateCreationOperation creation) operation = creation.Target;
            if (operation is IMethodReferenceOperation method) { yield return method.Method; yield break; }
            if (expression is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax) {
                var symbol = model.GetSymbolInfo(expression).Symbol;
                if (symbol is IMethodSymbol external && expression is not InvocationExpressionSyntax) { yield return external; yield break; }
                if (symbol is not null && visited.Add(symbol.OriginalDefinition)) {
                    foreach (var value in Values(symbol, incoming))
                        foreach (var target in DelegateTargets(value, model.Compilation.GetSemanticModel(value.SyntaxTree, true), visited, incoming)) yield return target;
                }
            }
            foreach (var child in expression.ChildNodes().OfType<ExpressionSyntax>().Concat(expression is ObjectCreationExpressionSyntax { ArgumentList: { } arguments }
                ? arguments.Arguments.Select(argument => argument.Expression) : Enumerable.Empty<ExpressionSyntax>()))
                foreach (var target in DelegateTargets(child, model, visited, incoming)) yield return target;
        }

        static bool HasLiteral(ExpressionSyntax expression, SemanticModel model, HashSet<ISymbol> visited, IReadOnlyDictionary<ISymbol, List<ExpressionSyntax>> incoming) {
            if (expression is InvocationExpressionSyntax invocation && invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }) return false;
            if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)) return literal.Token.ValueText.Any(character => char.IsLetterOrDigit(character) || character == '_');
            if (expression is IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax) {
                var symbol = model.GetSymbolInfo(expression).Symbol;
                if (symbol is not null && visited.Add(symbol.OriginalDefinition)
                    && Values(symbol, incoming).Any(value => HasLiteral(value, model.Compilation.GetSemanticModel(value.SyntaxTree, true), visited, incoming))) return true;
            }
            return expression.ChildNodes().OfType<ExpressionSyntax>().Where(child => {
                var type = model.GetTypeInfo(child).Type;
                return type?.SpecialType == SpecialType.System_String || type is IArrayTypeSymbol array && array.ElementType.SpecialType == SpecialType.System_String || child is InitializerExpressionSyntax;
            }).Any(child => HasLiteral(child, model, visited, incoming));
        }

        static bool HasNonPublic(ExpressionSyntax expression, SemanticModel model, HashSet<ISymbol> visited) {
            var symbol = model.GetSymbolInfo(expression).Symbol;
            if (symbol?.ContainingType?.ToDisplayString() == "System.Reflection.BindingFlags" && symbol.Name == "NonPublic") return true;
            if (symbol is ILocalSymbol or IFieldSymbol && visited.Add(symbol)) foreach (var reference in symbol.DeclaringSyntaxReferences) {
                if (reference.GetSyntax() is VariableDeclaratorSyntax { Initializer: { } initializer }
                    && HasNonPublic(initializer.Value, model.Compilation.GetSemanticModel(initializer.SyntaxTree, true), visited)) return true;
            }
            return expression.ChildNodes().OfType<ExpressionSyntax>().Any(child => HasNonPublic(child, model, visited));
        }

        static string Key(SyntaxNode node) => string.Concat(node.DescendantTokens().Select(token => token.Text));

        static bool Allowed(string file, SemanticModel model, InvocationExpressionSyntax call, IMethodSymbol method, bool nonPublic) {
            if (call.Expression is not MemberAccessExpressionSyntax receiver || receiver.Name.Identifier.ValueText != method?.Name) return false;
            var site = Key(call);
            var owner = call.Ancestors().FirstOrDefault(node => node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax) switch {
                LocalFunctionStatementSyntax localFunction => localFunction.Identifier.ValueText,
                MethodDeclarationSyntax declaration => declaration.Identifier.ValueText,
                ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
                _ => null
            };
            var symbol = method.ContainingType.ToDisplayString() + "." + method.Name;
            // A journal resolves a member token on the recorded Player type. A direct
            // typeof or a different local origin (UnityEditor, Odin, Utils, etc.) cannot use it.
            if ((file, owner, symbol, site) is ("Editor/Linker/LinkerSceneCache.cs", "Resolve", "System.Type.GetMembers", "type.GetMembers(Flags)"))
                return model.GetSymbolInfo(receiver.Expression).Symbol is ILocalSymbol local && local.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax()
                    is VariableDeclaratorSyntax { Initializer.Value: { } origin } && Key(origin) == "entry.Type.Type";
            // These exact queries read opted-in game member declarations and resolve accessors on those declarations.
            if (file == "Runtime/Properties/Members/MemberAccess.cs" && symbol is "System.Type.GetMembers" or "System.Type.GetInterfaceMap"
                or "System.Reflection.PropertyInfo.GetGetMethod" or "System.Reflection.PropertyInfo.GetSetMethod" or "System.Reflection.PropertyInfo.GetAccessors")
                return (owner, site) is
                    ("IsSameMember", "pa.GetGetMethod(true)" or "pb.GetGetMethod(true)" or "pa.GetSetMethod(true)" or "pb.GetSetMethod(true)")
                    or ("Find", "candidate.GetMembers(MemberFlags)")
                    or ("List" or "Declarations", "declaring.GetMembers(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)")
                    or ("IsUnusableOverride", "property.GetGetMethod(true)" or "property.GetSetMethod(true)")
                    or ("Visibility" or "IsInstance", "((PropertyInfo)member).GetAccessors(true)")
                    or ("IsWritable", "property.GetGetMethod(marked)" or "property.GetSetMethod(marked)")
                    or ("IsReadable", "property.GetGetMethod(property.IsDefined(typeof(TransitionMemberAttribute),false))")
                    or ("FindWriter", "((PropertyInfo)property).GetSetMethod(true)" or "type.GetInterfaceMap(property.DeclaringType)")
                    or ("BindReadable", "((PropertyInfo)property).GetGetMethod(true)");
            if ((file, owner, symbol) is ("Runtime/Properties/Members/OpenAccess.cs", "OpenAccess", "System.Reflection.PropertyInfo.GetGetMethod" or "System.Reflection.PropertyInfo.GetSetMethod")
                or ("Runtime/Properties/Members/PropertyAccess.cs", "PropertyAccess", "System.Reflection.PropertyInfo.GetGetMethod" or "System.Reflection.PropertyInfo.GetSetMethod"))
                return site is "property.GetGetMethod(true)" or "property.GetSetMethod(true)";
            // Opt-in operation implementations, and the catalog of public game types.
            if (file == "Runtime/Operations/OperationRegistry.cs") return (symbol, site) is
                ("System.Reflection.Assembly.GetTypes", "assembly.GetTypes()") or ("System.Type.GetConstructor", "type.GetConstructor(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null)")
                or ("System.Activator.CreateInstance", "Activator.CreateInstance(type,true)");
            if ((file, symbol, site) is ("Editor/SerType/SerTypeCatalog.cs", "System.Reflection.Assembly.GetTypes", "assembly.GetTypes()")) return true;
            // Tests drive Unity, Odin and Core window internals that have no typed access.
            if ((file, owner, symbol, site) is
                ("Tests/Editor/SinglePickerPanel.cs", "Choices", "System.Type.GetMethod", "typeof(ChoiceSearchWindow).GetMethod(\"Prepare\",BindingFlags.Instance|BindingFlags.NonPublic)")
                or ("Tests/Editor/SinglePickerPanel.cs", "Get" or "Set", "System.Type.GetField", "typeof(SearchWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)")
                or ("Tests/Editor/SinglePickerPanel.cs", "Invoke", "System.Type.GetMethod", "type.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly)")
                or ("Tests/Editor/TransitionEquivalentCallbackTests.cs" or "Tests/Editor/TransitionPickerLifetimeTests.cs", "Queue", "System.Type.GetField", "type.GetField(\"delayedRepaintActions\",Instance|BindingFlags.DeclaredOnly)")
                or ("Tests/Editor/TransitionInputRegressionTests.cs", "Queue", "System.Type.GetField", "type.GetField(\"delayedRepaintActions\",PrivateInstance|BindingFlags.DeclaredOnly)")
                or ("Tests/Editor/TransitionResidualLifetimeTests.cs", "Queue", "System.Type.GetField", "t.GetField(\"delayedRepaintActions\",I|BindingFlags.DeclaredOnly)")
                or ("Tests/Editor/TransitionPickerLifetimeTests.cs", "OpenPreset", "System.Type.GetProperty", "typeof(GenericMenu).GetProperty(\"menuItems\",Instance)")
                or ("Tests/Editor/TransitionPickerLifetimeTests.cs", "OpenPreset", "System.Type.GetField", "value.GetType().GetField(\"content\",Instance)" or "item.GetType().GetField(\"func\",Instance)"))
                return true;
            if (nonPublic) return false;
            // Public members of generated game fixtures do not have C# identifiers or references.
            return (file, symbol, site) is
                ("Tests/Editor/MemberEscapeTests.cs", "System.Type.GetProperty", "type.GetProperty(literal)" or "type.GetProperty(decoded)" or
                    "type.GetProperty(\"Rate%Value\")" or "type.GetProperty(\"Rate%2EValue\")" or "type.GetProperty(\"Rate.Value\")" or "type.GetProperty(\"Contract.Value\")")
                or ("Tests/Editor/LinkerIntegrationTests.cs", "System.Reflection.Assembly.GetType", "assembly.GetType(\"ReviewerBracket.Payload\")")
                or ("Tests/Editor/S4LinkerTests.cs", "System.Reflection.Assembly.GetType", "assembly.GetType(\"ReviewerBracket.NestedPayload\")" or "assembly.GetType(\"ReviewerGeneric.GenericPayload`1\")")
                or ("Tests/Player~/Editor/S1OddFixtures.cs", "System.Reflection.Assembly.GetTypes", "loaded.GetTypes()" or "assembly.GetTypes()" or "wrappers.GetTypes()")
                or ("Tests/Player~/Editor/S4ContentBuild.cs", "System.Reflection.Assembly.GetType", "assemblies.Single(assembly=>assembly.GetName().Nameis\"Reviewer.GenericPayload\").GetType(\"ReviewerGeneric.GenericPayload`1\")"
                    or "bracket.GetType(Environment.GetEnvironmentVariable(\"S4_CONTENT_NESTED\")is\"1\"?\"ReviewerBracket.NestedPayload\":\"ReviewerBracket.ArrayPayload\")"
                    or "bracket.GetType(\"ReviewerBracket.GenericLeaf\")")
                or ("Tests/Player~/Editor/S4Fixtures.cs" or "Tests/Player~/Editor/S4PayloadBuild.cs", "System.Reflection.Assembly.GetType",
                    "assembly.GetType(\"ReviewerBracket.NestedPayload\")" or "AppDomain.CurrentDomain.GetAssemblies().Single(candidate=>candidate.GetName().Nameis\"Reviewer.GenericPayload\").GetType(\"ReviewerGeneric.GenericPayload`1\")"
                    or "assembly.GetType(\"ReviewerBracket.GenericLeaf\")" or "assembly.GetType(kindis\"list\"?\"ReviewerBracket.ListPayload\":\"ReviewerBracket.ArrayPayload\")")
                or ("Tests/Player~/Editor/S6Content.cs", "System.Reflection.Assembly.GetType", "assembly.GetType(\"ReviewerBracket.ArrayPayload\")")
                or ("Tests/Player~/Editor/S4ContentBuild.cs" or "Tests/Player~/Editor/S4Fixtures.cs" or "Tests/Player~/Editor/S4PayloadBuild.cs", "System.Type.GetField", "type.GetField(\"Tag\")" or "type.GetField(\"Nested\")")
                or ("Tests/Player~/S4PlayerProbe.cs" or "Tests/Player~/S4PayloadProbe.cs", "System.Type.GetField", "payload.GetType().GetField(\"Tag\")" or "payload.GetType().GetField(\"Nested\")")
                or ("Tests/Player~/S1PlayerProbe.cs", "System.Type.GetMethod", "target.GetMethod(\"Run\")");
        }
    }
}