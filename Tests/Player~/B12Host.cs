using RiseOn.Transitions;
using UnityEngine;

public sealed class B12Host : MonoBehaviour {
    public TransitionSingle single;
    public TransitionPriorityList priority;
    public AssignedTransition assigned = new();
    public SuppliedTransition<B12Target> supplied = new();
    public GameObject prefab;
}