using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    // UnityTest can stop an iterator on an unexpected Editor log without advancing
    // its finally blocks. The test action owns these resources independently.
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    internal sealed class EditorResourcesAttribute : TestActionAttribute {
        internal static ResourceScope current;
        public override ActionTargets Targets => ActionTargets.Test;
        public override void BeforeTest(ITest test) { current ??= new ResourceScope(); }
        public override void AfterTest(ITest test) { Finish(); }
        internal static void Finish() {
            var scope = current; current = null;
            scope?.Dispose();
        }

        internal static T Keep<T>(T value) where T : Object { current?.Own(value); return value; }
        internal static SerializedObject Serialized(params Object[] targets) {
            var serialized = new SerializedObject(targets); current?.Own(serialized); return serialized;
        }
        internal static PropertyTree Tree(SerializedObject serialized) {
            current?.Own(serialized);
            try {
                var tree = PropertyTree.Create(serialized); current?.Own(tree); return tree;
            } catch { serialized.Dispose(); throw; }
        }
        internal static PropertyTree Tree(params object[] targets) {
            var tree = PropertyTree.Create(targets);
            if (tree.UnitySerializedObject is { } serialized) current?.Own(serialized);
            current?.Own(tree); return tree;
        }
        internal static void CreateAsset(Object value, string path) {
            var existed = File.Exists(path);
            AssetDatabase.CreateAsset(value, path);
            if (!existed && AssetDatabase.GetAssetPath(value) == path) current?.assets.Add(path);
        }
    }

    internal sealed class ResourceScope : IDisposable {
        private readonly List<IDisposable> resources = new();
        private readonly List<Object> objects = new();
        internal readonly List<string> assets = new();
        internal void Own(IDisposable value) { if (!resources.Exists(current => ReferenceEquals(current, value))) resources.Add(value); }
        internal void Own(Object value) => objects.Add(value);
        public void Dispose() {
            // Close views before disposing the trees they draw, then release the
            // caller-owned SerializedObjects, and finally destroy owned objects.
            var errors = new List<Exception>();
            foreach (var value in objects) if (value is EditorWindow window && window) Try(window.Close, errors);
            for (var index = resources.Count - 1; index >= 0; index--) Try(resources[index].Dispose, errors);
            resources.Clear();
            foreach (var path in assets) if (File.Exists(path)) Try(() => AssetDatabase.DeleteAsset(path), errors);
            assets.Clear();
            for (var index = objects.Count - 1; index >= 0; index--) {
                var value = objects[index];
                if (value && !EditorUtility.IsPersistent(value)) Try(() => Object.DestroyImmediate(value), errors);
            }
            objects.Clear();
            if (errors.Count > 0) throw new AggregateException("Editor test resource cleanup failed.", errors);

            static void Try(Action release, List<Exception> errors) { try { release(); } catch (Exception error) { errors.Add(error); } }
        }
    }
}