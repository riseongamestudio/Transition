using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.PackageManager;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class DocumentationContractTests {
        [Test]
        public void DocumentationDistinguishesValidationFromStoredReachabilityAndStandardUndo() {
            var root = PackageInfo.FindForAssembly(typeof(Transition).Assembly).resolvedPath;
            foreach (var path in new[] { "README.md", "Editor/README.md", "Runtime/Targets/ITransitionTarget.cs" }) {
                var text = File.ReadAllText(Path.Combine(root, path));
                Assert.That(text, Does.Not.Contain("observed after writing"), path);
                Assert.That(text, Does.Not.Contain("xác nhận xuất hiện ngay sau khi ghi"), path);
                Assert.That(text, Does.Not.Contain("inactive sources remain hidden from validation and collection"), path);
                Assert.That(text, Does.Not.Contain("skips inactive sources at every depth, and bounds"), path);
            }
            var editor = File.ReadAllText(Path.Combine(root, "Editor/README.md"));
            Assert.That(editor, Does.Contain("Pack-owned type pickers confirm data loss before writing"));
            Assert.That(editor, Does.Contain("Fix target"));
            Assert.That(editor, Does.Contain("every stored source"));
            Assert.That(editor, Does.Contain("whole canonical record"));
        }

        [Test]
        public void RootReadmesKeepCanonicalSectionOrderAndContent() {
            var transitions = PackageInfo.FindForAssembly(typeof(Transition).Assembly).resolvedPath;
            var serializables = PackageInfo.FindForAssembly(typeof(RiseOn.Serialization.SerType).Assembly).resolvedPath;
            var transitionText = File.ReadAllText(Path.Combine(transitions, "README.md"));
            var transitionOrder = new[] {
                "Overview", "Requirements", "Installation", "Quick start", "Components",
                "Headless asset actions", "Runtime and linking", "Change log", "Development", "License"
            };
            var transitionContent = new[] {
                ("Overview", "com.riseon.transition"),
                ("Requirements", "Unity 6000.7.0f1"),
                ("Requirements", "com.riseon.core"),
                ("Installation", "riseon:self-install"),
                ("Quick start", "Apply(progress)"),
                ("Components", "Runtime/README.md"),
                ("Runtime and linking", "not kept by that Player"),
                ("Change log", "CHANGELOG.md"),
                ("Development", "CONTRIBUTING.md"),
                ("License", "LICENSE.md")
            };
            AssertRootReadme(transitionText, transitionOrder, transitionContent);
            AssertRootReadme(File.ReadAllText(Path.Combine(serializables, "README.md")), new[] {
                "Overview", "Requirements", "Installation", "Quick start", "Components",
                "Change log", "Development", "License"
            }, new[] {
                ("Overview", "com.riseon.serialization"),
                ("Requirements", "Odin Inspector"),
                ("Requirements", "com.riseon.core"),
                ("Installation", "riseon:self-install"),
                ("Quick start", "SerType"),
                ("Quick start", "SerObject<IReferenceTarget>"),
                ("Quick start", "[SerializeField] private SerType type"),
                ("Quick start", "[SerializeField] private SerObject<IReferenceTarget> reference"),
                ("Components", "Runtime/README.md"),
                ("Change log", "CHANGELOG.md"),
                ("Development", "CONTRIBUTING.md"),
                ("License", "LICENSE.md")
            });

            var movedRequirement = transitionText.Replace("- Unity 6000.7.0f1.", "")
                .Replace("## Components", "## Components\n\n- Unity 6000.7.0f1.");
            Assert.Throws<AssertionException>(() => AssertRootReadme(movedRequirement, transitionOrder, transitionContent));
            var wrongContents = transitionText.Replace("- [Overview](#overview)", "- [Requirements](#requirements)");
            Assert.Throws<AssertionException>(() => AssertRootReadme(wrongContents, transitionOrder, transitionContent));
            TestContext.Out.WriteLine("Controls rejected: requirement moved to Components; Contents order differs from body.");

            static void AssertRootReadme(string text, string[] expectedOrder, (string heading, string content)[] content) {
                var headings = Regex.Matches(text, @"(?m)^## ([^\r\n]+)")
                    .Cast<Match>().Select(match => match.Groups[1].Value).ToArray();
                Assert.That(headings, Is.EqualTo(new[] { "Contents" }.Concat(expectedOrder)), "body headings");
                var contentsStart = text.IndexOf("## Contents", StringComparison.Ordinal);
                var contentsEnd = text.IndexOf("\n## ", contentsStart + 1, StringComparison.Ordinal);
                var contents = text.Substring(contentsStart, contentsEnd - contentsStart);
                var links = Regex.Matches(contents, @"(?m)^- \[([^\]]+)\]\(#([^\)]+)\)")
                    .Cast<Match>().ToArray();
                Assert.That(links.Select(match => match.Groups[1].Value), Is.EqualTo(expectedOrder), "Contents order");
                Assert.That(links.Select(match => match.Groups[2].Value),
                    Is.EqualTo(expectedOrder.Select(heading => heading.ToLowerInvariant().Replace(' ', '-'))), "Contents anchors");
                foreach (var expected in content) {
                    var start = text.IndexOf("## " + expected.heading, StringComparison.Ordinal);
                    var next = text.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
                    var section = text.Substring(start, next < 0 ? text.Length - start : next - start);
                    Assert.That(section.Trim(), Is.Not.Empty, expected.heading);
                    Assert.That(section, Does.Contain(expected.content), expected.heading);
                }
            }
        }

    }
}