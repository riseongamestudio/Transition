using System;
using RiseOn.Transitions.TestFixtures;

namespace ReviewerBracket {
    [Serializable] public class Payload : IReviewerPayload {
        public float Data = 10;
        public float Value { get => Data; set => Data = value; }
    }
    [Serializable] public sealed class NestedLeaf : Payload { }
    [Serializable] public sealed class ListPayload : Payload { }
    [Serializable] public sealed class ArrayPayload : Payload { }
    [Serializable] public sealed class GenericLeaf : Payload { }
    [Serializable] public sealed class NestedPayload : IReviewerPayload {
        [UnityEngine.SerializeReference] public IReviewerPayload Nested = new NestedLeaf();
        [UnityEngine.SerializeReference] public object Cycle;
        public float Value { get => Nested.Value; set => Nested.Value = value; }
        public NestedPayload() { Cycle = this; }
    }
    [Serializable] public class GenericPayload<T> : IReviewerPayload {
        public float Data = 10;
        [UnityEngine.SerializeReference] public IReviewerPayload Nested = new GenericLeaf();
        public float Value { get => Data; set => Data = value; }
    }
}