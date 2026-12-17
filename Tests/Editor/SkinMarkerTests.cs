using System;
using System.IO;
using NUnit.Framework;

namespace RiseOn.Transition.Tests {
    public sealed class SkinMarkerTests {
        [TestCase(true, 0)]
        [TestCase(true, 1)]
        [TestCase(true, 37)]
        [TestCase(false, -1)]
        public void AMarkerRestoresTheExactSkinAfterAnInterruptedSwitch(bool had, int value) {
            var path = Path.Combine(FixtureProject.WorkDirectory, "skin-marker-" + Guid.NewGuid().ToString("N") + ".txt");
            // Begin with a different private value so a no-op restore cannot pass.
            var present = !had;
            var stored = value + 1;
            var sets = 0;
            var deletes = 0;
            try {
                File.WriteAllText(path, had + ":" + value);
                TransitionCapture.RestoreThemeMarkerForTests(path, Set, Delete);
                Assert.That(present, Is.EqualTo(had));
                Assert.That(present ? stored : -1, Is.EqualTo(had ? value : -1));
                Assert.That(File.Exists(path), Is.False);
                Assert.That(sets, Is.EqualTo(had ? 1 : 0));
                Assert.That(deletes, Is.EqualTo(had ? 0 : 1));
                TransitionCapture.RestoreThemeMarkerForTests(path, Set, Delete);
                Assert.That(sets + deletes, Is.EqualTo(1), "A consumed marker cannot restore twice.");
            } finally {
                if (File.Exists(path)) File.Delete(path);
            }
            void Set(int skin) { present = true; stored = skin; sets++; }
            void Delete() { present = false; stored = -1; deletes++; }
        }

        [TestCase("invalid")]
        [TestCase("True:invalid")]
        [TestCase("invalid:1")]
        public void CorruptMarkersRemainAvailableWithoutChangingTheStore(string marker) {
            var path = Path.Combine(FixtureProject.WorkDirectory, "skin-marker-" + Guid.NewGuid().ToString("N") + ".txt");
            var writes = 0;
            try {
                File.WriteAllText(path, marker);
                Assert.Catch(() => TransitionCapture.RestoreThemeMarkerForTests(path, _ => writes++, () => writes++));
                Assert.That(writes, Is.Zero);
                Assert.That(File.ReadAllText(path), Is.EqualTo(marker));
            } finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}