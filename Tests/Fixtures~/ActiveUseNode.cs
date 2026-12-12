using System;
using UnityEngine;
namespace RiseOn.Transitions.TestFixtures {
    [Serializable] public sealed class ActiveUseNode : ITransitionNode<AssetTarget> {
        public AssignedTransition nested = new();
        public void Apply(AssetTarget target, float progress, TransitionContext context) { }
    }
}