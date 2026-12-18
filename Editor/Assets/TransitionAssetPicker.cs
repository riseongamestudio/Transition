using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {
    [InitializeOnLoad]
    internal static class TransitionAssetPicker {
        private static string[] assets;
        static TransitionAssetPicker() { EditorApplication.projectChanged += () => assets = null; }

        internal static bool Compatible(TransitionAsset asset, Type supplied, bool singlesOnly, bool item = false) {
            if (!asset) return true;
            if (singlesOnly && asset is not TransitionSingle) return false;
            return asset.TargetType is not null && (supplied is null || (item ? supplied.IsAssignableFrom(asset.TargetType) : asset.Accepts(supplied)));
        }

        internal static IEnumerable<SearchChoice<TransitionAsset>> Choices(Type supplied, bool singlesOnly, bool item = false) {
            yield return SearchChoice<TransitionAsset>.None("None");
            assets ??= AssetFindUtility.Paths("t:TransitionAsset").ToArray();
            foreach (var asset in assets.Select(AssetDatabase.LoadAssetAtPath<TransitionAsset>).Where(asset => asset && Compatible(asset, supplied, singlesOnly, item)).OrderBy(asset => asset.name, StringComparer.Ordinal)) {
                var path = AssetDatabase.GetAssetPath(asset);
                var folder = path.StartsWith("Packages/", StringComparison.Ordinal) ? UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path)?.displayName ?? path.Split('/')[1] : Path.GetDirectoryName(path).Replace('\\', '/');
                yield return new SearchChoice<TransitionAsset>(folder + "/" + asset.name, asset, icon: () => AssetPreview.GetMiniThumbnail(asset), labelSearch: asset.name + " " + asset.TargetType.Name, tooltip: path + "\r\n" + asset.TargetType.FullName) { SecondaryLabel = asset.TargetType.Name };
            }
        }

        internal static void Open(Rect under, Type supplied, bool singlesOnly, Action<TransitionAsset> pick, bool item = false, Func<bool> canPick = null) {
            var choices = Choices(supplied, singlesOnly, item).Select(choice => choice.IsNone ? SearchChoice<(TransitionAsset Asset, bool Create)>.None("None") : new SearchChoice<(TransitionAsset Asset, bool Create)>(choice.Path, (choice.Value, false), icon: choice.Icon, labelSearch: choice.LabelSearch, tooltip: choice.Tooltip) { SecondaryLabel = choice.SecondaryLabel }).ToList();
            choices.Add(new SearchChoice<(TransitionAsset Asset, bool Create)>("New asset", (null, true)));
            PickerOpening.Open(under, "Transition asset", choices, choice => {
                if (canPick?.Invoke() is false) return;
                if (!choice.Create) { pick(choice.Asset); return; }
                var group = Undo.GetCurrentGroup();
                var created = PickerOpening.CreateSingle(supplied ?? typeof(GameObject));
                pick(created);
                Undo.CollapseUndoOperations(group);
            }, search: true);
        }

        internal static void Type(Rect under, Type current, Action<Type> pick) {
            var choices = TransitionAssetEditing.TargetTypes().Select(type => new SearchChoice<Type>((type.Namespace ?? type.Assembly.GetName().Name).Replace('.', '/') + "/" + type.Name, type,
                icon: () => EditorGUIUtility.ObjectContent(null, type).image as Texture2D, labelSearch: type.Name, tooltip: type.AssemblyQualifiedName) { SecondaryLabel = type.Namespace });
            PickerOpening.Open(under, "Target type", choices, pick, selected: current, search: true);
        }

        // A real Unity field keeps its icon, Missing display, ping and double-click behavior; only its picker button is intercepted.
        internal static void ObjectField(Rect rect, Object current, Type fieldType, Action<Object> pick, Action<Rect> open, Func<Object, Object> convert, string tooltip = null, bool missing = false, string secondary = null,
                Action<Rect, Rect, Rect, Rect> observe = null) {
            var whole = InspectorRects.Whole(rect);
            var button = InspectorRects.Draw(new Rect(Mathf.Max(whole.xMin, whole.xMax - 20), whole.y, Mathf.Min(20, whole.width), whole.height));
            rect = InspectorRects.Draw(rect);
            var evt = Event.current;
            // Control identity must survive Layout's dummy rect and the later input rect.
            var controlName = $"RiseOn.TransitionObjectField.{GUIUtility.GetControlID(FocusType.Passive)}";
            var focused = GUI.GetNameOfFocusedControl() == controlName;
            if (GUI.enabled && focused && IsPickerActivation(evt)) { evt.Use(); open(rect); return; }
            if (GUI.enabled && evt.type is EventType.MouseDown && evt.button is 0 && button.Contains(evt.mousePosition)) { evt.Use(); open(rect); return; }
            if (GUI.enabled && evt.type is EventType.DragUpdated or EventType.DragPerform && rect.Contains(evt.mousePosition)) {
                var accepted = TransitionFieldDrawing.TryDrop(out var dropped, evt.type is EventType.DragPerform) ? convert(dropped) : null;
                DragAndDrop.visualMode = accepted ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
                if (evt.type is EventType.DragPerform && accepted) { DragAndDrop.AcceptDrag(); pick(accepted); }
                evt.Use();
            }
            var color = GUI.contentColor;
            var title = evt.type is EventType.Repaint && !EditorGUI.showMixedValue;
            if (title) GUI.contentColor = Color.clear;
            EditorGUI.BeginChangeCheck();
            GUI.SetNextControlName(controlName);
            var next = PickerOpening.AssetNativeField(rect, current, fieldType);
            GUI.contentColor = color;
            if (EditorGUI.EndChangeCheck() && (!next || convert(next))) pick(next ? convert(next) : null);
            if (title) {
                var text = current ? current.name : (missing ? "Missing" : "None") + " (" + fieldType.Name + ")";
                var image = current ? AssetPreview.GetMiniThumbnail(current) : null;
                var content = new GUIContent(text, image, tooltip);
                var iconSize = EditorGUIUtility.GetIconSize();
                EditorGUIUtility.SetIconSize(new Vector2(16, 16));
                var titleRect = new Rect(whole.x + 2, whole.y + 1, Mathf.Max(0, whole.width - 24), Mathf.Max(0, whole.height - 2));
                var typeRect = default(Rect);
                if (!string.IsNullOrEmpty(secondary)) {
                    var width = Mathf.Min(Mathf.Floor(titleRect.width * .4f), Mathf.Ceil(EditorStyles.label.CalcSize(new GUIContent(secondary)).x));
                    typeRect = new Rect(titleRect.xMax - width, titleRect.y, width, titleRect.height);
                    titleRect.xMax = Mathf.Max(titleRect.x, typeRect.xMin - 4);
                    var tint = GUI.contentColor;
                    GUI.contentColor = EditorGUIUtility.isProSkin ? new Color(.7f, .7f, .7f) : new Color(.4f, .4f, .4f);
                    typeRect = InspectorRects.Draw(typeRect);
                    GUI.Label(typeRect, new GUIContent(secondary, tooltip), Section.CutLabel);
                    GUI.contentColor = tint;
                }
                titleRect = InspectorRects.Draw(titleRect);
                GUI.Label(titleRect, content, Section.CutLabel);
                observe?.Invoke(rect, button, titleRect, typeRect);
                EditorGUIUtility.SetIconSize(iconSize);
            }
            if (!string.IsNullOrEmpty(tooltip)) GUI.Label(rect, new GUIContent(string.Empty, tooltip));

            static bool IsPickerActivation(Event evt) =>
                evt.type is EventType.KeyDown && evt.keyCode is KeyCode.Space or KeyCode.Return or KeyCode.KeypadEnter;
        }



        internal static IEnumerable<SearchChoice<Object>> Targets(Object owner, Type type) {
            yield return SearchChoice<Object>.None("None");
            var root = TransitionOwner.GameObject(owner);
            if (!root) {
                if (owner && type?.IsInstanceOfType(owner) is true) yield return new SearchChoice<Object>(owner.name, owner);
                yield break;
            }
            var choices = TargetTypeUtils.ListHierarchyChoices(owner, withinOwner: true)
                .Where(choice => choice.Value.Holder && type?.IsInstanceOfType(choice.Value.Holder) is true)
                .GroupBy(choice => choice.Value.Holder).Select(group => group.First());
            foreach (var choice in choices) yield return new SearchChoice<Object>(choice.Path, choice.Value.Holder, choice.DisabledReason, choice.Icon, choice.LabelSearch, choice.FolderIcon, tooltip: choice.Tooltip);

        }
    }
}