using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Core.Editor;
using UnityEditor;

namespace RiseOn.Transition.Editor.Tests {
    public sealed class AiProviderTests {
        [TestCase(BuildTarget.NoTarget, true, IssueSeverity.Error, "all", "build")]
        [TestCase(BuildTarget.NoTarget, false, IssueSeverity.Warning, "all", "settings")]
        [TestCase(BuildTarget.Android, false, IssueSeverity.Warning, "Android", "build")]
        [TestCase(BuildTarget.iOS, true, IssueSeverity.Error, "iOS", "build")]
        public void PolicyIsPreserved(BuildTarget target, bool blocking, IssueSeverity severity, string platform, string scope) {
            var issue = new SettingsIssue(target, blocking, "private");
            var descriptor = TransitionIssueProvider.CollectSafely(() => new[] { issue }).Single();
            Assert.That(descriptor.target, Is.EqualTo(platform));
            Assert.That(descriptor.severity, Is.EqualTo(severity));
            Assert.That(descriptor.scope, Is.EqualTo(scope));
            Assert.That(descriptor.blocking, Is.EqualTo(blocking));
        }
        [Test] public void InformationalNotesRemainSettingsOnly() {
            var issue = SettingsIssue.Info("private", "private-button", () => Assert.Fail("Callback invoked"));
            var descriptor = TransitionIssueProvider.CollectSafely(() => new[] { issue }).Single();
            Assert.That(descriptor.severity, Is.EqualTo(IssueSeverity.Info));
            Assert.That(descriptor.scope, Is.EqualTo("settings"));
            Assert.That(descriptor.fixes, Is.Empty);
        }

        [Test] public void ProjectionPreservesPolicyAndNeverRunsCallback() {
            var calls = 0;
            var issue = new SettingsIssue(BuildTarget.Android, false, "private-guid-private-path", "private-button", () => calls++);
            var descriptor = TransitionIssueProvider.CollectSafely(() => new[] { issue }).Single();
            Assert.That(calls, Is.Zero);
            Assert.That(descriptor.target, Is.EqualTo("Android"));
            Assert.That(descriptor.severity, Is.EqualTo(IssueSeverity.Warning));
            Assert.That(descriptor.blocking, Is.False);
            Assert.That(descriptor.fixes, Is.Empty); Assert.That(descriptor.edit, Is.Null);
            Assert.That(descriptor.id + descriptor.subject + descriptor.message, Does.Not.Contain("private"));
            Assert.That(issue.Message, Is.EqualTo("private-guid-private-path"));
            Assert.That(issue.FixLabel, Is.EqualTo("private-button"));
            Assert.That(issue.Fix, Is.Not.Null);
        }
        [Test] public void RepeatedDiagnosticsCoalesceDistinctDiagnosticsSurvive() {
            SettingsIssue Make(string text) => new SettingsIssue(BuildTarget.NoTarget, true, text);
            var result = TransitionIssueProvider.CollectSafely(() => new[] { Make("one"), Make("one"), Make("two") });
            Assert.That(result.Length, Is.EqualTo(2));
            Assert.That(result.All(x => x.blocking && x.severity == IssueSeverity.Error && x.scope == "build"), Is.True);
        }
        [Test] public void RepeatedCollectionDoesNotAssignIdentityToSourceIssue() {
            var issue = SettingsIssue.Info("PRIVATE");
            var first = TransitionIssueProvider.CollectSafely(() => new[] { issue });
            var second = TransitionIssueProvider.CollectSafely(() => new[] { issue });
            Assert.That(first[0].id, Is.EqualTo(second[0].id)); Assert.That(issue.Identity, Is.Null);
            Assert.That(first[0].severity, Is.EqualTo(IssueSeverity.Info)); Assert.That(first[0].scope, Is.EqualTo("settings"));
        }
        static IEnumerable<SettingsIssue> FailureAfterYield() {
            yield return new SettingsIssue(BuildTarget.NoTarget, true, "private");
            throw new Exception("private-path-private-exception");
        }
        [Test] public void LazyFailureIsAtomicAndSanitized() {
            var error = Assert.Throws<InvalidOperationException>(() => TransitionIssueProvider.CollectSafely(FailureAfterYield));
            Assert.That(error.ToString(), Does.Not.Contain("private"));
            Assert.That(error.InnerException, Is.Null);
        }
        [Test] public void NoIssuesIsAnEmptyReadOnlyResult() { Assert.That(TransitionIssueProvider.CollectSafely(() => Array.Empty<SettingsIssue>()), Is.Empty); }
        [Test] public void IdentityIsDeterministicAndOpaque() {
            IssueDescriptor Make() { var issue = new SettingsIssue(BuildTarget.Android, false, "private-guid-private-path"); return TransitionIssueProvider.CollectSafely(() => new[] { issue }).Single(); }
            Assert.That(Make().id, Is.EqualTo(Make().id));
            Assert.That(Make().subject, Is.EqualTo("diagnostic-0"));
        }
        [TestCase("Assets/Scene.UNITY", false)] [TestCase("Assets/Item.prefab", true)] [TestCase(null, false)]
        public void ScenePathsAreExcluded(string path, bool expected) { Assert.That(TransitionIssueProvider.IsNonScene(path), Is.EqualTo(expected)); }
    }
}