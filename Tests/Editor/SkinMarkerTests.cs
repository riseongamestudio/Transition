using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;

namespace RiseOn.Transitions.Tests {
    public sealed class SkinMarkerTests {
        [Test]
        public void AMarkerRestoresTheExactSkinAfterAnInterruptedSwitch() {
            var path = TransitionCapture.ThemeMarkerPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var had = EditorPrefs.HasKey("UserSkin");
            var value = EditorPrefs.GetInt("UserSkin", -1);
            try {
                File.WriteAllText(path, had + ":" + value);
                TransitionCapture.RestoreThemeMarkerForTests();
                Assert.That(EditorPrefs.HasKey("UserSkin"), Is.EqualTo(had));
                Assert.That(EditorPrefs.GetInt("UserSkin", -1), Is.EqualTo(value));
                Assert.That(File.Exists(path), Is.False);
            } finally {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}