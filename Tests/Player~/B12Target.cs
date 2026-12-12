using UnityEngine;

public interface IB12Target {
    float Value { get; set; }
}

public sealed class B12Target : MonoBehaviour, IB12Target {
    [SerializeField] private float value = 10;
    public float Value { get => value; set => this.value = value; }
}