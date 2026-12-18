using System;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a <see cref="TransitionTarget&lt;T&gt;"/> in place of Odin's reference header: one row laid out as any field row, a foldout and the label in the label column, the label showing the object's name grayed out while empty, then the object in the value column and a + button that adds a node: a property writing one of the members of <typeparamref name="T"/> worth writing, or a branch reaching another object from it, as <see cref="NodeUtils.ShowAdd"/> picks it.<br/>
    /// The nodes follow as <see cref="SectionRows"/>, with no header of their own: the row is theirs.<br/>
    /// Its context menu changes <typeparamref name="T"/>, which drops the nodes, as they were set up for the type it had, and saves or applies a preset.
    /// </summary>
    [DrawerPriority(0, 0, 2001)]
    internal sealed class TransitionTargetDrawer<T> : OdinValueDrawer<TransitionTarget<T>>, IDefinesGenericMenuItems, IDisposable where T : class {
        private readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();

        private const float AddWidth = 18f;

        private static GUIStyle placeholderStyle;

        private readonly SectionRows list = new();

        private Rect headerRect;
        private Action<Rect> pendingWindow;

        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            DrawHeader(this);
            OpenPendingWindow(this);

            if (SirenixEditorGUI.BeginFadeGroup(this, Property.State.Expanded)) {
                // The row keeps a margin of 2 below it; this makes it the item's padding, so the nodes sit as far from the row as from the item's edges.
                GUILayout.Space(1f);
                var nodes = Property.Children[nameof(TransitionTarget<T>.nodes)].Children[0];
                list.Draw(nodes.Children.Count, i => nodes.Children[i].Draw(GUIContent.none), "Press + to add a property or a branch.", MoveRequest(this), RemoveRequest(this), marksFirstRow: true);
            }

            SirenixEditorGUI.EndFadeGroup();

            // Laid out as any field row: the foldout and the label in the label column, the object and the + button in the value column.
            // The label and the object are drawn by hand into their rects, inside Unity's property scope, which draws their prefab override marks.
            static void DrawHeader(TransitionTargetDrawer<T> @this) {
                var row = EditorGUILayout.GetControlRect();
                var value = SectionRows.MarkFirstRow(row, out var prefix);
                var add = InspectorRects.Draw(value.TakeFromRight(AddWidth));
                prefix = InspectorRects.Draw(prefix);
                if (Event.current.type is EventType.Repaint) @this.headerRect = row;

                GUIHelper.PushIndentLevel(0);
                var wasExpanded = @this.Property.State.Expanded;
                var alt = Event.current.alt;
                @this.Property.State.Expanded = SirenixEditorGUI.Foldout(ref prefix, GUIUtility.GetControlID(FocusType.Passive, prefix), GUIContent.none, @this.Property.State.Expanded, false);
                if (alt && wasExpanded != @this.Property.State.Expanded) Section.SetExpandedRecursively(@this.Property, @this.Property.State.Expanded);
                DrawLabel(@this, prefix);
                DrawObject(@this, value.SubXMax(2f));
                if (Section.IconButton(add, SdfIconType.Plus, "Add a property or a branch")) ShowAdd(@this, add);
                GUIHelper.PopIndentLevel();
            }

            static void DrawLabel(TransitionTargetDrawer<T> @this, Rect rect) {
                var label = @this.Property.Children[nameof(TransitionTarget<T>.label)];
                var serialized = FindSerialized(label);
                if (serialized is not null) EditorGUI.BeginProperty(rect, GUIContent.none, serialized);

                // Named after the property, so the placeholder knows when the field is being typed in.
                var controlName = label.Path;
                EditorGUI.BeginChangeCheck();
                GUI.SetNextControlName(controlName);
                var mixed = EditorGUI.showMixedValue;
                EditorGUI.showMixedValue = Enumerable.Range(0, label.ValueEntry.ValueCount).Select(i => label.ValueEntry.WeakValues[i]).Distinct().Skip(1).Any();
                var text = EditorGUI.TextField(rect, (string)label.ValueEntry.WeakSmartValue);
                if (EditorGUI.EndChangeCheck()) @this.input.Run(@this.Property, () => {
                    TransitionGraphEditing.Prepare(@this.Property, "Change Transition Label");
                    for (var i = 0; i < label.ValueEntry.ValueCount; i++) label.ValueEntry.WeakValues[i] = text;
                    label.ValueEntry.WeakValues.ForceMarkDirty();
                    label.ValueEntry.ApplyChanges();
                    @this.Property.Tree.ApplyChanges();
                });
                EditorGUI.showMixedValue = mixed;

                if (serialized is not null) EditorGUI.EndProperty();
                if (!string.IsNullOrEmpty(text) || Event.current.type is not EventType.Repaint || GUI.GetNameOfFocusedControl() == controlName) return;

                // The object's name, grayed out in the empty field while it is not typed in: an empty label leaves the target named after its object.
                var source = ((IUntypedTarget)@this.ValueEntry.SmartValue).Object;
                placeholderStyle ??= new GUIStyle(EditorStyles.textField) { normal = { background = null, textColor = SirenixGUIStyles.LeftAlignedGreyLabel.normal.textColor } };
                placeholderStyle.Draw(rect, new GUIContent(source ? source.name : "None"), false, false, false, false);
            }

            // The object, named as T, in Unity's property scope, which draws its prefab override mark.
            static void DrawObject(TransitionTargetDrawer<T> @this, Rect rect) {
                var target = @this.Property.Children[nameof(TransitionTarget<T>.target)];
                var serialized = FindSerialized(target);
                if (serialized is not null) EditorGUI.BeginProperty(rect, GUIContent.none, serialized);

                var mixed = EditorGUI.showMixedValue;
                EditorGUI.showMixedValue = @this.SelectedValues().Select(value => value is null ? null : ((IUntypedTarget)value).Object).Distinct().Skip(1).Any();
                Action<UnityEngine.Object[]> onPicked = ObjectPicked(@this);
                if (TargetFieldUtils.Draw<T>(rect, ((IUntypedTarget)@this.ValueEntry.SmartValue).Object, out var mapped, property: @this.Property, onPicked: onPicked)) {
                    if (mapped is not null) @this.input.Run(@this.Property, () => TransitionAssetEditing.AssignValues(@this.Property, "Change Transition Target", index => {
                        var copy = PresetUtils.Copy(@this.ValueEntry.Values[index]);
                        ((IUntypedTarget)copy).Object = mapped[index];
                        return copy;
                    }));
                }

                EditorGUI.showMixedValue = mixed;
                if (serialized is not null) EditorGUI.EndProperty();
            }

            static SerializedProperty FindSerialized(InspectorProperty property) {
                return property.Tree.UnitySerializedObject?.FindProperty(property.UnityPropertyPath);
            }

            // The node to add, or None first, for a node to set up later; closing the window adds nothing.
            static void ShowAdd(TransitionTargetDrawer<T> @this, Rect button) {
                var edit = @this.input.Capture(@this.Property);
                NodeUtils.ShowAdd(button, typeof(T), true, make => edit( () => NodeUtils.Add(@this.Property, value => (TransitionTarget<T>)value, make)));
            }

            static void OpenPendingWindow(TransitionTargetDrawer<T> @this) {
                if (@this.pendingWindow is null || Event.current.type is not EventType.Layout) return;

                var open = @this.pendingWindow;
                @this.pendingWindow = null;
                open(@this.headerRect);
            }

            static Action<int, int> MoveRequest(TransitionTargetDrawer<T> @this) {
            var revision = @this.input.Revision;
            return (from, to) => {
                if (@this.input.CanEdit(@this.Property, revision)) Move(@this, from, to);
            };
            }

            static Action<int> RemoveRequest(TransitionTargetDrawer<T> @this) {
            var revision = @this.input.Revision;
            return index => {
                if (@this.input.CanEdit(@this.Property, revision)) Remove(@this, index);
            };
            }

            static void Move(TransitionTargetDrawer<T> @this, int from, int to) {
                @this.input.Run(@this.Property, () => NodeUtils.Move(@this.Property, value => ((TransitionTarget<T>)value).nodes, from, to));
            }

            static void Remove(TransitionTargetDrawer<T> @this, int index) {
                @this.input.Run(@this.Property, () => NodeUtils.Remove(@this.Property, value => ((TransitionTarget<T>)value).nodes, index));
            }
        }

        internal static Action<UnityEngine.Object[]> ObjectPicked(TransitionTargetDrawer<T> @this) {
            var edit = @this.input.Capture(@this.Property);
            return values => edit( () => TransitionAssetEditing.AssignValues(@this.Property, "Change Transition Target", index => {
            var copy = PresetUtils.Copy(@this.ValueEntry.Values[index]);
            ((IUntypedTarget)copy).Object = values[index];
            return copy;
        }));
        }

        private System.Collections.Generic.IEnumerable<TransitionTarget<T>> SelectedValues() => Enumerable.Range(0, ValueEntry.ValueCount).Select(index => ValueEntry.Values[index]);

        internal bool ChangeType(Type type, UnityEngine.Object chosen, bool retain) {
            var previous = SelectedValues().ToArray();
            var holders = TransitionFieldDrawing.MapSelection(Property, chosen, type);
            if (holders is null) return false;
            if (holders.Any(holder => !holder || !type.IsInstanceOfType(holder))) return false;
            if (previous.Select((value, index) => ((ITransitionTarget)value).TargetType == type && ((IUntypedTarget)value).Object == holders[index]).All(current => current)) return false;
            if (retain && previous.Any(value => TargetTypeUtils.FindLost(value, type).Count is > 0)) {
                Debug.LogWarning("Cannot replace transition type: nodes no longer fit the selected type. Selection was not changed.");
                return false;
            }
            var lost = retain ? 0 : previous.Sum(value => ((IUntypedTarget)value).Nodes.Cast<object>().Count());
            if (!TransitionAssetEditing.ConfirmTypeChange(previous.Select(value => ((ITransitionTarget)value).TargetType), type, lost)) return false;
            TransitionAssetEditing.AssignValues(Property, retain ? "Replace Transition Type" : "Change Transition Type",
                index => retain ? TargetTypeUtils.Retarget(previous[index], type, holders[index], out _) : TargetTypeUtils.Create(type, holders[index]));
            return true;
        }

        public void PopulateGenericMenu(InspectorProperty property, GenericMenu genericMenu) {
            // Both pick among the types of the object, so they need one, and one target to work them out from.
            var source = ((IUntypedTarget)ValueEntry.SmartValue).Object;
            var canPick = SelectedValues().All(value => value is not null && ((IUntypedTarget)value).Object);
            AddItem(genericMenu, "Change Type", canPick, () => Request(this, (under) => ShowChangeType(this, under)));
            AddItem(genericMenu, "Replace Type", canPick, () => Request(this, (under) => ShowReplaceType(this, under)));

            genericMenu.AddItem(new GUIContent("Save as Preset"), false, () => {
                var preset = ScriptableObject.CreateInstance<TransitionTargetPreset>();
                preset.target = PresetUtils.CopyRole(ValueEntry.SmartValue);
                PresetUtils.Save(preset, string.IsNullOrEmpty(preset.target.Label) ? typeof(T).Name : preset.target.Label);
            });

            genericMenu.AddItem(new GUIContent("Apply Preset"), false, () => Request(this, (under) => ShowPresets(this, under)));

            static void AddItem(GenericMenu genericMenu, string text, bool isEnabled, GenericMenu.MenuFunction run) {
                if (isEnabled) genericMenu.AddItem(new GUIContent(text), false, run);
                else genericMenu.AddDisabledItem(new GUIContent(text));
            }

            // A window asked for by a menu item, which runs outside any drawing, opens on the next layout under the row.
            static void Request(TransitionTargetDrawer<T> @this, Action<Rect> window) {
                @this.pendingWindow = window;
                InternalEditorUtility.RepaintAllViews();
            }

            static void ShowChangeType(TransitionTargetDrawer<T> @this, Rect under) => ShowType(@this, under, false);
            static void ShowReplaceType(TransitionTargetDrawer<T> @this, Rect under) => ShowType(@this, under, true);

            static void ShowType(TransitionTargetDrawer<T> @this, Rect under, bool retain) {
                var source = ((IUntypedTarget)@this.ValueEntry.SmartValue).Object;
                if (!source) return;
                var choices = (retain ? TargetTypeUtils.ListReplaceChoices(@this.ValueEntry.SmartValue) : TargetTypeUtils.ListChoices(source is Component component ? component.gameObject : source, string.Empty))
                    .Select(choice => new SearchChoice<(UnityEngine.Object Holder, Type Type)>(choice.Path, choice.Value,
                        Reason(@this, choice.Value, retain), choice.Icon, choice.LabelSearch, choice.FolderIcon));
                var edit = @this.input.Capture(@this.Property);
                PickerOpening.Open(under, retain ? "Replace Type" : "Change Type", choices, choice => edit( () => {
                    @this.ChangeType(choice.Type, choice.Holder, retain);
                }));
            }

            static string Reason(TransitionTargetDrawer<T> @this, (UnityEngine.Object Holder, Type Type) choice, bool retain) {
                var values = @this.SelectedValues().ToArray();
                var current = true;
                for (var i = 0; i < values.Length; i++) {
                    var value = values[i];
                    var mapped = TransitionFieldDrawing.MapTarget(@this.Property.Tree.WeakTargets[0] as UnityEngine.Object, @this.Property.Tree.WeakTargets[i] as UnityEngine.Object, choice.Holder);
                    if (value is null || !mapped || !choice.Type.IsInstanceOfType(mapped)) return "No corresponding target in every selected object";
                    if (retain && TargetTypeUtils.FindLost(value, choice.Type) is { Count: > 0 } lost) return $"loses {string.Join(", ", lost)}";
                    current &= choice.Type == ((ITransitionTarget)value).TargetType && mapped == ((IUntypedTarget)value).Object;
                }
                return current ? "current" : null;
            }

            // The presets set up for T or a type T derives from, of the project and its packages; empty when there is none.
            static void ShowPresets(TransitionTargetDrawer<T> @this, Rect under) {
                var choices = PresetUtils.Find<TransitionTargetPreset>()
                    .Where(preset => preset.target is not null && preset.target.TargetType.IsAssignableFrom(typeof(T)))
                    .Select(preset => new SearchChoice<TransitionTargetPreset>(preset.name, preset));
                var edit = @this.input.Capture(@this.Property);
                PickerOpening.Open(under, "Preset", choices, (TransitionTargetPreset preset) => edit( () => Apply(@this, preset)));

                // The preset's nodes replace the target's; set up for T or a base of it, they take a T as they are.
                static void Apply(TransitionTargetDrawer<T> @this, TransitionTargetPreset preset) {
                    var mapped = TransitionAssignment.PreflightValues(@this.Property, PresetUtils.CopyRole(preset.target));
                    if (mapped is null) return;
                    TransitionAssetEditing.AssignValues(@this.Property, $"Apply {preset.name}", index => {
                        var target = PresetUtils.Copy(@this.ValueEntry.Values[index]);
                        target.nodes.Clear();
                        foreach (var node in ((IUntypedTarget)mapped[index]).Nodes) target.nodes.Add((ITransitionNode<T>)node);
                        return target;
                    });
                }
            }
        }
    }
}