using System;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// A field and a reserved button cell on its first line, keeping the field's width and the row's spacing while the button comes and goes.
    /// </summary>
    internal static class ButtonRowUtils {
        // A group takes the least of its members' margins, so the button needs the field's margins above and below.
        private static GUIStyle cell;

        public static GUIStyle Cell => cell ??= new GUIStyle { margin = new RectOffset(0, 0, EditorStyles.textField.margin.top, EditorStyles.textField.margin.bottom) };

        public static void Draw(Action drawField, Action<Rect> drawButton) {
            var cell = Cell;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical();
            drawField();
            EditorGUILayout.EndVertical();
            var rect = GUILayoutUtility.GetRect(Section.ButtonWidth, EditorGUIUtility.singleLineHeight, cell, GUILayout.Width(Section.ButtonWidth), GUILayout.ExpandWidth(false));
            drawButton?.Invoke(rect);
            EditorGUILayout.EndHorizontal();
        }
    }
}