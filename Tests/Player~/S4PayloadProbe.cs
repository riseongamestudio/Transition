using System;
using System.Collections.Generic;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;

public static class S4PayloadProbe {
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Run() {
        if (Application.isEditor || Environment.GetEnvironmentVariable("S4_PAYLOAD_ONLY") is not "1") return;
        var equal = 0;
        try {
            var hosts = UnityEngine.Object.FindObjectsByType<S4FixtureHost>(FindObjectsSortMode.None);
            if (hosts.Length is not 4) throw new InvalidOperationException("Payload host count changed");
            var checkedPayloads = new HashSet<object>();
            foreach (var host in hosts) {
                if (host.Payload is not null) Check(host.Payload, host.Nodes[^1], checkedPayloads);
                else if (host.List is { Count: > 0 }) foreach (var item in host.List) Check(item, host.Nodes[^1], checkedPayloads);
                else if (host.Array is { Length: > 0 }) foreach (var item in host.Array) Check(item, host.Nodes[^1], checkedPayloads);
                else throw new InvalidOperationException("Payload graph was lost: " + host.name);
                equal++;
            }
            if (checkedPayloads.Count is not 6) throw new InvalidOperationException("Nested payload count changed: " + checkedPayloads.Count);
            Debug.Log("S4_PAYLOAD_PLAYER_RESULT total=4 equal=4 intendedExtra=0 fail=0 payloads=6 nested=1 list=1 array=1 generic=1");
            Application.Quit(0);
        } catch (Exception error) { Debug.LogException(error); Debug.Log($"S4_PAYLOAD_PLAYER_RESULT total={equal + 1} equal={equal} intendedExtra=0 fail=1"); Application.Quit(9); }

        static void Check(IReviewerPayload payload, object node, HashSet<object> visited) {
            if (payload is null) throw new InvalidOperationException("A concrete payload was stripped");
            if (!visited.Add(payload)) return;
            var transition = new TransitionUnboundTarget<IReviewerPayload>();
            transition.Nodes.Add((ITransitionNode<IReviewerPayload>)node);
            if (payload.Value is not 10) throw new InvalidOperationException("Payload data was lost");
            transition.Apply(payload, 0);
            if (payload.Value is not 14) throw new InvalidOperationException("Payload did not apply");
            transition.Apply(payload, 1);
            if (payload.Value is not 10) throw new InvalidOperationException("Payload did not restore");
            if (payload.GetType().GetField("Tag") is { } tag && tag.GetValue(payload) is not 37) throw new InvalidOperationException("Generic payload data was lost");
            if (payload.GetType().GetField("Nested")?.GetValue(payload) is IReviewerPayload child) Check(child, node, visited);
        }
    }
}