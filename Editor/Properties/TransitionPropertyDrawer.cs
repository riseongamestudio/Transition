using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Draws a <see cref="TransitionProperty&lt;T, V&gt;"/> in place of Odin's reference header: a foldout titled with the member it writes, <typeparamref name="V"/> grayed out at the end of the row, then its fields; the member is picked when the property is added, so it has no field of its own.<br/>
    /// When the member cannot be written, the title is red and an error says why: none picked, not exactly one of that name on <typeparamref name="T"/> (renamed or removed since, or declared by two interfaces), or one of another type.
    /// </summary>
    [DrawerPriority(0, 0, 2001)]
    internal sealed class TransitionPropertyDrawer<T, V> : OdinValueDrawer<TransitionProperty<T, V>> where T : class {
        private static readonly GUIContent typeText = new(typeof(V).GetNiceName(), typeof(V).FullName);
        private static readonly Color errorColor = new(1f, .4f, .35f);

        private static GUIStyle typeStyle;

        protected override void DrawPropertyLayout(GUIContent label) {
            var member = ValueEntry.SmartValue.member;
            var error = FindError(member);

            DrawHeader(this, new GUIContent(string.IsNullOrEmpty(member) ? "None" : MemberAccess.GetDisplayName(member, typeof(T)), MemberAccess.GetFullName(member ?? string.Empty, typeof(T))), error is not null);

            // Not indented: the item already sets its fields apart, starting them under the middle of its handle.
            if (SirenixEditorGUI.BeginFadeGroup(this, Property.State.Expanded)) {
                if (error is not null) HelpBoxUtility.Draw(error, MessageType.Error);

                foreach (var child in Property.Children) child.Draw();
            }

            SirenixEditorGUI.EndFadeGroup();

            static void DrawHeader(TransitionPropertyDrawer<T, V> @this, GUIContent title, bool isBroken) {
                typeStyle ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, normal = { textColor = SirenixGUIStyles.LeftAlignedGreyLabel.normal.textColor } };

                var row = SectionRows.MarkFirstRow(EditorGUILayout.GetControlRect());

                if (isBroken) GUIHelper.PushContentColor(errorColor);
                TransitionHeaderUtils.Draw(@this.Property, row, title, typeText, typeStyle);
                if (isBroken) GUIHelper.PopContentColor();
            }

            static string FindError(string member) {
                if (string.IsNullOrEmpty(member)) return "No member is picked.";

                var found = MemberAccess.Find(typeof(T), member);
                if (found is null) return $"{typeof(T).GetNiceName()} has no single reachable member \"{member}\" with readable and writable access; it is skipped. Two interfaces declaring the name need one picked.";
                if (found.ValueType() != typeof(V)) return $"{typeof(T).GetNiceName()}.{member} is {found.ValueType().GetNiceName()}, not {typeof(V).GetNiceName()}; it is skipped.";

                return null;
            }
        }
    }
}