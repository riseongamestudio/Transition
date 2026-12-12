using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public interface IReviewerPayload {
        float Value { get; set; }
    }

    public sealed class ReviewerPayloadHost : MonoBehaviour {
        [SerializeReference] public IReviewerPayload Payload;
        [SerializeReference] public object Node;
        public IReviewerPayload Child => Payload;
    }
}