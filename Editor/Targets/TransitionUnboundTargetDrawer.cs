using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a <see cref="TransitionUnboundTarget&lt;T&gt;"/> as <see cref="TransitionDrawer"/> draws a transition, a <see cref="Section"/> that folds: the field's name on the bar, then over the value column the object to preview it on and the preview slider, the + button at its end, then its nodes as <see cref="SectionRows"/>.<br/>
    /// The preview object takes a <typeparamref name="T"/> or what holds one, as a target's object does; it is kept by <see cref="UnboundPreview"/>, never saved.<br/>
    /// The slider shows only while there is a preview object and a node, and previews as a transition's does; without it, the object takes the whole column.<br/>
    /// Its context menu saves or applies a target preset.
    /// </summary>
    internal sealed class TransitionUnboundTargetDrawer<T> : OdinValueDrawer<TransitionUnboundTarget<T>>, IDefinesGenericMenuItems, IDisposable where T : class {
        private const float Gap = 6f;

        private static readonly GUIContent previewTooltip = new(string.Empty, "Hold and drag to preview t from 0 (hidden) to 1 (shown) on the object beside. Letting go puts it back as it was.");

        private readonly SectionRows list = new();

        internal readonly TransitionInput input = new();

        private Rect headerRect;
        internal Action<Rect> pendingWindow;

        // Odin disposes drawers when their property setup or owning tree is disposed.
        public void Dispose() {
            input.Invalidate();
            EndPreview();
        }

        protected override void Initialize() {
            Section.Restore(Property, Property.State.Expanded);
        }

        protected override void DrawPropertyLayout(GUIContent label) {
            if (!input.Update(Property)) EndPreview();
            OpenPendingWindow(this);
            var items = Property.Children[nameof(TransitionUnboundTarget<T>.nodes)].Children[0];
            if (Property.Parent?.ValueEntry.WeakSmartValue is TransitionPriorityItem) {
                EndPreview();
                Property.Context.GetGlobal<Action<Rect>>("Transition.Add", (Action<Rect>)null).Value = button => ShowAdd(this, button);
                DrawNodes(this, items);
                return;
            }

            // The bar's object, slider and + first, then the nodes in the section's fade.
            var enabled = GUI.enabled;
            var readOnly = TransitionAssetEditing.IsReadOnly(Property);
            try {
                if (readOnly) GUI.enabled = TransitionAssetEditor.BrowsingEnabled(Property);
                using (var section = Section.Foldout(Property, label?.text ?? string.Empty, label?.tooltip, buttons: readOnly ? 0 : 1, padded: false, barValue: !readOnly)) {
                    GUI.enabled = enabled;
                    if (!readOnly) DrawBarValue(this, section.BarValue, items.Children.Count is > 0);
                    if (!readOnly && section.Button(0, SdfIconType.Plus, "Add a property or a branch")) ShowAdd(this, section.ButtonRect(0));
                    if (section.Open) {
                        TransitionLinkUtils.Draw(Property, nameof(TransitionUnboundTarget<T>.link));
                        DrawNodes(this, items);
                    }
                }

            } finally { GUI.enabled = enabled; }

            var box = GUILayoutUtility.GetLastRect();
            if (Event.current.type is EventType.Repaint) headerRect = InspectorRects.Draw(new Rect(box.x, box.y, box.width, Section.Height));

            // The object shares the value column with the slider while there is one, and takes it all while there is none.
            static void DrawBarValue(TransitionUnboundTargetDrawer<T> @this, Rect value, bool hasNodes) {
                var hasSlider = hasNodes && UnboundPreview.Get(@this.Property) && @this.ValueEntry.ValueCount is 1;
                var field = value;
                if (hasSlider) field.width = Mathf.Floor((value.width - Gap) / 2f);
                var slider = value;
                slider.xMin = field.xMax + Gap;

                var target = DrawObject(@this, field);
                DrawPreview(@this, InspectorRects.Draw(slider), hasSlider && target is not null, target);
            }

            // As the transition's targets.
            static void DrawNodes(TransitionUnboundTargetDrawer<T> @this, InspectorProperty items) {
                @this.list.Draw(items.Children.Count, i => items.Children[i].Draw(GUIContent.none), "No nodes.", TransitionAssetEditing.IsReadOnly(@this.Property) ? null : MoveRequest(@this), TransitionAssetEditing.IsReadOnly(@this.Property) ? null : RemoveRequest(@this), marksFirstRow: true);
            }

            // The preview object, named as T; picking another ends a preview running on the one before.
            static T DrawObject(TransitionUnboundTargetDrawer<T> @this, Rect rect) {
                var current = UnboundPreview.Get(@this.Property);
                if (TargetFieldUtils.Draw<T>(rect, current, out var picked, values => {
                    @this.EndPreview();
                    UnboundPreview.Set(@this.Property, values[0]);
                }, prefix: "Preview ")) {
                    @this.EndPreview();
                    current = picked[0];
                    UnboundPreview.Set(@this.Property, current);
                }

                if (!current && Event.current.type is EventType.Repaint) GUI.Label(InspectorRects.Draw(rect), new GUIContent(string.Empty, "An object to preview the nodes on kept for this Editor session only."));
                return current as T;
            }

            // A window asked for outside any drawing, such as from a menu, opens on the next layout under the header.
            static void OpenPendingWindow(TransitionUnboundTargetDrawer<T> @this) {
                if (@this.pendingWindow is null || Event.current.type is not EventType.Layout) return;

                var open = @this.pendingWindow;
                @this.pendingWindow = null;
                open(@this.headerRect);
            }

            // The control ID is taken whether the slider shows or not, so a field drawn after the header keeps its own ID.
            static void DrawPreview(TransitionUnboundTargetDrawer<T> @this, Rect rect, bool canPreview, T target) {
                if (!@this.input.Update(@this.Property)) @this.EndPreview();
                @this.input.DrawPreview(@this.Property, rect, canPreview, previewTooltip,
                    () => BeginPreview(@this, target), t => Apply(@this, t), @this.EndPreview);
            }
        }

        internal static void ShowAdd(TransitionUnboundTargetDrawer<T> @this, Rect button) {
            var revision = @this.input.Revision;
            NodeUtils.ShowAdd(button, typeof(T), true, make => {
                if (!@this.input.CanEdit(@this.Property, revision)) return;
                NodeUtils.Run(@this.Property, () => {
                    if (@this.input.CanEdit(@this.Property, revision)) NodeUtils.Add(@this.Property, value => (TransitionUnboundTarget<T>)value, make);
                });
            });
        }

        internal static Action<int, int> MoveRequest(TransitionUnboundTargetDrawer<T> @this) {
            var revision = @this.input.Revision;
            return (from, to) => {
                if (@this.input.CanEdit(@this.Property, revision)) Move(@this, from, to);
            };

            static void Move(TransitionUnboundTargetDrawer<T> @this, int from, int to) {
                @this.input.Run(@this.Property, () => NodeUtils.Move(@this.Property, value => ((TransitionUnboundTarget<T>)value).nodes, from, to));
            }
        }

        internal static Action<int> RemoveRequest(TransitionUnboundTargetDrawer<T> @this) {
            var revision = @this.input.Revision;
            return index => {
                if (@this.input.CanEdit(@this.Property, revision)) Remove(@this, index);
            };

            static void Remove(TransitionUnboundTargetDrawer<T> @this, int index) {
                @this.input.Run(@this.Property, () => NodeUtils.Remove(@this.Property, value => ((TransitionUnboundTarget<T>)value).nodes, index));
            }
        }

        internal void EndPreview() {
            input.End();
            TransitionPreview.End(this);
        }

        internal static void BeginPreview(TransitionUnboundTargetDrawer<T> @this, T target) {
            var unbound = @this.ValueEntry.SmartValue;
            var writes = new List<(object Instance, MemberInfo Member)>();
            foreach (var node in unbound.nodes.OfType<IUntypedNode>()) node.ListWrites(target, writes);

            TransitionPreview.Begin(@this, t => unbound.Apply(target, t), writes, new object[] { unbound });
        }

        internal static void Apply(TransitionUnboundTargetDrawer<T> @this, float t) {
            TransitionPreview.Apply(@this, t);
        }

        // Into Odin's context menu of the field: a target preset holds the nodes of a target, so it carries them both ways.
        public void PopulateGenericMenu(InspectorProperty property, GenericMenu menu) {
            menu.AddItem(new GUIContent("Save as Preset"), false, () => {
                var preset = ScriptableObject.CreateInstance<TransitionTargetPreset>();
                var target = new TransitionTarget<T>(null, Property.NiceName);
                foreach (var node in PresetUtils.Copy(ValueEntry.SmartValue).nodes) target.nodes.Add(node);
                preset.target = target;
                PresetUtils.Save(preset, Property.NiceName);
            });

            // The presets set up for T or a type T derives from, in a window under the header, empty when there is none.
            menu.AddItem(new GUIContent("Apply Preset"), false, () => {
                pendingWindow = rect => {
                    var choices = PresetUtils.Find<TransitionTargetPreset>()
                        .Where(preset => preset.target is not null && preset.target.TargetType.IsAssignableFrom(typeof(T)))
                        .Select(preset => new SearchChoice<TransitionTargetPreset>(preset.name, preset));
                    var revision = input.Revision;
                    PickerOpening.Open(rect, "Preset", choices, (TransitionTargetPreset preset) => {
                        if (!input.CanEdit(Property, revision)) return;
                        NodeUtils.Run(Property, () => {
                            if (input.CanEdit(Property, revision)) Apply(this, preset);
                        });
                    });
                };
                InternalEditorUtility.RepaintAllViews();
            });

            // The preset's nodes replace the unbound target's; set up for T or a base of it, they take a T as they are.

        }
        internal static void Apply(TransitionUnboundTargetDrawer<T> @this, TransitionTargetPreset preset) {
            var mapped = TransitionAssignment.PreflightValues(@this.Property, PresetUtils.CopyRole(preset.target));
            if (mapped is null) return;
            TransitionAssetEditing.AssignValues(@this.Property, $"Apply {preset.name}", index => {
                var unbound = PresetUtils.Copy(@this.ValueEntry.Values[index]);
                unbound.nodes.Clear();
                foreach (var node in ((IUntypedTarget)mapped[index]).Nodes) unbound.nodes.Add((ITransitionNode<T>)node);
                return unbound;
            });
        }
    }
}