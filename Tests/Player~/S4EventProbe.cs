using System;
using System.Linq;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;

public static class S4EventProbe {
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Run() {
        if (Application.isEditor || Environment.GetEnvironmentVariable("S4_EVENT_ONLY") is not "1") return;
        try {
            var host = UnityEngine.Object.FindObjectsByType<S4FixtureHost>(FindObjectsSortMode.None).Single();
            var target = new S4FixtureHost.Derived();
            var transition = new TransitionUnboundTarget<S4FixtureHost.Derived>();
            foreach (var node in host.Nodes) transition.Nodes.Add((ITransitionNode<S4FixtureHost.Derived>)node);
            transition.Apply(target, 0);
            if (((S4FixtureHost.Base)target).Value is not 10 || ((S4FixtureHost.Base)target).Child.Value is not 10) throw new InvalidOperationException("A stripped hiding declaration changed the transition target");
            var type = host.Nodes[0].GetType().GenericTypeArguments[0];
            foreach (var name in new[] { "Value", "Child" }) {
                var member = type.GetEvent(name);
                if (member?.GetAddMethod() is null || member.GetRemoveMethod() is null) throw new InvalidOperationException("Hiding event accessors were stripped");
            }
            Debug.Log("S4_EVENT_PLAYER_RESULT total=1 equal=1 intendedExtra=0 fail=0 property=10 branch=10 accessors=4");
            Application.Quit(0);
        } catch (Exception error) { Debug.LogException(error); Debug.Log("S4_EVENT_PLAYER_RESULT total=1 equal=0 intendedExtra=0 fail=1"); Application.Quit(6); }
    }
}