using System.IO;
using NUnit.Framework;

namespace RiseOn.Transition.Tests {
    public sealed class ReviewRound9Tests {
        private static string Root => Path.GetFullPath("Packages/com.riseon.transition");

        [Test]
        public void BuildCallbacksCarryAnOwnerAndUnsubscribeThatOwner() {
            var source = File.ReadAllText(Path.Combine(Root, "Editor/Addressables/AddressableLinkerBuild.cs"));
            StringAssert.Contains("BuildScope", source);
            StringAssert.Contains("Generation", source);
            StringAssert.Contains("scope.Delay", source);
            StringAssert.Contains("scope.Completed", source);
            StringAssert.Contains("buildCompleted -= scope.Completed", source);
        }

        [Test]
        public void PackObjectFieldsOwnKeyboardActivation() {
            var transitions = File.ReadAllText(Path.Combine(Root, "Editor/Assets/TransitionAssetPicker.cs"));
            var target = File.ReadAllText(Path.Combine(Root, "Editor/Utils/TargetFieldUtils.cs"));
            var serializables = File.ReadAllText(Path.GetFullPath("Packages/com.riseon.serialization/Editor/SerObject/SerObjectDrawer.cs"));
            foreach (var source in new[] { transitions, target, serializables }) {
                StringAssert.Contains("IsPickerActivation", source);
                StringAssert.Contains("SetNextControlName", source);
            }
            StringAssert.Contains("PickerOpening.Open", target);
            var opening = File.ReadAllText(Path.Combine(Root, "Editor/Utils/PickerOpening.cs"));
            StringAssert.Contains("return ChoiceSearchWindow.Open(under, title, choices, picked, onCanceled, mode, selected, search)", opening);
            StringAssert.Contains("ObjectSearchWindow.Open", serializables);
        }

        [Test]
        public void PlayerHarnessUsesTheProductionDependencyKeyAndExplicitRoots() {
            var content = File.ReadAllText(Path.Combine(Root, "Tests/Player~/Editor/S6Content.cs"));
            var setup = File.ReadAllText(Path.Combine(Root, "Tests/Player~/Editor/S3SandboxSetup.py"));
            StringAssert.Contains("LinkerSceneCache.DependencyKey", content);
            Assert.That(content, Does.Not.Contain("Scenes/v7"));
            StringAssert.Contains("--transitions-root", setup);
            StringAssert.Contains("--serializables-root", setup);
            Assert.That(setup, Does.Not.Contain("D:/Unity/Projects/Transitions"));
            Assert.That(setup, Does.Not.Contain("D:/Unity/Projects/Serializables"));
        }

        [Test]
        public void NarrowLabelsUseOneEllipsizedLabelWithTooltip() {
            var source = File.ReadAllText(Path.Combine(Root, "Editor/Utils/TargetFieldUtils.cs"));
            StringAssert.Contains("TextClipping.Ellipsis", source);
            Assert.That(source, Does.Not.Contain("\"...\""));
            StringAssert.Contains("new GUIContent(text, icon, text)", source);
        }
    }
}