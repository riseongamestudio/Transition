using System;
using System.Linq;
using RiseOn.Serialization;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    [CustomEditor(typeof(TransitionAsset), true), CanEditMultipleObjects]
    internal sealed class TransitionAssetEditor : UnityEditor.Editor {
        internal PropertyTree tree;
        private SettingsIssue[] uses;

        private void OnEnable() { tree = PropertyTree.Create(serializedObject); }
        private void OnDisable() { tree?.Dispose(); tree = null; }

        public override void OnInspectorGUI() {
            if (tree is null) return;
            var asset = (TransitionAsset)target;
            var locked = targets.Any(TransitionAssetEditing.IsPackage);
            var enabled = GUI.enabled;
            GUI.enabled = true;
            if (asset.Error is { } error && HelpBoxUtility.Draw(error, MessageType.Error, locked ? null : new GUIContent("Choose target type"))) OpenType(this, GUILayoutUtility.GetLastRect());
            if (locked && HelpBoxUtility.Draw("Package asset, read-only", MessageType.Info, new GUIContent("Duplicate to Assets"))) DuplicateSelected(this);
            tree.BeginDraw(true);
            try {
                var row = InspectorRects.Whole(EditorGUILayout.GetControlRect());
                var find = new Rect(row.xMax - Section.ButtonWidth, row.y, Section.ButtonWidth, row.height);
                row.xMax = find.xMin - 4;
                if (Section.IconButton(InspectorRects.Draw(find), SdfIconType.Search, "Find uses")) uses = TransitionUses.Find(asset).ToArray();
                GUI.enabled = !locked;
                var field = InspectorRects.Draw(EditorGUI.PrefixLabel(InspectorRects.Draw(row), new GUIContent("Target type")));
                var mixedType = targets.Cast<TransitionAsset>().Select(value => value.TargetType).Distinct().Skip(1).Any();
                if (EditorGUI.DropdownButton(field, new GUIContent(mixedType ? "—" : asset.TargetType?.Name ?? "None", asset.targetType.ToString()), FocusType.Keyboard, EditorStyles.popup)) OpenType(this, field);
                GUI.enabled = true;
                if (uses is not null) {
                    if (uses.Length is 0) HelpBoxUtility.Draw("No uses found.", MessageType.Info);
                    else foreach (var use in uses) use.Draw();
                }
                GUI.enabled = !locked;
                tree.GetPropertyAtPath(asset is TransitionSingle ? nameof(TransitionSingle.transition) : nameof(TransitionPriorityList.priority))?.Draw(new GUIContent("Transition"));
            } finally {
                tree.EndDraw();
                GUI.enabled = enabled;
            }
            foreach (var value in targets) DeferredSave.Request(value);

            static void DuplicateSelected(TransitionAssetEditor editor) {
                var group = Undo.GetCurrentGroup();
                var copies = editor.targets.Cast<TransitionAsset>().Select(TransitionAssetEditing.Duplicate).ToArray();
                Selection.objects = copies;
                Undo.CollapseUndoOperations(group);
            }


        }

        internal bool ChangeType(Type type, Func<string, string, bool> confirm = null) {
            var selected = targets.Cast<TransitionAsset>().ToArray();
            if (selected.Any(TransitionAssetEditing.IsPackage) || selected.All(asset => asset.TargetType == type)) return false;
            var next = selected.OfType<TransitionSingle>().Select(single => {
                var payload = TransitionAssetEditing.Retarget(single.transition, type, out var lost);
                return (Asset: single, Payload: payload, Lost: lost);
            }).ToArray();
            var count = next.Sum(value => value.Lost);
            if (!TransitionAssetEditing.ConfirmTypeChange(selected.Select(asset => asset.TargetType), type, count, confirm, unresolvedNames: selected.Select(asset => asset.targetType.ToString()))) return false;
            TransitionAssetEditing.Edit(selected, "Change Transition Type", () => {
                foreach (var value in selected) value.targetType = new SerType(type);
                foreach (var value in next) value.Asset.transition = TransitionAssetEditing.Retarget(value.Asset.transition, type, out _);
            }, tree);
            tree.UpdateTree(); Repaint();

            return true;
        }
        internal static void OpenType(TransitionAssetEditor editor, Rect under) {
            TransitionAssetPicker.Type(under, ((TransitionAsset)editor.target).TargetType, type => editor.ChangeType(type));
        }
    }
}