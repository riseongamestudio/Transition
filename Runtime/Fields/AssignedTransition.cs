using System;
using System.Threading;
using Sirenix.OdinInspector;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions {
    public enum TransitionSource { Asset, Custom }

    internal interface ITransitionField {
        string Validate(Object owner);
        /// <summary>The retained asset reference, independent of the currently selected source.</summary>
        TransitionAsset StoredAsset { get; }
    }

    /// <summary>A transition whose target is assigned in the Inspector.<br/>Asset accepts a Single; Custom holds a bound Transition, with both sources retained.</summary>
    [Serializable]
    public sealed class AssignedTransition : ITransitionField {
        [SerializeField] internal TransitionSource source;
        [SerializeField, Indent] internal TransitionSingle asset;
        [SerializeField, Indent] internal Object target;
        [SerializeField, Indent] internal Transition custom = new();
        [NonSerialized] private bool isReported;

        public TransitionSource Source { get => source; set => source = value; }
        public TransitionSingle Asset { get => asset; set => asset = value; }
        public Object Target { get => target; set => target = value; }
        public Transition Custom => custom;
        TransitionAsset ITransitionField.StoredAsset => asset;

        string ITransitionField.Validate(Object owner) => Validate(owner);
        internal string Validate(Object owner) => Validate(owner, out _);

        internal string Validate(Object owner, out bool outsideOwner) {
            outsideOwner = false;
            if (source is TransitionSource.Custom) {
                if (custom is null) return "Missing Custom transition.";
                foreach (var entry in custom.Targets) {
                    if (entry is not IUntypedTarget bound || !bound.Object) return "Missing Custom target.";
                    if (!entry.TargetType.IsInstanceOfType(bound.Object)) return $"Custom target is not {entry.TargetType.Name}.";
                    if (owner && !TransitionOwner.Contains(owner, bound.Object)) { outsideOwner = true; return "Custom target is outside its owner hierarchy."; }
                }
                return null;
            }
            if (!asset) return "Missing Single asset.";
            if (asset.Error is { } error) return error;
            if (!target) return "Missing assigned target.";
            if (!asset.TargetType.IsInstanceOfType(target)) return $"Assigned target is not {asset.TargetType.Name}.";
            if (owner && !TransitionOwner.Contains(owner, target)) { outsideOwner = true; return "Assigned target is outside its owner hierarchy."; }
            return null;
        }

        /// <summary>Reads the selected source now.<br/>Pass the owning component or GameObject so hierarchy validation also runs outside the Editor.</summary>
        public TransitionRun Begin(Object owner, CancellationToken token = default) {
            var error = Validate(owner);
            var run = new TransitionRun(error is null, token);
            if (error is not null) { TransitionLog.Once(ref isReported, error); return run; }
            if (source is TransitionSource.Custom) run.SetCustom(custom);
            else run.Add(target, asset.Select(target));
            return run;
        }
    }

    internal static class TransitionOwner {
        internal static GameObject GameObject(Object owner) => owner switch { GameObject go => go, Component component => component.gameObject, _ => null };
        internal static bool Contains(Object owner, Object target) {
            var root = GameObject(owner);
            var child = GameObject(target);
            return root ? child && (child == root || child.transform.IsChildOf(root.transform)) : owner == target;
        }
    }
}