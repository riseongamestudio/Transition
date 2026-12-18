using System;
using System.Collections.Generic;
using RiseOn.Core;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {
    // The default adapters preserve the real picker, native field and confirmation routes.
    internal static class PickerOpening {
        internal static ChoiceSearchWindow Open<T>(Rect under, string title, IEnumerable<SearchChoice<T>> choices, Action<T> picked,
                Action onCanceled = null, SearchWindowMode mode = SearchWindowMode.DropDown, object selected = null, bool search = true) {
#if UNITY_INCLUDE_TESTS
            if (PickerCapture<T>.Current is { } capture) {
                capture(under, title, choices, picked, onCanceled, mode, selected, search);
                return null;
            }
#endif
            return ChoiceSearchWindow.Open(under, title, choices, picked, onCanceled, mode, selected, search);
        }

        internal static void GenericType(Rect under, Type baseType, AllowGenericsAttribute rule, Action<Type> picked, string title) {
#if UNITY_INCLUDE_TESTS
            if (GenericTypeCapture.Current is { } capture) {
                capture(under, baseType, rule, picked, title);
                return;
            }
#endif
            GenericTypePicker.Pick(under, baseType, rule, picked, title);
        }

        internal static TransitionSingle CreateSingle(Type type) {
#if UNITY_INCLUDE_TESTS
            if (AssetCreationCapture.Current is { } capture) return capture(type);
#endif
            return TransitionAssetEditing.CreateSingle(type);
        }

        internal static Object NativeField(Rect rect, Object current) {
#if UNITY_INCLUDE_TESTS
            if (NativeFieldCapture.Current is { } capture) return capture(rect, current);
#endif
            return SirenixEditorFields.UnityObjectField(rect, current, typeof(Object), true);
        }

        internal static Object AssetNativeField(Rect rect, Object current, Type type) {
#if UNITY_INCLUDE_TESTS
            if (AssetNativeFieldCapture.Current is { } capture) return capture(rect, current, type);
#endif
            return EditorGUI.ObjectField(rect, current, type, true);
        }

        internal static bool Confirm(string title, string message) {
#if UNITY_INCLUDE_TESTS
            if (ConfirmationCapture.Current is { } capture) return capture(title, message);
#endif
            return EditorUtility.DisplayDialog(title, message, "Change type", "Cancel");
        }
    }

#if UNITY_INCLUDE_TESTS
    internal delegate void CapturePicker<T>(Rect under, string title, IEnumerable<SearchChoice<T>> choices, Action<T> picked,
        Action canceled, SearchWindowMode mode, object selected, bool search);

    // One owner per transport slot. Overlap fails before altering the current owner.
    internal sealed class CaptureSlot<T> : IDisposable where T : class {
        internal static T Current { get; private set; }
        private bool disposed;
        internal CaptureSlot(T callback) {
            if (callback is null) throw new ArgumentNullException(nameof(callback));
            if (Current != null) throw new InvalidOperationException("Picker transport already has an owner.");
            Current = callback;
        }
        public void Dispose() {
            if (disposed) return;
            disposed = true;
            Current = null;
        }
    }

    internal static class PickerCapture<T> {
        internal static CapturePicker<T> Current => CaptureSlot<CapturePicker<T>>.Current;
        internal static IDisposable Own(CapturePicker<T> capture) => new CaptureSlot<CapturePicker<T>>(capture);
    }
    internal static class GenericTypeCapture {
        internal static Action<Rect, Type, AllowGenericsAttribute, Action<Type>, string> Current => CaptureSlot<Action<Rect, Type, AllowGenericsAttribute, Action<Type>, string>>.Current;
        internal static IDisposable Own(Action<Rect, Type, AllowGenericsAttribute, Action<Type>, string> capture) => new CaptureSlot<Action<Rect, Type, AllowGenericsAttribute, Action<Type>, string>>(capture);
    }
    internal static class AssetCreationCapture {
        internal static Func<Type, TransitionSingle> Current => CaptureSlot<Func<Type, TransitionSingle>>.Current;
        internal static IDisposable Own(Func<Type, TransitionSingle> capture) => new CaptureSlot<Func<Type, TransitionSingle>>(capture);
    }
    internal static class NativeFieldCapture {
        internal static Func<Rect, Object, Object> Current => CaptureSlot<Func<Rect, Object, Object>>.Current;
        internal static IDisposable Own(Func<Rect, Object, Object> capture) => new CaptureSlot<Func<Rect, Object, Object>>(capture);
    }
    internal static class AssetNativeFieldCapture {
        internal static Func<Rect, Object, Type, Object> Current => CaptureSlot<Func<Rect, Object, Type, Object>>.Current;
        internal static IDisposable Own(Func<Rect, Object, Type, Object> capture) => new CaptureSlot<Func<Rect, Object, Type, Object>>(capture);
    }
    internal static class ConfirmationCapture {
        internal static Func<string, string, bool> Current => CaptureSlot<Func<string, string, bool>>.Current;
        internal static IDisposable Own(Func<string, string, bool> capture) => new CaptureSlot<Func<string, string, bool>>(capture);
    }
#endif
}