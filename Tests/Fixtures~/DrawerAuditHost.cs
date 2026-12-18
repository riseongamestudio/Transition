using UnityEngine;

namespace RiseOn.Transition.TestFixtures {
    public sealed class DrawerAuditHost : MonoBehaviour {
        public Transition transition = new();
        public TransitionUnboundTarget<AssetTarget> unbound = new();
        public TransitionBranch<Transform, Transform> branch = new("parent");
        public TransitionProperty<Transform, Vector3> property = new("localPosition", new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), LitMotion.Ease.Linear));
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public ITransitionNode<Transform> noneNode;
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public ITransitionTarget noneTarget;
        public AssignedTransition assigned = new();
        public SuppliedTransition<AssetTarget> supplied = new();
    }
}