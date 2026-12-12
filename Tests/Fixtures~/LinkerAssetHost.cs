using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class LinkerAssetHost : ScriptableObject {
        [SerializeReference] public object Node;
        public LinkerAssetHost Next;
    }
}