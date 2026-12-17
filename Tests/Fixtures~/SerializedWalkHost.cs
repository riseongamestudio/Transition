using UnityEngine;

namespace RiseOn.Transition.TestFixtures {
    public sealed class SerializedWalkHost : ScriptableObject {
        public byte[] bytes;
        public float[] samples;
        public string[] labels;
        public Object[] linkedObjects;
        public Box[] boxes;
        [SerializeReference] public Node[] nodes;
        [SerializeReference] public object payload;

        [System.Serializable] public sealed class Box { public AssignedTransition field = new(); }
        [System.Serializable] public sealed class Node {
            public AssignedTransition field = new();
            [SerializeReference] public Node next;
        }
    }
}