using UnityEngine;

namespace RiseOn.Transition.TestFixtures {
    public sealed class LinkerSceneHost : MonoBehaviour {
        public string Text;
        [SerializeReference] public object Node;
    }
}