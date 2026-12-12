using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class LinkerSceneHost : MonoBehaviour {
        public string Text;
        [SerializeReference] public object Node;
    }
}