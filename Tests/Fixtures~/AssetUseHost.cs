using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class AssetUseHost : MonoBehaviour {
        public AssignedTransition assigned = new();
        public SuppliedTransition<AssetTarget> supplied = new();
    }
}