using System;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;

namespace ReviewerGeneric {
    [Serializable] public sealed class GenericPayload<T> : IReviewerPayload {
        public T Tag;
        public float Data = 10;
        [SerializeReference] public IReviewerPayload Nested;
        public float Value { get => Data; set => Data = value; }
    }
}