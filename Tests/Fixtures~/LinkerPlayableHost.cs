using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class LinkerPlayableHost : UnityEngine.Playables.PlayableAsset {
        public string Text;
        [SerializeReference] public object Node;
        public override UnityEngine.Playables.Playable CreatePlayable(UnityEngine.Playables.PlayableGraph graph, GameObject owner) { return UnityEngine.Playables.Playable.Null; }
    }
}