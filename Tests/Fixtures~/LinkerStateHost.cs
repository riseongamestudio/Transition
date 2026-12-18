using UnityEngine;

namespace RiseOn.Transition.TestFixtures {
    public sealed class LinkerStateHost : StateMachineBehaviour {
        public string Text;
        [SerializeReference] public object Node;
    }
}