using System;
using RiseOn.Serializables;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions {
    /// <summary>A reusable progress function without a clock or per-target state.<br/>Defaults are ordinary references on template prefabs and their variants.</summary>
    public abstract class TransitionAsset : ScriptableObject {
        [SerializeField, HideInInspector] internal SerType targetType;

        public Type TargetType => targetType.Type;

        internal abstract string Error { get; }
        internal abstract ITransitionPayload Select(Object target);

        internal bool Accepts(Type supplied) => TargetType is not null && supplied is not null && TargetType.IsAssignableFrom(supplied);
    }

    /// <summary>The serialized, closed generic payload that the linker observes inside each asset.</summary>
    internal interface ITransitionPayload : IUntypedNodes {
        ITransitionPayload Copy();
        void Apply(Object target, float progress);
        void Link(System.Threading.CancellationToken token);
    }
}