using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class AssetCatalogMemoryTests {
        [UnityTest] public IEnumerator RepeatedFixtureDoesNotRetainUnloadedTransitionAssets() {
            const string Path = "Assets/Fix9CatalogMemory.asset";
            try {
                Create(Path);
                LoadAndUnload(Path, 1);
                yield return null;
                var first = Collect().Bytes;
                var firstBatch = LoadAndUnload(Path, 8);
                yield return null;
                var afterFirst = Collect(firstBatch);
                Assert.That(afterFirst.Alive, Is.Zero, "The static picker catalog must keep paths, not destroyed Editor asset wrappers.");
                var secondBatch = LoadAndUnload(Path, 8);
                yield return null;
                var afterSecond = Collect(secondBatch);
                TestContext.WriteLine($"ASSET_CATALOG_MEMORY_RESULT first={first} afterFirst={afterFirst.Bytes} afterSecond={afterSecond.Bytes}");
                Assert.That(afterSecond.Alive, Is.Zero);
                Assert.That(afterSecond.Bytes - afterFirst.Bytes, Is.LessThan(32L * 1024 * 1024));
            } finally { AssetDatabase.DeleteAsset(Path); }

            // Mono's conservative collector can retain an unloaded wrapper through an
            // out-of-use stack slot. Return from every frame that sees a wrapper before
            // collecting; only the weak handles cross into the asserting iterator.
            [MethodImpl(MethodImplOptions.NoInlining)] static void Create(string path) {
                var asset = ScriptableObject.CreateInstance<TransitionSingle>();
                asset.Set(new TransitionUnboundTarget<Transform>());
                AssetDatabase.CreateAsset(asset, path);
                AssetDatabase.SaveAssets();
                Resources.UnloadAsset(asset);
            }

            [MethodImpl(MethodImplOptions.NoInlining)] static WeakReference[] LoadAndUnload(string path, int count) {
                var references = new WeakReference[count];
                for (var index = 0; index < count; index++) {
                    var choice = TransitionAssetPicker.Choices(typeof(Transform), false).SingleOrDefault(value => value.Value && AssetDatabase.GetAssetPath(value.Value) == path);
                    Assert.That(choice.Value != null, Is.True, "An explicitly unloaded asset must be rediscovered without waiting for projectChanged.");
                    references[index] = new WeakReference(choice.Value);
                    Resources.UnloadAsset(choice.Value);
                }
                return references;
            }

            [MethodImpl(MethodImplOptions.NoInlining)] static (long Bytes, int Alive) Collect(WeakReference[] references = null) {
                // The native load and unload calls can leave wrapper addresses in
                // released stack slots. Keep a zeroed frame between those slots and
                // the collection; a real heap root will still keep its wrapper alive.
                const int StackWords = 8192;
                Span<long> clean = stackalloc long[StackWords];
                clean.Clear();
                Volatile.Write(ref clean[0], 0);
                var result = Measure(references);
                Volatile.Write(ref clean[clean.Length - 1], 0);
                return result;

                [MethodImpl(MethodImplOptions.NoInlining)] static (long Bytes, int Alive) Measure(WeakReference[] handles) {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    return (GC.GetTotalMemory(false), handles?.Count(value => value.IsAlive) ?? 0);
                }
            }
        }
    }
}