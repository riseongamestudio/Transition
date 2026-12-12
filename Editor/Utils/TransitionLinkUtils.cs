using RiseOn.Utils.Editor;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transitions.Editor {
    /// <summary>
    /// Draws the lifetime link shared by both root drawers, with a button to link the component holding an empty value.
    /// </summary>
    internal static class TransitionLinkUtils {
        public static void Draw(InspectorProperty property, string member) {
            if (property.Tree.WeakTargets[0] is TransitionAsset) return;
            for (var parent = property.Parent; parent is not null; parent = parent.Parent) if (parent.ValueEntry?.WeakSmartValue is ITransitionField) return;
            var link = property.Children[member];
            ButtonRowUtils.Draw(() => link.Draw(new GUIContent("Link", "The MonoBehaviour whose destruction drops what this transition still holds on its members. Empty: they stay until the transition is applied at 1 or collected.")), rect => {
                var canLink = false;
                for (var i = 0; i < property.ValueEntry.ValueCount; i++) {
                    if (!(link.ValueEntry.WeakValues[i] as MonoBehaviour) && property.Tree.WeakTargets[i] is MonoBehaviour) {
                        canLink = true;
                        break;
                    }
                }

                if (!canLink || !Section.IconButton(rect, SdfIconType.Link, "Link the component holding this transition")) return;

                NodeUtils.Run(property, () => {
                    TransitionGraphEditing.Prepare(property, "Link Transition");
                    for (var i = 0; i < property.ValueEntry.ValueCount; i++) {
                        if ((link.ValueEntry.WeakValues[i] as MonoBehaviour) || property.Tree.WeakTargets[i] is not MonoBehaviour component) continue;

                        link.ValueEntry.WeakValues[i] = component;
                        EditorUtility.SetDirty(component);
                    }

                    link.ValueEntry.WeakValues.ForceMarkDirty();
                    link.ValueEntry.ApplyChanges();
                    property.Tree.ApplyChanges();
                });
            });
        }
    }
}