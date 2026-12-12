using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEditor;
using UnityEngine.Scripting;
using MethodAttributes = Mono.Cecil.MethodAttributes;
using TypeAttributes = Mono.Cecil.TypeAttributes;

public static class S1OddFixtures {
    public static void InstallSources() {
        const string Suffix = ".template";
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(Transition).Assembly).resolvedPath;
        var source = Path.Combine(package, "Tests/Player~/OddAssemblies");
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories)) {
            var target = Path.Combine("Assets/S1SourceAssemblies", Path.GetRelativePath(source, file));
            if (target.EndsWith(Suffix, StringComparison.Ordinal)) target = target.Substring(0, target.Length - Suffix.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(file, target, true);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    public static void Install() {
        const string Folder = "Assets/S1OddAssemblies";
        AssetDatabase.DeleteAsset(Folder);
        Directory.CreateDirectory(Folder);
        foreach (var name in new[] { "S1.Odd.Fixture", "S1.Odd[Names]", "S1.Odd[Open", "S1,Comma" }.Where(name => name is not "S1,Comma" || Environment.GetEnvironmentVariable("S1_INCLUDE_COMMA") is "1")) {
            using var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 0)), name, ModuleKind.Dll);
            var module = assembly.MainModule;
            var type = new TypeDefinition("Odd", "Star*Type", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Serializable, module.ImportReference(typeof(object)));
            module.Types.Add(type);
            var constructor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
            type.Methods.Add(constructor);
            var il = constructor.Body.GetILProcessor();
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, module.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes))); il.Emit(OpCodes.Ret);
            var field = new FieldDefinition("value", Mono.Cecil.FieldAttributes.Private, module.TypeSystem.Single);
            type.Fields.Add(field);
            var get = new MethodDefinition("get_A&B", MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig, module.TypeSystem.Single);
            il = get.Body.GetILProcessor(); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, field); il.Emit(OpCodes.Ret); type.Methods.Add(get);
            var set = new MethodDefinition("set_A&B", MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig, module.TypeSystem.Void);
            set.Parameters.Add(new ParameterDefinition(module.TypeSystem.Single));
            il = set.Body.GetILProcessor(); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Stfld, field); il.Emit(OpCodes.Ret); type.Methods.Add(set);
            type.Properties.Add(new PropertyDefinition("A&B", Mono.Cecil.PropertyAttributes.None, module.TypeSystem.Single) { GetMethod = get, SetMethod = set });
            var lookalike = new TypeDefinition("Odd", "StarLookalikeType", TypeAttributes.Public | TypeAttributes.Class, module.ImportReference(typeof(object)));
            module.Types.Add(lookalike);
            var bridge = new TypeDefinition("Odd", "Bridge", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, module.ImportReference(typeof(object)));
            module.Types.Add(bridge);
            var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static, module.TypeSystem.Void);
            run.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
            run.CustomAttributes.Add(new CustomAttribute(module.ImportReference(typeof(PreserveAttribute).GetConstructor(Type.EmptyTypes))));
            bridge.Methods.Add(run);
            var apply = new GenericInstanceMethod(module.ImportReference(typeof(LinkerProbe).GetMethod(nameof(LinkerProbe.Apply))));
            apply.GenericArguments.Add(type);
            il = run.Body.GetILProcessor();
            var node = new GenericInstanceMethod(module.ImportReference(typeof(LinkerProbe).GetMethod(nameof(LinkerProbe.Node))));
            node.GenericArguments.Add(type);
            var closed = new GenericInstanceType(module.ImportReference(typeof(TransitionProperty<,>)));
            closed.GenericArguments.Add(type); closed.GenericArguments.Add(module.TypeSystem.Single);
            il.Emit(OpCodes.Ldtoken, closed); il.Emit(OpCodes.Call, module.ImportReference(typeof(Type).GetMethod(nameof(Type.GetTypeFromHandle)))); il.Emit(OpCodes.Pop);
            il.Emit(OpCodes.Ldstr, "A&B"); il.Emit(OpCodes.Call, node); il.Emit(OpCodes.Pop);
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldstr, "A&B"); il.Emit(OpCodes.Call, apply); il.Emit(OpCodes.Ret);
            // A static marked declaration exercises the Cecil path even when Unity loses the serialized node.
            var marked = new FieldDefinition("Marked", Mono.Cecil.FieldAttributes.Public | Mono.Cecil.FieldAttributes.Static, module.TypeSystem.Single);
            marked.CustomAttributes.Add(new CustomAttribute(module.ImportReference(typeof(TransitionMemberAttribute).GetConstructor(Type.EmptyTypes))));
            type.Fields.Add(marked);
            assembly.Write(Folder + "/" + name + ".dll");
        }
        using (var wrappers = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("S1.Odd.Wrappers", new Version(1, 0)), "S1.Odd.Wrappers", ModuleKind.Dll)) {
            var module = wrappers.MainModule;
            var index = 0;
            foreach (var name in new[] { "S1.Odd.Fixture", "S1.Odd[Names]", "S1.Odd[Open", "S1,Comma", "S1.Dot[Source", "S1.Dot[Source]" }.Where(name => name is not "S1,Comma" || Environment.GetEnvironmentVariable("S1_INCLUDE_COMMA") is "1")) {
                var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == name);
                // The first install precedes the plugin reload. Resolve freshly generated bases directly from Cecil.
                using var generated = name.StartsWith("S1.Dot", StringComparison.Ordinal) ? null : AssemblyDefinition.ReadAssembly(Folder + "/" + name + ".dll");
                var parent = generated is not null ? module.ImportReference(generated.MainModule.Types.Single(candidate => candidate.FullName == "Odd.Star*Type")) : module.ImportReference(loaded.GetTypes().Single(type => type.Name is "SourceTarget"));
                var type = new TypeDefinition("OddSafe", "Target" + index++, TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Serializable, parent);
                module.Types.Add(type);
                var constructor = new MethodDefinition(".ctor", MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
                type.Methods.Add(constructor);
                var il = constructor.Body.GetILProcessor();
                var baseConstructor = new MethodReference(".ctor", module.TypeSystem.Void, parent) { HasThis = true };
                il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, baseConstructor); il.Emit(OpCodes.Ret);
                var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static, module.TypeSystem.Void);
                run.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
                run.CustomAttributes.Add(new CustomAttribute(module.ImportReference(typeof(PreserveAttribute).GetConstructor(Type.EmptyTypes))));
                type.Methods.Add(run);
                var node = new GenericInstanceMethod(module.ImportReference(typeof(LinkerProbe).GetMethod(nameof(LinkerProbe.Node)))); node.GenericArguments.Add(type);
                var apply = new GenericInstanceMethod(module.ImportReference(typeof(LinkerProbe).GetMethod(nameof(LinkerProbe.Apply)))); apply.GenericArguments.Add(type);
                var closed = new GenericInstanceType(module.ImportReference(typeof(TransitionProperty<,>))); closed.GenericArguments.Add(type); closed.GenericArguments.Add(module.TypeSystem.Single);
                il = run.Body.GetILProcessor();
                il.Emit(OpCodes.Ldtoken, closed); il.Emit(OpCodes.Call, module.ImportReference(typeof(Type).GetMethod(nameof(Type.GetTypeFromHandle)))); il.Emit(OpCodes.Pop);
                il.Emit(OpCodes.Ldstr, name.StartsWith("S1.Dot", StringComparison.Ordinal) ? "Value" : "A&B"); il.Emit(OpCodes.Call, node); il.Emit(OpCodes.Pop);
                il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldstr, name.StartsWith("S1.Dot", StringComparison.Ordinal) ? "Value" : "A&B"); il.Emit(OpCodes.Call, apply); il.Emit(OpCodes.Ret);
            }
            wrappers.Write(Folder + "/S1.Odd.Wrappers.dll");
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    public static void SaveNodes() {
        AssetDatabase.DeleteAsset("Assets/S1OddResources");
        Directory.CreateDirectory("Assets/S1OddResources/Resources");
        Directory.CreateDirectory("Assets/S1OddReloadNegatives");
        AssetDatabase.Refresh();
        using var output = new StreamWriter(@"D:\Temp\transitions-1.1\logs\f-odd-reloads.tsv");
        foreach (var name in new[] { "S1.Odd.Fixture", "S1.Odd[Names]", "S1.Odd[Open", "S1,Comma", "S1.Dot[Source", "S1.Dot[Source]" }.Where(name => name is not "S1,Comma" || Environment.GetEnvironmentVariable("S1_INCLUDE_COMMA") is "1")) {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == name);
            var type = assembly.GetTypes().Single(type => type.Name is "Star*Type" or "SourceTarget");
            var method = typeof(LinkerProbe).GetMethod(nameof(LinkerProbe.Node)).MakeGenericMethod(type);
            var asset = UnityEngine.ScriptableObject.CreateInstance<LinkerAssetHost>();
            asset.Node = method.Invoke(null, new object[] { type.Name is "SourceTarget" ? "Value" : "A&B" });
            var path = "Assets/S1OddReloadNegatives/" + name + ".asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            // Import an independent copy, so the oracle cannot see the object that was assigned in memory.
            var copy = path.Replace(".asset", "-Reload.asset");
            AssetDatabase.DeleteAsset(copy);
            AssetDatabase.CopyAsset(path, copy);
            AssetDatabase.ImportAsset(copy, ImportAssetOptions.ForceSynchronousImport);
            var reloaded = AssetDatabase.LoadAssetAtPath<LinkerAssetHost>(copy);
            var missing = UnityEditor.SerializationUtility.GetManagedReferencesWithMissingTypes(reloaded);
            var pass = reloaded.Node?.GetType() == asset.Node.GetType();
            output.WriteLine($"{name}\t{pass}\tmissing={missing.Length}\t{reloaded.Node?.GetType()}\t{string.Join(";", missing.Select(item => item.className))}");
            UnityEngine.Debug.Log($"S1_ODD_RELOAD {name} live={pass} missing={missing.Length}");
            AssetDatabase.DeleteAsset(copy);
        }
        var wrappers = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name is "S1.Odd.Wrappers");
        foreach (var type in wrappers.GetTypes().Where(type => type.Namespace is "OddSafe")) {
            var asset = UnityEngine.ScriptableObject.CreateInstance<LinkerAssetHost>();
            var member = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Single(member => member.Name is "A&B" or "Value");
            asset.Node = typeof(LinkerProbe).GetMethod(nameof(LinkerProbe.Node)).MakeGenericMethod(type).Invoke(null, new object[] { member.Name });
            var path = "Assets/S1OddResources/Resources/" + type.Name + ".asset";
            AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(asset, path); AssetDatabase.SaveAssets();
            var copy = path.Replace(".asset", "-Reload.asset"); AssetDatabase.DeleteAsset(copy); AssetDatabase.CopyAsset(path, copy); AssetDatabase.ImportAsset(copy, ImportAssetOptions.ForceSynchronousImport);
            var reloaded = AssetDatabase.LoadAssetAtPath<LinkerAssetHost>(copy);
            if (reloaded.Node?.GetType() != asset.Node.GetType()) throw new InvalidOperationException("Wrapper lost its node: " + path);
            output.WriteLine($"{type}\tTrue\tdeclaring={member.DeclaringType.Assembly.GetName().Name}:{member.DeclaringType.Name}.{member.Name}");
            AssetDatabase.DeleteAsset(copy);
        }
    }
}