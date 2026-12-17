using System;
using RiseOn.Serialization;
using Sirenix.OdinInspector;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition {
    /// <summary>One transition for one declared target type.<br/>Time belongs to the caller; this asset carries no duration.</summary>
    [CreateAssetMenu(menuName = "RiseOn/Transition/Single", fileName = "Transition Single")]
    public sealed class TransitionSingle : TransitionAsset {
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, HideReferenceObjectPicker] internal ITransitionPayload transition;

        /// <summary>Replaces the definition for the next run of every use.</summary>
        public void Set<T>(TransitionUnboundTarget<T> value) where T : class {
            targetType = new SerType(typeof(T));
            transition = value;
        }

        internal override string Error => TargetType is null ? $"{name}: target type cannot be resolved ({targetType})." : transition is null || transition.NodeTarget != TargetType ? $"{name}: transition payload does not match {TargetType.Name}." : null;
        internal override ITransitionPayload Select(Object target) => target && Error is null && TargetType.IsInstanceOfType(target) ? transition : null;
    }
}