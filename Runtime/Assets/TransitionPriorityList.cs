using System;
using RiseOn.Serializables;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions {
    /// <summary>Reusable first-match rules for objects supplied by code.<br/>Only Singles can be referenced, so lists cannot form cycles.</summary>
    [CreateAssetMenu(menuName = "RiseOn/Transitions/Priority list", fileName = "Transition Priority List")]
    public sealed class TransitionPriorityList : TransitionAsset {
        [SerializeField] internal TransitionPriority priority = new();
        public TransitionPriority Priority => priority;
        public void SetTargetType<T>() where T : class => targetType = new SerType(typeof(T));

        internal override string Error => TargetType is null ? $"{name}: target type cannot be resolved ({targetType})." : priority.Error;
        internal override ITransitionPayload Select(Object target) => target && Error is null && TargetType.IsInstanceOfType(target) ? priority.Select(target) : null;
    }
}