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
    /// Draws a <see cref="Transition"/> as a folding <see cref="Section"/> with its lifecycle Link and a separate Targets list. The Targets bar holds the preview slider and + button; its <see cref="SectionRows"/> meet the border.<br/>
    /// Its context menu, Odin's, saves or applies a preset.<br/>
    /// The slider shows only while a target has an object, and acts only while held: pressing it saves every member the transition writes, dragging applies <c>t</c>, and letting go sets every saved member back, as <see cref="TransitionPreview"/> does.<br/>
    /// Nothing is recorded for Undo.<br/>
    /// A target is added by dropping an object on the box, which asks which type to target it as: its own, a base class or an interface, or one of its components for a GameObject.<br/>
    /// The + button picks one in one drop-down: a GameObject beside the field, then the type to target it as; selecting the None row adds an empty entry, while canceling the picker adds nothing.
    /// </summary>
    internal sealed class TransitionDrawer : OdinValueDrawer<Transition>, IDefinesGenericMenuItems, IDisposable {
        private static readonly GUIContent previewTooltip = new(string.Empty, "Hold and drag to preview t from 0 (hidden) to 1 (shown). Letting go puts every object back as it was.");
        private static readonly Color dropFace = new(.3f, .6f, 1f, .1f);
        private static readonly Color dropOutline = new(.3f, .6f, 1f, 1f);

        private readonly SectionRows list = new();

        private bool isPreviewing;
        private float preview = 1f;
        private bool isDropHighlighted;

        private Rect headerRect;
        internal Action<Rect> pendingWindow;

        // Odin disposes drawers when their property setup or owning tree is disposed.
        public void Dispose() {
            EndPreview();
        }

        protected override void Initialize() {
            Section.Restore(Property, Property.State.Expanded);
            var targets = Property.Children[nameof(Transition.targets)].Children[0];
            Section.Restore(targets, targets.State.Expanded);
        }

        protected override void DrawPropertyLayout(GUIContent label) {
            OpenPendingWindow(this);
            var eventType = Event.current.type;
            var items = Property.Children[nameof(Transition.targets)].Children[0];
            if (Property.Parent?.ValueEntry.WeakSmartValue is AssignedTransition) {
                Property.Context.GetGlobal<Action<Rect>>("Transition.Add", (Action<Rect>)null).Value = button => ShowAdd(this, button);
                Property.Context.GetGlobal<Action<EventType, Rect>>("Transition.Drop", (Action<EventType, Rect>)null).Value = (kind, rect) => HandleDrop(this, kind, rect);
                DrawTargets(this, items);
                if (eventType is EventType.Repaint) headerRect = GUILayoutUtility.GetLastRect();
                return;
            }


            // The lifecycle setting belongs to the transition, outside its target-only list.
            var targetBox = default(Rect);
            var targetsVisible = false;
            using (var section = Section.Foldout(Property, label?.text ?? string.Empty, label?.tooltip)) {
                if (section.Open) {
                    TransitionLinkUtils.Draw(Property, nameof(Transition.link));
                    using (var targets = Section.Foldout(items, "Targets", buttons: 1, padded: false, barValue: true, showArrow: items.Children.Count > 0)) {
                        DrawPreview(this, targets.BarValue, CanPreview(this));
                        if (targets.Button(0, SdfIconType.Plus, "Add a target")) ShowAdd(this, targets.ButtonRect(0));
                        if (targets.Open) DrawTargets(this, items);
                    }
                    targetBox = GUILayoutUtility.GetLastRect();
                    targetsVisible = true;
                } else if (isPreviewing) EndPreview();
            }

            var box = GUILayoutUtility.GetLastRect();
            if (eventType is EventType.Repaint) headerRect = InspectorRects.Draw(new Rect(box.x, box.y, box.width, Section.Height));

            // A folded transition still accepts drops on its header; an open one accepts them only in Targets.
            HandleDrop(this, eventType, targetsVisible ? targetBox : box);

            static void DrawTargets(TransitionDrawer @this, InspectorProperty items) {
                @this.list.Draw(items.Children.Count, i => items.Children[i].Draw(GUIContent.none), "Drop objects here, or press + to add a target.", (from, to) => Move(@this, from, to), (index) => Remove(@this, index), marksFirstRow: true);
            }

            // Only a target with an object has anything to show.
            static bool CanPreview(TransitionDrawer @this) {
                for (var i = 0; i < @this.ValueEntry.ValueCount; i++) {
                    if (@this.ValueEntry.Values[i]?.targets.OfType<IUntypedTarget>().Any(target => target.Object) is true) return true;
                }

                return false;
            }

            // The control ID is taken whether the slider shows or not, so a field drawn after the header keeps its own ID while objects come and go.
            static void DrawPreview(TransitionDrawer @this, Rect rect, bool canPreview) {
                var id = GUIUtility.GetControlID(FocusType.Passive, rect);
                var current = Event.current;
                if (!canPreview) {
                    if (@this.isPreviewing) @this.EndPreview();
                    return;
                }

                switch (current.GetTypeForControl(id)) {
                    case EventType.MouseDown when current.button is 0 && rect.Contains(current.mousePosition):
                        GUIUtility.hotControl = id;
                        @this.isPreviewing = true;
                        BeginPreview(@this);
                        Apply(@this, ToT(current.mousePosition.x, rect));
                        current.Use();
                        break;
                    case EventType.MouseDrag when GUIUtility.hotControl == id:
                        Apply(@this, ToT(current.mousePosition.x, rect));
                        current.Use();
                        break;
                    case EventType.MouseUp when GUIUtility.hotControl == id:
                        GUIUtility.hotControl = 0;
                        @this.EndPreview();
                        current.Use();
                        break;
                    case EventType.Layout or EventType.Repaint when @this.isPreviewing && GUIUtility.hotControl != id:
                        // The slider lost the pointer without a release reaching it, such as when another window took the focus.
                        @this.EndPreview();
                        break;
                }

                // Drawn in every event, as it takes a control ID: drawn only on repaint, it would shift the ID of every control after it between events,
                // so none of them would keep the focus or the press it took. What it would act on is used up above, so it only shows the value.
                GUI.HorizontalSlider(rect, @this.isPreviewing ? @this.preview : 1f, 0f, 1f);
                if (current.type is EventType.Repaint) GUI.Label(rect, previewTooltip);

                static float ToT(float x, Rect rect) {
                    return Mathf.Clamp01((x - rect.x) / rect.width);
                }
            }

            // Every selected value at once, as each writes its own objects.
            static void BeginPreview(TransitionDrawer @this) {
                var transitions = Enumerable.Range(0, @this.ValueEntry.ValueCount).Select(i => @this.ValueEntry.Values[i]).Where(transition => transition is not null).ToList();
                var writes = new List<(object Instance, MemberInfo Member)>();
                foreach (var target in transitions.SelectMany(transition => transition.targets).OfType<IUntypedTarget>()) target.ListWrites(writes);

                TransitionPreview.Begin(@this, t => {
                    foreach (var transition in transitions) transition.Apply(t);
                }, writes, transitions);
            }

            static void Apply(TransitionDrawer @this, float t) {
                @this.preview = t;
                TransitionPreview.Apply(@this, t);
            }

            // The GameObject and the type the new target targets, or Null first, for a target to set up later; closing the window adds nothing.
            static void ShowAdd(TransitionDrawer @this, Rect button) {
                var choices = TargetTypeUtils.ListHierarchyChoices(@this.Property.Tree.WeakTargets[0] as Object)
                    .Select(choice => new SearchChoice<(Object Holder, Type Type)?>(choice.Path, choice.Value, choice.DisabledReason, choice.Icon, choice.LabelSearch, choice.FolderIcon))
                    .Prepend(SearchChoice<(Object Holder, Type Type)?>.None());
                ChoiceSearchWindow.Open(button, "Target", choices, ((Object Holder, Type Type)? choice) => @this.Run(() => Add(@this, choice?.Holder, choice?.Type)));
            }

            // As SerObject lists take drops: only when nothing inside took the drag, over the whole box, outlined while it hovers.
            static void HandleDrop(TransitionDrawer @this, EventType eventType, Rect rect) {
                if (eventType is EventType.Repaint && @this.isDropHighlighted) {
                    // Rounded as the section's box, on the pixel grid as its border is.
                    @this.isDropHighlighted = false;
                    var shape = InspectorRects.Draw(rect);
                    GUI.DrawTexture(shape, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, dropFace, 0f, Section.Radius);
                    GUI.DrawTexture(shape, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, dropOutline, 1f, Section.Radius);
                    return;
                }

                if (eventType is not (EventType.DragUpdated or EventType.DragPerform) || Event.current.type is EventType.Used) return;
                if (!InspectorRects.Draw(rect).Contains(Event.current.mousePosition) || DragAndDrop.objectReferences.Length is 0) return;

                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (eventType is EventType.DragPerform) {
                    DragAndDrop.AcceptDrag();
                    ShowTypes(@this, InspectorRects.Draw(new Rect(rect.x, Event.current.mousePosition.y, rect.width, EditorGUIUtility.singleLineHeight)), DragAndDrop.objectReferences);
                } else {
                    @this.isDropHighlighted = true;
                }

                Event.current.Use();
            }

            // One window for every object, each in a folder of its own name when there are several; each pick adds one target.
            static void ShowTypes(TransitionDrawer @this, Rect under, Object[] sources) {
                var choices = sources.Where(source => source).SelectMany(source => TargetTypeUtils.ListChoices(source, sources.Length is > 1 ? $"{source.name}/" : string.Empty));
                ChoiceSearchWindow.Open(under, "Target As", choices, ((Object Holder, Type Type) choice) => @this.Run(() => Add(@this, choice.Holder, choice.Type)));
            }

            // A null type adds a None target.


            // A window asked for outside any drawing, such as from a menu, opens on the next layout under the header.
            static void OpenPendingWindow(TransitionDrawer @this) {
                if (@this.pendingWindow is null || Event.current.type is not EventType.Layout) return;

                var open = @this.pendingWindow;
                @this.pendingWindow = null;
                open(@this.headerRect);
            }

            static void Move(TransitionDrawer @this, int from, int to) {
                NodeUtils.Run(@this.Property, () => {
                    TransitionGraphEditing.Prepare(@this.Property, "Move Transition Target");
                    for (var i = 0; i < @this.ValueEntry.ValueCount; i++) {
                        if (@this.ValueEntry.Values[i] is not { } value) continue;
                        var targets = value.targets;
                        if (from >= targets.Count || to >= targets.Count) continue;

                        var target = targets[from];
                        targets.RemoveAt(from);
                        targets.Insert(to, target);
                    }

                    @this.ValueEntry.Values.ForceMarkDirty();
                });
            }

            static void Remove(TransitionDrawer @this, int index) {
                NodeUtils.Run(@this.Property, () => {
                    TransitionGraphEditing.Prepare(@this.Property, "Remove Transition Target");
                    for (var i = 0; i < @this.ValueEntry.ValueCount; i++) {
                        if (@this.ValueEntry.Values[i] is not { } value) continue;
                        var targets = value.targets;
                        if (index >= targets.Count) continue;

                        targets.RemoveAt(index);
                    }

                    @this.ValueEntry.Values.ForceMarkDirty();
                });
            }
        }

        // Every object goes back to exactly how it was before the preview, whatever t = 1 would give.
        private void EndPreview() {
            isPreviewing = false;
            TransitionPreview.End(this);
        }

        // Into Odin's context menu of the field, which takes the right click before any drawer of it sees one.
        public void PopulateGenericMenu(InspectorProperty property, GenericMenu menu) {
            menu.AddItem(new GUIContent("Save as Preset"), false, () => {
                var preset = ScriptableObject.CreateInstance<TransitionPreset>();
                foreach (var target in ValueEntry.SmartValue.targets) preset.transition.targets.Add(PresetUtils.CopyRole(target));
                PresetUtils.Save(preset, Property.NiceName);
            });

            // The presets of the project and its packages, in a window under the header, empty when there is none.
            menu.AddItem(new GUIContent("Apply Preset"), false, () => {
                pendingWindow = rect => {
                    var choices = PresetUtils.Find<TransitionPreset>().Select(preset => new SearchChoice<TransitionPreset>(preset.name, preset));
                    ChoiceSearchWindow.Open(rect, "Preset", choices, (TransitionPreset preset) => Run(() => Apply(this, preset)));
                };
                InternalEditorUtility.RepaintAllViews();
            });

            // The preset's roles replace every target, each without an object until one is dropped in.

        }

        // Selections and menu items run outside any drawing; the change waits for the Inspector's next repaint, made to happen now.
        private void Run(Action action) {
            Property.Tree.DelayActionUntilRepaint(action);
            InternalEditorUtility.RepaintAllViews();
        }
        internal static void Add(TransitionDrawer @this, Object holder, Type type) {
            var mapped = TransitionFieldDrawing.MapSelection(@this.Property, holder, type);
            if (mapped is null) return;
            TransitionGraphEditing.Prepare(@this.Property, "Add Transition Target");
            for (var i = 0; i < @this.ValueEntry.ValueCount; i++) @this.ValueEntry.Values[i]?.targets.Add(type is null ? null : TargetTypeUtils.Create(type, mapped[i]));

            @this.ValueEntry.Values.ForceMarkDirty();
            @this.Property.State.Expanded = true;
            @this.Property.Children[nameof(Transition.targets)].Children[0].State.Expanded = true;
        }
        internal static void Apply(TransitionDrawer @this, TransitionPreset preset) {
            var roles = PresetUtils.Copy(preset.transition);
            for (var i = 0; i < roles.targets.Count; i++) roles.targets[i] = PresetUtils.CopyRole(roles.targets[i]);
            var mapped = TransitionAssignment.PreflightValues(@this.Property, roles);
            if (mapped is null) return;
            TransitionAssetEditing.AssignValues(@this.Property, $"Apply {preset.name}", index => {
                var transition = (Transition)mapped[index];
                transition.link = @this.ValueEntry.Values[index].link;
                return transition;
            });
        }
    }
}