using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public interface IAssetTarget {
        float Value { get; set; }
    }

    public sealed class AssetTarget : MonoBehaviour, IAssetTarget {
        public float Value { get; set; } = 10;
    }
}