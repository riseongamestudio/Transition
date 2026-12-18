using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Core.Editor.SearchWindow;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseOn.Transition.Tests {
    // This is a hosted production visual tree, not proof of dropdown geometry or native close/focus.
    internal sealed class SinglePickerPanel : IDisposable {
        internal ChoiceSearchWindow Controller { get; private set; }
        internal EditorWindow Host { get; private set; }
        private readonly HashSet<EditorWindow> before;
        private bool disposed;

        internal SinglePickerPanel(ChoiceSearchWindow controller, int width) {
            before = Resources.FindObjectsOfTypeAll<EditorWindow>().Where(value => value != controller).ToHashSet();
            Controller = controller;
            EditorResourcesAttribute.current?.Own(this);
            Host = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<PickerPanelHost>());
            Host.position = new Rect(40, 100, width, 260);
        }

        internal void Show() {
            Invoke(Controller, "RegisterSections");
            Invoke(Controller, "Build");
            Invoke(Controller, "CreateGUI");
            Controller.rootVisualElement.style.flexGrow = 1;
            Host.rootVisualElement.Add(Controller.rootVisualElement);
            Host.ShowUtility();
            AssertOwned();
        }

        internal static SinglePickerPanel Members<T>(int width, IEnumerable<SearchChoice<T>> choices) {
            var controller = ScriptableObject.CreateInstance<Editor.MemberSearchWindow>();
            var panel = new SinglePickerPanel(controller, width);
            try {
                typeof(Editor.MemberSearchWindow).GetMethod("Prepare", BindingFlags.Instance | BindingFlags.NonPublic).MakeGenericMethod(typeof(T)).Invoke(controller, new object[] { "Members", choices });
                Set(controller, "onItemSelected", (Action<SearchNode>)(_ => { }));
                panel.Show(); return panel;
            } catch { panel.Dispose(); throw; }
        }

        internal static SinglePickerPanel Choices<T>(int width, IEnumerable<SearchChoice<T>> choices, Action<T> picked) {
            var controller = ScriptableObject.CreateInstance<ChoiceSearchWindow>();
            var panel = new SinglePickerPanel(controller, width);
            try {
                typeof(ChoiceSearchWindow).GetMethod("Prepare", BindingFlags.Instance | BindingFlags.NonPublic).MakeGenericMethod(typeof(T)).Invoke(controller, new object[] { "Target As", choices });
                Set(controller, "onItemSelected", (Action<SearchNode>)(node => {
                    picked(node.Data is T value ? value : default);
                    // Retain the row for the release half of the actual panel click.
                    Invoke(controller, "KeepOpen");
                }));
                panel.Show(); return panel;
            } catch { panel.Dispose(); throw; }
        }

        internal void AssertOwned() {
            var created = Resources.FindObjectsOfTypeAll<EditorWindow>().Where(value => !before.Contains(value)).ToArray();
            Assert.That(created, Is.EquivalentTo(new[] { Controller, Host }), "Exactly one unshown controller and one shown native host are owned.");
            Assert.That(Get(Controller, "listWindow"), Is.Null, "The native dropdown list transport is never constructed.");
            Assert.That(Controller.rootVisualElement.panel, Is.SameAs(Host.rootVisualElement.panel));
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            try { if (Host) Host.Close(); }
            finally {
                if (Controller) {
                    // Avoid the Window-mode size store and deferred click cancellation on this unshown controller.
                    Invoke(Controller, "ReleaseScheduled", Controller.rootVisualElement);
                    Set(Controller, "mode", SearchWindowMode.DropDown);
                    Set(Controller, "isClosing", true);
                    UnityEngine.Object.DestroyImmediate(Controller);
                }
            }
        }

        internal static object Get(SearchWindow value, string name) => typeof(SearchWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);
        internal static void Set(SearchWindow value, string name, object data) => typeof(SearchWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(value, data);
        internal static void Invoke(SearchWindow value, string name, params object[] args) {
            var type = value.GetType(); MethodInfo method = null;
            while (type != null && method is null) { method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); type = type.BaseType; }
            if (method is null) throw new MissingMethodException(name);
            method.Invoke(value, args);
        }
    }
    internal sealed class PickerPanelHost : EditorWindow { }
}