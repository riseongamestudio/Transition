using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transitions.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.Build.Pipeline;
using UnityEngine;

namespace RiseOn.Transitions.Tests {
    public sealed class BuildScopeTests {
        [Test]
        public void EarlierDelayAndCompletionCannotCloseTheNewContentBuild() {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var first = new AddressableAssetsBundleBuildParameters(settings, new Dictionary<string, string>(), BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Temp/ScopeFirst");
            var second = new AddressableAssetsBundleBuildParameters(settings, new Dictionary<string, string>(), BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Temp/ScopeSecond");
            var delays = EditorApplication.delayCall;
            var completions = BuildScript.buildCompleted;
            try {
                ContentPipeline.BuildCallbacks.PostScriptsCallbacks(first, null);
                var staleDelay = EditorApplication.delayCall.GetInvocationList().Except(delays?.GetInvocationList() ?? Array.Empty<Delegate>()).Cast<EditorApplication.CallbackFunction>().Single();
                var staleCompletion = BuildScript.buildCompleted.GetInvocationList().Except(completions?.GetInvocationList() ?? Array.Empty<Delegate>()).Cast<Action<AddressableAssetBuildResult>>().Single();
                ContentPipeline.BuildCallbacks.PostScriptsCallbacks(second, null);
                Assert.That(LinkerAssets.ContentBuilding, Is.True);
                staleDelay();
                Assert.That(LinkerAssets.ContentBuilding, Is.True, "An earlier Editor delay closes only its own generation.");
                staleCompletion(new AddressableAssetBuildResult());
                Assert.That(LinkerAssets.ContentBuilding, Is.True, "An earlier Addressables completion closes only its own generation.");
                BuildScript.buildCompleted(new AddressableAssetBuildResult());
                Assert.That(LinkerAssets.ContentBuilding, Is.False);
                Assert.That(EditorApplication.delayCall, Is.EqualTo(delays));
                Assert.That(BuildScript.buildCompleted, Is.EqualTo(completions));
            } finally {
                BuildScript.buildCompleted?.Invoke(new AddressableAssetBuildResult());
                EditorApplication.delayCall = delays;
                BuildScript.buildCompleted = completions;
            }
        }
    }
}