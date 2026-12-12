using System;
using RiseOn.Transitions;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Object = UnityEngine.Object;

public static class B12Probe {
    public static int Run() {
        var count = 0;
        var scene = Object.FindFirstObjectByType<B12Host>();
        if (!scene) throw new Exception("B12 scene host missing");
        CheckHost(scene, "scene", ref count);
        var prefab = Object.Instantiate(scene.prefab);
        try { CheckHost(prefab.GetComponent<B12Host>(), "prefab", ref count); }
        finally { Object.Destroy(prefab); }
        var singleHandle = Addressables.LoadAssetAsync<TransitionSingle>("b12-single");
        var priorityHandle = Addressables.LoadAssetAsync<TransitionPriorityList>("b12-priority");
        try {
            var single = singleHandle.WaitForCompletion(); var priority = priorityHandle.WaitForCompletion();
            var target = new GameObject("B12 addressable target").AddComponent<B12Target>();
            try { Check(single, priority, target, "addressables", ref count); }
            finally { Object.Destroy(target.gameObject); }
        } finally { Addressables.Release(singleHandle); Addressables.Release(priorityHandle); }
        if (count is not 22) throw new Exception("B12 unexpected counter " + count);
        Debug.Log($"B12_PLAYER_RESULT total={count} equal={count} intendedExtra=0 fail=0 scene=8 prefab=8 addressables=6");
        return count;

        static void CheckHost(B12Host host, string origin, ref int count) {
            var target = host.GetComponent<B12Target>();
            Check(host.single, host.priority, target, origin, ref count);
            using (var assigned = host.assigned.Begin(host)) { assigned.Apply(0); Expect(target, 14, origin + " assigned"); count++; }
            using (var supplied = host.supplied.Begin(new[] { target })) { supplied.Apply(0); Expect(target, 18, origin + " supplied"); count++; }
        }

        static void Check(TransitionSingle single, TransitionPriorityList priority, B12Target target, string origin, ref int count) {
            if (!single || !priority || single.TargetType != typeof(B12Target) || priority.TargetType != typeof(IB12Target)) throw new Exception(origin + " assets or target identity missing");
            count++;
            var field = new SuppliedTransition<B12Target> { Asset = single };
            using (var run = field.Begin(new[] { target })) { run.Apply(0); Expect(target, 14, origin + " single"); run.Apply(1); Expect(target, 10, origin + " restored"); }
            count++;
            field.Asset = priority;
            if (priority.Priority.Items.Count is not 2 || priority.Priority.Items[0].Source is not TransitionItemSource.Asset || priority.Priority.Items[1].Source is not TransitionItemSource.Inline || priority.Priority.Items[1].TargetType != typeof(IB12Target)) throw new Exception(origin + " rules missing");
            count++;
            using (var run = field.Begin(new[] { target })) { run.Apply(0); Expect(target, 18, origin + " asset item"); }
            count++;
            var inline = new SuppliedTransition<B12Target> { Source = TransitionSource.Custom };
            inline.Custom.Items.Add(priority.Priority.Items[1]);
            using (var run = inline.Begin(new[] { target })) { run.Apply(.5f); Expect(target, 13, origin + " inline item"); run.Apply(.25f); Expect(target, 14.5f, origin + " reversal"); }
            count++;
            using (var one = field.Begin(new[] { target })) {
                var other = new GameObject("Independent target").AddComponent<B12Target>();
                try {
                    using var two = field.Begin(new[] { other }); one.Apply(0); two.Apply(.5f); one.Dispose();
                    Expect(target, 10, origin + " canceled"); Expect(other, 14, origin + " independent");
                } finally { Object.Destroy(other.gameObject); }
            }
            count++;
            Debug.Log("B12_ORIGIN " + origin + " single=resolved priority=asset+inline forms=resolved");
        }

        static void Expect(B12Target target, float expected, string label) {
            var property = target.GetType().GetProperty(nameof(B12Target.Value));
            if (property is null || property.GetGetMethod() is null || property.GetSetMethod() is null || (float)property.GetValue(target) != expected) throw new Exception(label + " expected=" + expected + " actual=" + property?.GetValue(target));
        }
    }
}