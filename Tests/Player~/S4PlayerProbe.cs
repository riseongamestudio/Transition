using System;
using System.Linq;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;

public static class S4PlayerProbe {
    public static int Run() {
        var count = 0;
        var hosts = UnityEngine.Object.FindObjectsByType<S4FixtureHost>(FindObjectsSortMode.None);
        foreach (var host in hosts.Where(host => host.name.StartsWith("S4 payload", StringComparison.Ordinal))) {
            if (host.Payload is not null) Check(host.Payload, host.Nodes[^1]);
            else if (host.List is { Count: > 0 }) foreach (var item in host.List) Check(item, host.Nodes[^1]);
            else if (host.Array is { Length: > 0 }) foreach (var item in host.Array) Check(item, host.Nodes[^1]);
            else throw new InvalidOperationException("Payload graph lost: " + host.name);
            count++;
        }
        var getter = hosts.Single(host => host.name is "S4 used getter");
        var unrelated = hosts.Single(host => host.name is "S4 unrelated throwing getter");
        if (getter.Reads is not 0 || unrelated.Reads is not 0 || S4FixtureHost.SideReads is not 0) throw new InvalidOperationException("Build invoked a getter");
        var transition = new TransitionUnboundTarget<S4FixtureHost>();
        transition.Nodes.Add((ITransitionNode<S4FixtureHost>)getter.Nodes[0]);
        transition.Apply(getter, 0);
        if (getter.Stored is not 14) throw new InvalidOperationException("Play-only getter apply");
        transition.Apply(getter, 1);
        if (getter.Stored is not 10 || unrelated.Reads is not 0) throw new InvalidOperationException("Play-only getter restore");
        var side = new TransitionUnboundTarget<S4FixtureHost>();
        side.Nodes.Add((ITransitionNode<S4FixtureHost>)getter.Nodes[1]);
        side.Apply(getter, 0);
        if (getter.Stored is not 14 || S4FixtureHost.SideReads is 0) throw new InvalidOperationException("Side-effect getter did not work in Player");
        side.Apply(getter, 1);
        if (getter.Stored is not 10) throw new InvalidOperationException("Side-effect getter restore");
        count++;
        var events = hosts.Single(host => host.name is "S4 event hiding");
        var derived = new S4FixtureHost.Derived();
        var hiding = new TransitionUnboundTarget<S4FixtureHost.Derived>();
        foreach (var node in events.Nodes) hiding.Nodes.Add((ITransitionNode<S4FixtureHost.Derived>)node);
        hiding.Apply(derived, 0);
        if (((S4FixtureHost.Base)derived).Value is not 10 || ((S4FixtureHost.Base)derived).Child.Value is not 10) throw new InvalidOperationException("Event declarations stripped");
        var declaring = events.Nodes[0].GetType().GenericTypeArguments[0];
        if (declaring.GetEvent("Value")?.GetAddMethod() is null || declaring.GetEvent("Child")?.GetRemoveMethod() is null) throw new InvalidOperationException("Event accessors stripped");
        count++;
        if (GameObject.Find("S4 excluded child")) throw new InvalidOperationException("EditorOnly child shipped");
        count++;
        if (count is not 7) throw new InvalidOperationException("S4 exact counter: " + count);
        Debug.Log("S4_PLAYER_RESULT total=7 equal=7 intendedExtra=0 fail=0 nested=1 list=1 array=1 generic=1 getters=1 events=1 exclusions=1");
        return count;

        static void Check(IReviewerPayload payload, object node) {
            if (payload is null || payload.Value is not 10) throw new InvalidOperationException("Concrete payload lost");
            var target = new TransitionUnboundTarget<IReviewerPayload>();
            target.Nodes.Add((ITransitionNode<IReviewerPayload>)node);
            target.Apply(payload, 0);
            if (payload.Value is not 14) throw new InvalidOperationException("Nested payload apply");
            target.Apply(payload, 1);
            if (payload.Value is not 10) throw new InvalidOperationException("Nested payload restore");
            if (payload.GetType().GetField("Tag") is { } tag && tag.GetValue(payload) is not 37) throw new InvalidOperationException("Generic payload data was lost");
            if (payload.GetType().GetField("Nested")?.GetValue(payload) is IReviewerPayload child) Check(child, node);
        }
    }
}