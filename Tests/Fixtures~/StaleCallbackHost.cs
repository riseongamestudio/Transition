using UnityEngine;
using RiseOn.Transition.TestFixtures;
namespace RiseOn.Transition.Tests {
    public sealed class StaleCallbackHost : MonoBehaviour {
        public Transition transition = new();
        public TransitionUnboundTarget<AssetTarget> unbound = new();
        public TransitionTarget<AssetTarget> target = new();
        public TransitionBranch<Transform, Transform> branch = new("parent");
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public ITransitionNode<AssetTarget> noneNode;
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public ITransitionTarget noneTarget;
        public AssignedTransition assigned = new();
        public SuppliedTransition<AssetTarget> supplied = new();
    }
}