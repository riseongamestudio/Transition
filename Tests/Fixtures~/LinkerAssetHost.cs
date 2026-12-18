using UnityEngine;

namespace RiseOn.Transition.TestFixtures {
    public sealed class LinkerAssetHost : ScriptableObject {
        [SerializeReference] public object Node;
        public LinkerAssetHost Next;
    }
}