using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {
    public enum TransitionAssetKind { Single, PriorityList }
    [Serializable] internal sealed class TransitionCreateInput { public string path; public string targetType; public TransitionAssetKind kind; }
    [Serializable] internal sealed class TransitionAssetInput { public TransitionAsset asset; }
    [Serializable] internal sealed class TransitionDuplicateInput { public TransitionAsset source; public string path; }
    [Serializable] internal sealed class TransitionRetargetInput { public TransitionAsset asset; public string targetType; public bool allowNodeLoss; }

    /// <summary>Serialized plans retain evidence, never a live Inspector tree or callback.</summary>
    internal sealed class TransitionAssetAction : ICoreAction {
        internal const string Create = "transition.asset.create", Duplicate = "transition.asset.duplicate";
        internal const string Check = "transition.asset.check", Retarget = "transition.asset.retarget", Save = "transition.asset.save";
        public ActionDescriptor Descriptor { get; }
#if UNITY_INCLUDE_TESTS
        internal static Action beforePersist;
#endif
        internal TransitionAssetAction(string id) {
            if (id is not (Create or Duplicate or Check or Retarget or Save)) throw new ArgumentException("Unknown transition asset action.");
            Descriptor = new ActionDescriptor {
                id = id, kind = id == Check ? ActionKind.Edit : ActionKind.Mutation, headless = true, requiresRequestId = id != Check,
                description = id == Create ? "Create a typed Single or Priority List at an explicit project path" : id == Duplicate ? "Duplicate a transition asset to an explicit project path" : id == Retarget ? "Repair/change the asset target type using the Inspector's retarget workflow" : id == Save ? "Validate and persist the current transition definition" : "Inspect the selected definition and its active nested transition fields",
                sideEffects = id == Check ? "None" : "Writes only reviewed asset/metadata paths. Retarget reports top-level node loss; explicit allowNodeLoss is required. No selection, ping, dialog, scene, caller script or unrelated asset changes."
            };
        }
        sealed class Prepared {
            internal TransitionAsset asset, source;
            internal string path;
            internal Type type;
            internal TransitionAssetKind kind;
            internal int lost;
            internal bool changed, blocked;
            internal string state;
            internal List<FileChange> changes = new();
            internal string[] warnings = Array.Empty<string>();
        }
        public ActionPlan Preview(string inputJson) {
            var canonical = Parse(inputJson, out var input);
            var revision = Revision.Current();
            var prepared = Prepare(input);
            if (revision != Revision.Current()) throw new InvalidOperationException("Transition inputs changed during preview. Preview again.");
            return new ActionPlan { actionId = Descriptor.id, inputJson = canonical, revision = revision, changes = prepared.changes,
                preparationJson = Evidence(canonical, prepared, prepared.changes), warnings = prepared.warnings };
        }
        public ActionResult Apply(ActionPlan plan, string expectedRevision) {
            if (plan == null || string.IsNullOrEmpty(expectedRevision) || expectedRevision != plan.revision || expectedRevision != Revision.Current()) return Error("stalePlan");
            if (plan.actionId != Descriptor.id) return Error("invalidInput");
            if (Descriptor.id != Check && EditorApplication.isPlayingOrWillChangePlaymode) return Error("unsupportedMode");
            try {
                var canonical = Parse(plan.inputJson, out var input);
                var prepared = Prepare(input);
                if (expectedRevision != Revision.Current() || string.IsNullOrEmpty(plan.preparationJson)
                    || plan.preparationJson != Evidence(canonical, prepared, prepared.changes) || plan.preparationJson != Evidence(canonical, prepared, plan.changes)) return Error("stalePlan");
                if (Descriptor.id == Check) {
                    var snapshot = Inspect(prepared.asset);
                    return new ActionResult { status = snapshot.issues.Count == 0 ? "validated" : "needsInput", issuesAfter = snapshot, warnings = prepared.warnings };
                }
                if (prepared.blocked) return new ActionResult { status = "needsInput", errorCode = "needsInput", warnings = prepared.warnings, issuesAfter = prepared.asset != null ? Inspect(prepared.asset) : null };
                if (!prepared.changed) return new ActionResult { status = "noOp" };
                return Write(prepared, Descriptor.id);
            } catch (ArgumentException) { return Error("invalidInput"); }
            catch (InvalidOperationException) { return Error("needsInput"); }
            catch (IOException) { return Error("writeFailed"); }
            catch (UnauthorizedAccessException) { return Error("writeFailed"); }

            static ActionResult Write(Prepared prepared, string id) {
                var before = prepared.changes.ToDictionary(change => change.path, change => File.Exists(change.path) ? File.ReadAllBytes(change.path) : null, StringComparer.OrdinalIgnoreCase);
                var directories = ParentDirectories(prepared.path).ToDictionary(path => path, Directory.Exists);
                var owner = prepared.asset;
                var json = owner != null ? EditorJsonUtility.ToJson(owner) : null;
                var dirty = owner != null && EditorUtility.IsDirty(owner);
                Undo.IncrementCurrentGroup(); var undo = Undo.GetCurrentGroup();
                try {
                    if (id == Create) owner = TransitionAssetEditing.CreateAt(prepared.type, prepared.kind, prepared.path);
                    else if (id == Duplicate) owner = TransitionAssetEditing.DuplicateAt(prepared.source, prepared.path);
                    else if (id == Retarget && (owner.TargetType != prepared.type || owner is TransitionSingle && owner.Error != null))
                        TransitionAssetEditing.ChangeTypes(new[] { owner }, prepared.type);
                    Undo.FlushUndoRecordObjects(); Undo.CollapseUndoOperations(undo);
            #if UNITY_INCLUDE_TESTS
                    beforePersist?.Invoke();
            #endif
                    AssetDatabase.SaveAssetIfDirty(owner);
                    if (EditorUtility.IsDirty(owner) || !File.Exists(prepared.path)) throw new IOException("The transition definition was not persisted.");
                    var actual = prepared.changes.Select(change => new FileChange(change.path, Hash(before[change.path]), FileHash(change.path), before[change.path] == null ? "create" : "update"))
                        .Where(change => change.beforeHash != change.afterHash).ToList();
                    return new ActionResult { status = actual.Count == 0 ? "noOp" : "applied", changed = actual.Count > 0, changes = actual, warnings = prepared.warnings, issuesAfter = Inspect(owner) };
                } catch {
                    Undo.RevertAllDownToGroup(undo);
                    if (prepared.asset == null && AssetDatabase.LoadMainAssetAtPath(prepared.path) != null) AssetDatabase.DeleteAsset(prepared.path);
                    foreach (var pair in before) {
                        if (pair.Value == null) { if (File.Exists(pair.Key)) File.Delete(pair.Key); }
                        else if (!File.Exists(pair.Key) || !File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)) File.WriteAllBytes(pair.Key, pair.Value);
                    }
                    foreach (var directory in directories.Where(pair => !pair.Value).OrderByDescending(pair => pair.Key.Length))
                        if (Directory.Exists(directory.Key) && !Directory.EnumerateFileSystemEntries(directory.Key).Any()) Directory.Delete(directory.Key);
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    if (prepared.asset != null) { EditorJsonUtility.FromJsonOverwrite(json, prepared.asset); if (dirty) EditorUtility.SetDirty(prepared.asset); else EditorUtility.ClearDirty(prepared.asset); }
                    throw;
                }
            }

            static ActionResult Error(string code) => new() { status = code, errorCode = code, message = code == "stalePlan" ? "Transition input, authoring or reviewed files changed. Preview again." : code == "writeFailed" ? "The reviewed transition files could not be persisted. Check file access and preview again." : "Use valid typed input, explicit project output paths and a reviewed node-loss decision outside Play mode." };
        }
        string Parse(string json, out object input) {
            input = Descriptor.id switch {
                Create => ActionInput.Parse<TransitionCreateInput>(json), Duplicate => ActionInput.Parse<TransitionDuplicateInput>(json),
                Retarget => ActionInput.Parse<TransitionRetargetInput>(json), _ => ActionInput.Parse<TransitionAssetInput>(json)
            };
            return Descriptor.id switch {
                Create => ActionInput.Serialize((TransitionCreateInput)input), Duplicate => ActionInput.Serialize((TransitionDuplicateInput)input),
                Retarget => ActionInput.Serialize((TransitionRetargetInput)input), _ => ActionInput.Serialize((TransitionAssetInput)input)
            };
        }
        Prepared Prepare(object input) {
            var result = new Prepared();
            if (input is TransitionCreateInput create) {
                result.path = OutputPath(create.path); result.type = TargetType(create.targetType); result.kind = create.kind;
                if (!Enum.IsDefined(typeof(TransitionAssetKind), create.kind)) throw new ArgumentException("Unsupported asset kind.");
                result.asset = Existing(result.path);
                if (result.asset != null && ((result.asset is TransitionSingle) != (create.kind == TransitionAssetKind.Single) || result.asset.TargetType != result.type || result.asset.Error != null))
                    throw new InvalidOperationException("The creation path contains a different or invalid definition. Use a new path or an explicit repair.");
                result.changed = result.asset == null;
            } else if (input is TransitionDuplicateInput duplicate) {
                result.source = Required(duplicate.source); result.path = OutputPath(duplicate.path); result.asset = Existing(result.path);
                if (result.path == AssetDatabase.GetAssetPath(result.source)) throw new ArgumentException("Duplicate requires a different output path.");
                if (result.asset != null && (result.asset.GetType() != result.source.GetType() || StableJson(result.asset) != StableJson(result.source)))
                    throw new InvalidOperationException("The duplicate destination contains different authored data.");
                result.changed = result.asset == null;
            } else {
                result.asset = Required(input is TransitionRetargetInput retarget ? retarget.asset : ((TransitionAssetInput)input).asset);
                result.path = AssetDatabase.GetAssetPath(result.asset);
                if (Descriptor.id != Check && !result.path.StartsWith("Assets/", StringComparison.Ordinal)) throw new InvalidOperationException("Duplicate package definitions before changing them.");
                if (input is TransitionRetargetInput change) {
                    result.type = TargetType(change.targetType);
                    var repair = result.asset.TargetType != result.type || result.asset is TransitionSingle && result.asset.Error != null;
                    if (repair && result.asset is TransitionSingle single) {
                        var copy = Object.Instantiate(single);
                        try { TransitionAssetEditing.Retarget(copy.transition, result.type, out result.lost); }
                        finally { Object.DestroyImmediate(copy); }
                    }
                    result.blocked = result.lost > 0 && !change.allowNodeLoss;
                    result.changed = repair || EditorUtility.IsDirty(result.asset);
                    if (result.lost > 0) result.warnings = new[] { change.allowNodeLoss ? "The reviewed change removes " + result.lost + " top-level node(s)." : result.lost + " top-level node(s) cannot be carried to the new type. A fresh preview with allowNodeLoss=true is required before removing them." };
                } else if (Descriptor.id == Save) {
                    result.blocked = Inspect(result.asset).issues.Count > 0;
                    result.changed = EditorUtility.IsDirty(result.asset);
                    if (result.blocked) result.warnings = new[] { "The asset has invalid active definition data. Repair it before saving through this action." };
                }
            }
            result.state = GraphState(new[] { result.asset, result.source });
            if (result.changed && Descriptor.id != Check) result.changes = Footprint(result.path);
            return result;

            static TransitionAsset Required(TransitionAsset asset) {
                if (asset == null || string.IsNullOrEmpty(AssetDatabase.GetAssetPath(asset))) throw new ArgumentException("A persistent transition asset is required.");
                return asset;
            }
            static TransitionAsset Existing(string path) {
                var asset = AssetDatabase.LoadAssetAtPath<TransitionAsset>(path);
                if (asset == null && (File.Exists(path) || Directory.Exists(path) || File.Exists(path + ".meta"))) throw new InvalidOperationException("The asset output path is occupied.");
                return asset;
            }
            static string OutputPath(string path) {
                if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                    || path.Contains('\\') || path.Split('/').Any(part => part is "" or "." or ".." || part.StartsWith(".", StringComparison.Ordinal) || part.TrimEnd(' ', '.') != part || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) throw new ArgumentException("Use an explicit project-relative Assets/*.asset path without traversal.");
                foreach (var parent in ParentDirectories(path)) if (File.Exists(parent) || !Directory.Exists(parent) && File.Exists(parent + ".meta")) throw new InvalidOperationException("An output parent path is occupied.");
                return path;
            }
            static Type TargetType(string value) {
                var found = TransitionAssetEditing.TargetTypes().Where(type => type.FullName == value || type.AssemblyQualifiedName == value).ToArray();
                return found.Length == 1 ? found[0] : throw new ArgumentException("Select a closed Player-compatible target by full or assembly-qualified type name.");
            }
            static List<FileChange> Footprint(string path) => new[] { path, path + ".meta" }.Concat(ParentDirectories(path).Where(parent => !File.Exists(parent + ".meta")).Select(parent => parent + ".meta"))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(item => item, StringComparer.Ordinal).Select(item => new FileChange(item, FileHash(item), "", File.Exists(item) ? "update" : "create")).ToList();
            static string GraphState(IEnumerable<TransitionAsset> roots) {
                var pending = new Queue<TransitionAsset>(roots.Where(asset => asset != null)); var seen = new HashSet<TransitionAsset>();
                while (pending.Count > 0) {
                    var asset = pending.Dequeue(); if (!seen.Add(asset)) continue;
                    using var serialized = new SerializedObject(asset); using var property = serialized.GetIterator(); var enter = true; var references = new HashSet<long>();
                    while (property.Next(enter)) {
                        enter = PlayerGraph.EnterChildren(property);
                        if (property.propertyType == SerializedPropertyType.ManagedReference && !references.Add(property.managedReferenceId)) enter = false;
                        if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is TransitionAsset dependency) pending.Enqueue(dependency);
                    }
                }
                return Hash(Encoding.UTF8.GetBytes(string.Join("\n", seen.OrderBy(AssetDatabase.GetAssetPath, StringComparer.Ordinal).Select(asset => {
                    var path = AssetDatabase.GetAssetPath(asset); return path + ":" + FileHash(path) + ":" + FileHash(path + ".meta") + ":" + AssetDatabase.GetAssetDependencyHash(path) + ":" + EditorJsonUtility.ToJson(asset);
                }))));
            }
            // Unity assigns fresh managed-reference IDs when a graph is cloned. They are
            // storage identities, not authored data, so exclude only those IDs from the
            // duplicate idempotency comparison.
            static string StableJson(Object asset) {
                var json = Regex.Replace(EditorJsonUtility.ToJson(asset), "(\\\"(?:rid|refId|managedReferenceId)\\\"\\s*:\\s*)-?\\d+", "$10");
                return Regex.Replace(json, "\\\"m_Name\\\":\\\"[^\\\"]*\\\"", "\\\"m_Name\\\":\\\"\\\"");
            }
        }
        static IEnumerable<string> ParentDirectories(string path) {
            for (var parent = Path.GetDirectoryName(path)?.Replace('\\', '/'); parent != null && parent.StartsWith("Assets/", StringComparison.Ordinal); parent = Path.GetDirectoryName(parent)?.Replace('\\', '/')) yield return parent;
        }
        static IssueSnapshot Inspect(TransitionAsset asset) => new() { issues = SettingsIssueProjection.DescribeAll("transition", TransitionUses.InspectAsset(asset)
            .Select(issue => issue.WithPrivateIdentity("asset.invalid", "The selected transition definition or one of its active nested fields is invalid."))).ToList() };
        string Evidence(string input, Prepared prepared, List<FileChange> files) => Hash(Encoding.UTF8.GetBytes(Descriptor.id + "\n" + input + "\n" + prepared.state + "\n" + prepared.changed + ":" + prepared.blocked + ":" + prepared.lost + "\n"
            + (files == null ? "invalid" : string.Join("\n", files.Select(file => file == null ? "invalid" : file.path + ":" + file.beforeHash + ":" + file.afterHash + ":" + file.operation)))));
        static string FileHash(string path) => File.Exists(path) ? Hash(File.ReadAllBytes(path)) : "";
        static string Hash(byte[] bytes) { if (bytes == null) return ""; using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    }
}