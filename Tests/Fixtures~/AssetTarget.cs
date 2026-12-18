using UnityEngine;

namespace RiseOn.Transition.TestFixtures {
    // IDisposable is implemented by real player components (e.g. Outline3DBase).
    public interface IUnusedTransitionContract { }
    public interface IAssetTarget {
        float Value { get; set; }
    }

    public sealed class AssetTarget : MonoBehaviour, IAssetTarget {
        public float Value { get; set; } = 10;
    }
}