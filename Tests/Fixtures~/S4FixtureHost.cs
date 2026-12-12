using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class S4FixtureHost : MonoBehaviour {
        [SerializeReference] public object[] Nodes;
        [SerializeReference] public IReviewerPayload Payload;
        [SerializeReference] public List<IReviewerPayload> List;
        [SerializeReference] public IReviewerPayload[] Array;
        public UnityEngine.Object Reference;
        public bool Throw;
        public int Reads;
        public static int SideReads;
        public float SideEffect { get { SideReads++; return Stored; } set => Stored = value; }
        public float Stored = 10;
        public IReviewerPayload Child => Payload;
        public static int ChainReads;
        public IReviewerPayload UnusedThrowingReference {
            get {
                ChainReads++;
                if (Throw) throw new InvalidOperationException("S4_UNRELATED_REFERENCE_GETTER");
                return Payload;
            }
        }
        public List<IReviewerPayload> Items { get => List; set => List = value; }
        public IReviewerPayload[] Elements { get => Array; set => Array = value; }
        public float PlayOnly {
            get {
                Reads++;
                if (!Application.isPlaying || Throw) throw new InvalidOperationException("S4_GETTER_MUST_NOT_RUN");
                return Stored;
            }
            set => Stored = value;
        }

        [Serializable] public class Leaf {
            [TransitionMember] public float Value { get; set; } = 10;
        }
        [Serializable] public class Base {
            [TransitionMember] public float Value { get; set; } = 10;
            [TransitionMember] public Leaf Child { get; set; } = new();
        }
        [Serializable] public class Derived : Base {
            public new event Action Value { add { } remove { } }
            public new event Action Child { add { } remove { } }
        }
        public class Excluded {
            public float FromEditorOnly { get; set; }
            public float FromEditorFolder { get; set; }
            public float FromEditorAssembly { get; set; }
        }
    }
}