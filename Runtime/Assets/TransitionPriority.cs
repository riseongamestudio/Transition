using System;
using System.Collections.Generic;
using RiseOn.Serialization;
using Sirenix.OdinInspector;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition {
    public enum TransitionItemSource { Asset, Inline }

    /// <summary>One first-match rule.<br/>Switching kind keeps both definitions, including the hidden one.</summary>
    [Serializable]
    public sealed class TransitionPriorityItem {
        [SerializeField] internal TransitionItemSource source;
        [SerializeField, Indent] internal TransitionSingle asset;
        [SerializeField, Indent] internal SerType targetType;
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Indent, HideReferenceObjectPicker] internal ITransitionPayload transition;

        public TransitionItemSource Source { get => source; set => source = value; }
        public TransitionSingle Asset { get => asset; set => asset = value; }
        public Type TargetType => source is TransitionItemSource.Asset ? asset ? asset.TargetType : null : targetType.Type;

        public static TransitionPriorityItem FromAsset(TransitionSingle single) => new() { source = TransitionItemSource.Asset, asset = single };

        public static TransitionPriorityItem Inline<T>(TransitionUnboundTarget<T> value) where T : class => new() { source = TransitionItemSource.Inline, targetType = new SerType(typeof(T)), transition = value };

        internal string Error => source is TransitionItemSource.Asset ? !asset ? "Missing Single asset." : asset.Error : TargetType is null ? $"Inline target type cannot be resolved ({targetType})." : transition is null || transition.NodeTarget != TargetType ? "Inline payload does not match its target type." : null;
        internal ITransitionPayload Payload => source is TransitionItemSource.Asset ? asset ? asset.transition : null : transition;
    }

    /// <summary>An ordered list of Singles or inline definitions.<br/>The first matching type wins; unmatched objects are untouched.</summary>
    [Serializable]
    public sealed class TransitionPriority {
        [SerializeField] internal List<TransitionPriorityItem> items = new();
        public IList<TransitionPriorityItem> Items => items;

        internal string Error {
            get {
                for (var i = 0; i < items.Count; i++) {
                    var error = items[i]?.Error ?? (items[i] is null ? "Missing priority item." : null);
                    if (error is not null) return $"Item {i + 1}: {error}";
                }
                return null;
            }
        }

        internal ITransitionPayload Select(Object target) {
            foreach (var item in items) {
                if (item?.TargetType?.IsInstanceOfType(target) is true) return item.Payload;
            }
            return null;
        }
    }
}