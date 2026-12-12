using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class LinkerStateHost : StateMachineBehaviour {
        public string Text;
        [SerializeReference] public object Node;
    }
}