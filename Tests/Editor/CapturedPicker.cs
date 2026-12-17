using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Core.Editor.SearchWindow;
using UnityEngine;

namespace RiseOn.Transition.Tests {
    // A captured transport is evidence of requests and callbacks, never of a shown popup.
    internal sealed class CapturedPicker<T> : IDisposable {
        private IDisposable ownership;
        internal int Opens { get; private set; }
        internal Rect Under { get; private set; }
        internal SearchChoice<T>[] Choices { get; private set; }
        private Action<T> picked;
        private Action canceled;
        private bool terminal;
        internal CapturedPicker() {
            ownership = PickerCapture<T>.Own((under, title, choices, select, cancel, mode, selected, search) => {
                Opens++;
                Assert.That(Opens, Is.EqualTo(1), "One logical request per leaf; no retry opening.");
                Assert.That(mode, Is.EqualTo(SearchWindowMode.DropDown));
                Under = under; Choices = choices.ToArray(); picked = select; canceled = cancel;
            });
            EditorResourcesAttribute.current?.Own(this);
        }
        internal void Select(T value) {
            if (ownership is null || terminal || picked is null) throw new InvalidOperationException("No live captured picker request.");
            terminal = true; picked(value);
        }
        internal void Cancel() {
            if (ownership is null || terminal || picked is null) throw new InvalidOperationException("No live captured picker request.");
            terminal = true; canceled?.Invoke();
        }
        public void Dispose() { ownership?.Dispose(); ownership = null; picked = null; canceled = null; }
    }
}