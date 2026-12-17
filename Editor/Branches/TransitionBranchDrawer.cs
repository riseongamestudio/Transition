using System;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a <see cref="TransitionBranch&lt;T, U&gt;"/> in place of Odin's reference header: a foldout titled with the path it follows, <typeparamref name="U"/> grayed out, and a + button adding a node on the object it reaches, as a target's row adds one; the path is picked when the branch is added, so it has no field of its own.<br/>
    /// The nodes follow as <see cref="SectionRows"/>.<br/>
    /// When the path cannot be followed, the title is red and an error says why: none picked, a member missing on the way (renamed or removed since), or an end of another type.
    /// </summary>
    [DrawerPriority(0, 0, 2001)]
    internal sealed class TransitionBranchDrawer<T, U> : OdinValueDrawer<TransitionBranch<T, U>>, IDisposable where T : class where U : class {
        private readonly TransitionInput input = new();
        public void Dispose() => input.Invalidate();

        private const float AddWidth = 18f;
        private const float TypeGap = 4f;

        private static readonly GUIContent typeText = new(typeof(U).GetNiceName(), typeof(U).FullName);
        private static readonly Color errorColor = new(1f, .4f, .35f);

        private static GUIStyle typeStyle;

        private readonly SectionRows list = new();

        protected override void DrawPropertyLayout(GUIContent label) {
            input.Update(Property);
            var path = ValueEntry.SmartValue.path;
            var error = FindError(path);

            DrawHeader(this, new GUIContent(string.IsNullOrEmpty(path) ? "None" : MemberAccess.GetDisplayName(path, typeof(T)), MemberAccess.GetFullName(path ?? string.Empty, typeof(T))), error is not null);

            if (SirenixEditorGUI.BeginFadeGroup(this, Property.State.Expanded)) {
                if (error is not null) HelpBoxUtility.Draw(error, MessageType.Error);

                var nodes = Property.Children[nameof(TransitionBranch<T, U>.nodes)].Children[0];
                list.Draw(nodes.Children.Count, i => nodes.Children[i].Draw(GUIContent.none), "No nodes.", TransitionAssetEditing.IsReadOnly(Property) ? null : MoveRequest(this), TransitionAssetEditing.IsReadOnly(Property) ? null : RemoveRequest(this), marksFirstRow: true);
            }

            SirenixEditorGUI.EndFadeGroup();

            static void DrawHeader(TransitionBranchDrawer<T, U> @this, GUIContent title, bool isBroken) {
                typeStyle ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, normal = { textColor = SirenixGUIStyles.LeftAlignedGreyLabel.normal.textColor } };

                var row = SectionRows.MarkFirstRow(EditorGUILayout.GetControlRect());
                var add = InspectorRects.Draw(row.TakeFromRight(Mathf.Min(AddWidth, Mathf.Max(0f, row.width))));
                row.width = Mathf.Max(0f, row.width - TypeGap);
                if (!TransitionAssetEditing.IsReadOnly(@this.Property) && Section.IconButton(add, SdfIconType.Plus, "Add a property or a branch")) ShowAdd(@this, add);

                if (isBroken) GUIHelper.PushContentColor(errorColor);
                TransitionHeaderUtils.Draw(@this.Property, row, title, typeText, typeStyle);
                if (isBroken) GUIHelper.PopContentColor();
            }

            static void ShowAdd(TransitionBranchDrawer<T, U> @this, Rect button) {
                var edit = @this.input.Capture(@this.Property);
                NodeUtils.ShowAdd(button, typeof(U), true, make => edit( () => NodeUtils.Add(@this.Property, value => (TransitionBranch<T, U>)value, make)));
            }

            static string FindError(string path) {
                if (string.IsNullOrEmpty(path)) return "No path is picked.";

                var hops = MemberAccess.FindPath(typeof(T), path);
                if (hops is null) return $"{typeof(T).GetNiceName()} has no single path \"{path}\" of reachable members with readable access; the branch is skipped. Two interfaces declaring a name need one picked.";
                if (hops[^1].ValueType() != typeof(U)) return $"{typeof(T).GetNiceName()}.{path} is {hops[^1].ValueType().GetNiceName()}, not {typeof(U).GetNiceName()}; the branch is skipped.";

                return null;
            }

            static Action<int, int> MoveRequest(TransitionBranchDrawer<T, U> @this) {
            var revision = @this.input.Revision;
            return (from, to) => {
                if (@this.input.CanEdit(@this.Property, revision)) Move(@this, from, to);
            };
            }

            static Action<int> RemoveRequest(TransitionBranchDrawer<T, U> @this) {
            var revision = @this.input.Revision;
            return index => {
                if (@this.input.CanEdit(@this.Property, revision)) Remove(@this, index);
            };
            }

            static void Move(TransitionBranchDrawer<T, U> @this, int from, int to) {
                @this.input.Run(@this.Property, () => NodeUtils.Move(@this.Property, value => ((TransitionBranch<T, U>)value).nodes, from, to));
            }

            static void Remove(TransitionBranchDrawer<T, U> @this, int index) {
                @this.input.Run(@this.Property, () => NodeUtils.Remove(@this.Property, value => ((TransitionBranch<T, U>)value).nodes, index));
            }
        }
    }
}