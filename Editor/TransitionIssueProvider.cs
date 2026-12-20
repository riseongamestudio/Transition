using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Transition.Editor {
    [InitializeOnLoad]
    internal static class TransitionIssueProviderRegistration {
        static TransitionIssueProviderRegistration() {
            var actions = new List<ICoreAction>();
            ProviderRegistry.Register<TransitionCreateInput>(new TransitionAssetAction(TransitionAssetAction.Create), actions);
            ProviderRegistry.Register<TransitionDuplicateInput>(new TransitionAssetAction(TransitionAssetAction.Duplicate), actions);
            ProviderRegistry.Register<TransitionRetargetInput>(new TransitionAssetAction(TransitionAssetAction.Retarget), actions);
            ProviderRegistry.Register<TransitionAssetInput>(new TransitionAssetAction(TransitionAssetAction.Check), actions);
            ProviderRegistry.Register<TransitionAssetInput>(new TransitionAssetAction(TransitionAssetAction.Save), actions);
            ProviderRegistry.Register(new TransitionIssueProvider(), actions.ToArray());
        }
    }
    // Real broken-use diagnostics; this runtime library has no invented settings asset.
    internal sealed class TransitionIssueProvider : IIssueProvider {
        public string Id => "transition";
        public string DisplayName => "RiseOn Transition (non-scene uses)";
        public IEnumerable<IssueDescriptor> Collect(IssueCollectContext context) => CollectSafely(() => {
            // PlayerGraph membership depends on the current compiled Player assemblies.
            // Never switch targets or claim validation for another target.
            if (context.Target != BuildTarget.NoTarget && context.Target != EditorUserBuildSettings.activeBuildTarget)
                throw new InvalidOperationException();
            var paths = PlayerGraph.Inputs(EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path));
            // Do not open preview scenes or invoke optional ContentInputs providers.
            return TransitionUses.BuildIssues(paths.Where(IsNonScene));
        });
        internal static bool IsNonScene(string path) => !string.IsNullOrEmpty(path) && !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);
        internal static IssueDescriptor[] CollectSafely(Func<IEnumerable<SettingsIssue>> collect) {
            try {
                return SettingsIssueProjection.DescribeAll("transition", collect().Select(issue =>
                    (issue.IsInfo ? SettingsIssue.Info(issue.Message) : new SettingsIssue(issue.Target, issue.Blocking, issue.Message)).WithPrivateIdentity("use.invalid",
                        "A non-scene transition field or definition is invalid. Use Check Transition Uses to locate and repair it.")));
            } catch { throw new InvalidOperationException("Transition diagnostics could not be collected for the current Player graph. Review non-scene uses in the Editor."); }
        }
    }
}