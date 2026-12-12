using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace RiseOn.Transitions.Editor {
    /// <summary>
    /// Plays transitions on the objects they target for the Inspector's preview, and puts every object back exactly as it was when the preview ends: each member the transitions write is read before the first frame and set back after, along with the affected mixer slots and contributions whose owners were not released during the preview.<br/>
    /// It ends when its owner ends it, and also when anything cuts it short: a script reload, a change of play mode, or a save, before anything is written, so no saved scene, prefab or asset ever holds a previewed value.<br/>
    /// Only slots created by the preview are removed.<br/>
    /// One preview runs at a time, as there is one pointer to hold a slider with; a new one ends the one before.
    /// </summary>
    internal static class TransitionPreview {
        private static readonly List<(object Instance, MemberInfo Member, object Value)> saved = new();
        private static TransitionMixer.PreviewState mix;
        private static Action<float> apply;
        private static object owner;

        /// <param name="by">The drawer previewing, which alone can apply or end the preview.</param>
        /// <param name="writes">Every member <paramref name="play"/> writes, read now to be set back.</param>
        public static void Begin(object by, Action<float> play, IEnumerable<(object Instance, MemberInfo Member)> writes, IEnumerable<object> owners) {
            End();
            var members = new List<(object Instance, MemberInfo Member)>(writes);
            var snapshot = TransitionMixer.SnapshotPreview(members, owners);
            var values = new List<(object Instance, MemberInfo Member, object Value)>();
            foreach (var (instance, member) in members) values.Add((instance, member, member.GetValue(instance)));

            mix = snapshot;
            saved.AddRange(values);
            owner = by;
            apply = play;

            AssemblyReloadEvents.beforeAssemblyReload += End;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Selection.selectionChanged += End;
        }

        public static void Apply(object by, float t) {
            if (by != owner) return;

            mix.Apply(apply, t);
            Repaint();
        }

        /// <summary>Ends the preview <paramref name="by"/> began; one begun by another stays.</summary>
        public static void End(object by) {
            if (by == owner) End();
        }

        // Set back in reverse, so a member written by two targets ends at the value read first, before either wrote it.
        // Each on its own, so one that fails, such as a setter that throws, leaves the others set back.
        private static void End() {
            if (owner is null) return;

            var snapshot = mix;
            var values = saved.ToArray();
            mix = null;
            saved.Clear();
            apply = null;
            owner = null;
            AssemblyReloadEvents.beforeAssemblyReload -= End;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Selection.selectionChanged -= End;
            snapshot.Restore(() => {
                for (var i = values.Length - 1; i is >= 0; i--) {
                    var (instance, member, value) = values[i];
                    var unityObject = instance as UnityEngine.Object;
                    if (!ReferenceEquals(unityObject, null) && !unityObject) continue;

                    try {
                        member.SetValue(instance, value);
                    } catch (Exception exception) {
                        Debug.LogError($"RiseOn Transitions: the preview could not set {member.DeclaringType?.Name}.{member.Name} back: {exception.GetBaseException().Message}");
                    }
                }
            });

            Repaint();
        }

        private static void OnPlayModeChanged(PlayModeStateChange change) {
            End();
        }

        private static void Repaint() {
            SceneView.RepaintAll();
            InternalEditorUtility.RepaintAllViews();
        }

        // Before any save, scenes, Prefab Mode's prefab and assets alike, the auto-save of Prefab Mode included.
        private sealed class SaveGuard : AssetModificationProcessor {
            private static string[] OnWillSaveAssets(string[] paths) {
                End();
                return paths;
            }
        }
    }
}