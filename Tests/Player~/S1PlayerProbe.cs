using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using System.Reflection;
using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Object = UnityEngine.Object;

public static class S1PlayerProbe {
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static async void Run() {
        if (Application.isEditor || Environment.GetEnvironmentVariable("S4_PAYLOAD_ONLY") is "1" || Environment.GetEnvironmentVariable("S4_EVENT_ONLY") is "1" || Environment.GetEnvironmentVariable("S4_CONTENT_ONLY") is "1") return;
        var missing = 0;
        try {
            LinkerProbe.Count = 0;
            await UniTask.Yield(PlayerLoopTiming.Update);
            B12Probe.Run();
            var payloadHost = Object.FindObjectsByType<ReviewerPayloadHost>(FindObjectsSortMode.None).Single();
            if (payloadHost.Payload is null || payloadHost.Node is not TransitionBranch<ReviewerPayloadHost, IReviewerPayload> payloadBranch) throw new InvalidOperationException("Concrete payload was lost");
            var payloadTransition = new TransitionUnboundTarget<ReviewerPayloadHost>();
            payloadTransition.Nodes.Add(payloadBranch);
            payloadTransition.Apply(payloadHost, 0);
            if (payloadHost.Payload.Value is not 14) throw new InvalidOperationException("Payload did not apply");
            payloadTransition.Apply(payloadHost, 1);
            if (payloadHost.Payload.Value is not 10) throw new InvalidOperationException("Payload did not restore");
            LinkerProbe.Count++;
            Debug.Log("S3_PAYLOAD_PASS missing=0 applied=14 restored=10");
            foreach (var host in Object.FindObjectsByType<LinkerSceneHost>(FindObjectsSortMode.None)) {
                if (host.Node is TransitionProperty<LinkerTarget, float> property) LinkerProbe.Apply<LinkerTarget>(property, property.Member);
                else if (host.Node is TransitionProperty<LinkerOuter<int>.Inner<string>, float>) LinkerProbe.Apply<LinkerOuter<int>.Inner<string>>(host.Node, "ĐộMờ");
                else if (host.Node is TransitionBranch<LinkerTarget, LinkerLeaf> branch) {
                    var target = new LinkerTarget();
                    var transition = new TransitionUnboundTarget<LinkerTarget>();
                    transition.Nodes.Add(branch);
                    var leaf = typeof(LinkerTarget).GetProperty(nameof(LinkerTarget.Child)).GetValue(target);
                    var member = typeof(LinkerLeaf).GetProperty(nameof(LinkerLeaf.Value));
                    transition.Apply(target, 0);
                    if ((float)member.GetValue(leaf) is not 4) throw new InvalidOperationException("Branch did not apply");
                    transition.Apply(target, 1);
                    if ((float)member.GetValue(leaf) is not 0) throw new InvalidOperationException("Branch did not restore");
                    LinkerProbe.Count++;
                } else throw new InvalidOperationException("Missing scene node: " + host.name);
            }
            foreach (var dependency in Object.FindObjectsByType<LinkerDependencies>(FindObjectsSortMode.None).SelectMany(host => host.Assets)) {
                if (dependency is LinkerAssetHost asset) {
                    var visited = new System.Collections.Generic.HashSet<LinkerAssetHost>();
                    for (var current = asset; current && visited.Add(current); current = current.Next) Apply(current.Node);
                }
                else if (dependency is LinkerPlayableHost playable) Apply(playable.Node);
                else if (dependency is RuntimeAnimatorController controller) {
                    var animator = new GameObject("Controller probe").AddComponent<Animator>();
                    animator.runtimeAnimatorController = controller;
                    animator.Rebind();
                    foreach (var behavior in animator.GetBehaviours<LinkerStateHost>()) Apply(behavior.Node);
                    Object.Destroy(animator.gameObject);
                }
            }
            foreach (var asset in Resources.LoadAll<LinkerAssetHost>("")) {
                Debug.Log("S1_RESOURCE_BEGIN " + asset.name);
                if (asset.name is "ExpectedMissingEditorType") {
                    if (asset.Node is not null) throw new InvalidOperationException("Unexpected recovered node");
                    missing++;
                    continue;
                }
                if (asset.Node?.GetType().GetGenericArguments()[0].Namespace is "OddSafe") {
                    var target = asset.Node.GetType().GetGenericArguments()[0];
                    target.GetMethod("Run").Invoke(null, new[] { asset.Node });
                    Debug.Log("S1_RESOURCE_END " + asset.name);
                } else { Debug.Log("S4_RESOURCE_PROBE " + asset.name); Apply(asset.Node); }
            }
            Debug.Log("S1_ADDRESSABLE_BEGIN");
            var operation = Addressables.LoadAssetAsync<LinkerAssetHost>("S1Addressable");
            var addressable = await operation.Task;
            Debug.Log("S1_ADDRESSABLE_END");
            if (!addressable) throw new InvalidOperationException("Addressable did not load");
            Apply(addressable.Node);
            Addressables.Release(operation);
            LinkerProbe.Apply<LinkerTarget>(LinkerProbe.Node<LinkerTarget>("Property"), "Property");
            var targetField = LinkerProbe.ResolveMember<LinkerTarget>("field") as FieldInfo;
            if (targetField is null) throw new InvalidOperationException("Missing private marked field");
            var fieldTarget = new LinkerTarget();
            var fieldTransition = new TransitionUnboundTarget<LinkerTarget>();
            fieldTransition.Nodes.Add((ITransitionNode<LinkerTarget>)LinkerProbe.Node<LinkerTarget>("field"));
            fieldTransition.Apply(fieldTarget, 0);
            if ((float)targetField.GetValue(fieldTarget) is not 4) throw new InvalidOperationException("Private field did not apply");
            fieldTransition.Apply(fieldTarget, 1);
            if ((float)targetField.GetValue(fieldTarget) is not 0) throw new InvalidOperationException("Private field did not restore");
            LinkerProbe.Count++;
            Debug.Log("S1_MEMBER_BEGIN");
            LinkerProbe.Count += MemberPlayerProbe.Run();
            LinkerProbe.Count += S4PlayerProbe.Run();
            if (LinkerProbe.Count != (Environment.GetEnvironmentVariable("S1_INCLUDE_COMMA") is "1" ? 38 : 37)) throw new InvalidOperationException("Unexpected pass count: " + LinkerProbe.Count);
            if (missing is not 1) throw new InvalidOperationException("Expected one Editor-missing node, got " + missing);
            Debug.Log($"S1_PLAYER_RESULT total={LinkerProbe.Count + missing} equal={LinkerProbe.Count} intendedExtra=0 fail=0 missing={missing}");
            Application.Quit(0);
        } catch (Exception exception) {
            Debug.LogException(exception);
            Debug.Log($"S1_PLAYER_RESULT total={LinkerProbe.Count + missing + 1} equal={LinkerProbe.Count} intendedExtra=0 fail=1 missing={missing}");
            Application.Quit(1);
        }

        static void Apply(object node) {
            if (node is not TransitionProperty<LinkerTarget, float> property) throw new InvalidOperationException("Missing asset node");
            LinkerProbe.Apply<LinkerTarget>(node, property.Member);
        }
    }
}