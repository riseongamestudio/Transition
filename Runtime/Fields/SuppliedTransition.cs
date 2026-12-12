using System;
using System.Collections.Generic;
using System.Threading;
using Sirenix.OdinInspector;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions {
    /// <summary>A transition for objects supplied by code.<br/>Asset accepts a Priority list or a Single; Custom keeps inline first-match rules, without a target field.</summary>
    [Serializable]
    public sealed class SuppliedTransition<T> : ITransitionField where T : class {
        [SerializeField] internal TransitionSource source;
        [SerializeField, Indent] internal TransitionAsset asset;
        [SerializeField, Indent] internal TransitionPriority custom = new();
        [NonSerialized] private bool isReported;

        public TransitionSource Source { get => source; set => source = value; }
        public TransitionAsset Asset { get => asset; set => asset = value; }
        public TransitionPriority Custom => custom;
        TransitionAsset ITransitionField.StoredAsset => asset;

        string ITransitionField.Validate(Object owner) => Validate();
        internal string Validate() {
            if (source is TransitionSource.Custom) return custom is null ? "Missing Custom transition." : custom.Error;
            if (!asset) return "Missing transition asset.";
            if (asset.Error is { } error) return error;
            return asset.Accepts(typeof(T)) ? null : $"Asset target type cannot accept {typeof(T).Name}.";
        }

        /// <summary>Snapshots the current source for this run.<br/>Every supplied value must be a Unity object; unmatched objects remain untouched.</summary>
        public TransitionRun Begin(IEnumerable<T> targets, CancellationToken token = default) {
            var error = ValidateTargets(this, targets, out var objects);
            var run = new TransitionRun(error is null, token);
            if (error is not null) { TransitionLog.Once(ref isReported, error); return run; }
            foreach (var target in objects) run.Add(target, source is TransitionSource.Asset ? asset.Select(target) : custom.Select(target));
            return run;

            static string ValidateTargets(SuppliedTransition<T> field, IEnumerable<T> targets, out List<Object> objects) {
                objects = new List<Object>();
                if (field.Validate() is { } error) return error;
                if (targets is null) return "Missing supplied targets.";
                foreach (var value in targets) {
                    if (value is not Object target || !target) return "Supplied target is not a live Unity object.";
                    objects.Add(target);
                }
                return null;
            }
        }
    }
}