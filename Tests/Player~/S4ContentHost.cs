using System;
using System.Threading.Tasks;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;

public sealed class S4ContentHost : MonoBehaviour {
    [SerializeReference] public object Node;
    [SerializeReference] public IReviewerPayload Payload;
    public IReviewerPayload Child => Payload;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static async void Run() {
        if (Application.isEditor || Environment.GetEnvironmentVariable("S4_CONTENT_ONLY") is not "1") return;
        try {
            var handle = Addressables.LoadSceneAsync("S4ContentScene", LoadSceneMode.Additive);
            while (!handle.IsDone) await Task.Delay(10);
            if (handle.OperationException is not null) throw handle.OperationException;
            var host = UnityEngine.Object.FindFirstObjectByType<S4ContentHost>();
            if (!host || host.Node is not TransitionBranch<S4ContentHost, IReviewerPayload> branch || host.Payload is null) throw new InvalidOperationException("Content processor state lost");
            var transition = new TransitionUnboundTarget<S4ContentHost>();
            transition.Nodes.Add(branch);
            transition.Apply(host, 0);
            if (host.Payload.Value is not 14) throw new InvalidOperationException("Content apply");
            transition.Apply(host, 1);
            if (host.Payload.Value is not 10) throw new InvalidOperationException("Content restore");
            Debug.Log("S4_CONTENT_PLAYER_RESULT total=1 equal=1 intendedExtra=0 fail=0 applied=14 restored=10");
            Application.Quit(0);
        } catch (Exception error) { Debug.LogException(error); Application.Quit(8); }
    }
}