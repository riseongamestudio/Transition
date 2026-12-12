using System;
using UnityEngine;

namespace RiseOn.Transitions.NoPackFixtures {
    // This assembly deliberately has no reference to either pack. It models
    // unrelated SDK Editor state loaded beside a transition owner.
    public sealed class UnrelatedSdkState : ScriptableObject {
        public Entry[] entries = Array.Empty<Entry>();
        [SerializeReference] public object value;
        [Serializable] public sealed class Entry {
            public Container nested = new();
        }
        [Serializable] public sealed class Container {
            public int[] values = new int[8];
        }
    }
}