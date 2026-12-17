using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class SerializedScanCacheTests {
        [Test, RequiresFixtureProject]
        public void PersistentEdgeCacheReusesSnapshotsWithoutChangingTraversalAndNewScansSeeEdits() {
            const string folder = "Assets/SerializedScanCacheTests";
            AssetDatabase.CreateFolder("Assets", "SerializedScanCacheTests");
            try {
                var host = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<SerializedWalkHost>());
                var linked = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<SerializedWalkHost>());
                host.bytes = new byte[100000];
                host.linkedObjects = new Object[] { linked };
                linked.linkedObjects = new Object[] { host };
                EditorResourcesAttribute.CreateAsset(host, folder + "/Graph.asset");
                AssetDatabase.AddObjectToAsset(linked, host);
                AssetDatabase.SaveAssets();
                var expected = PlayerGraph.Objects(new[] { host }, true).ToArray();
                var cache = new Dictionary<Object, Object[]>();
                Assert.That(PlayerGraph.Objects(new[] { host }, true, cache).ToArray(), Is.EqualTo(expected));
                var edges = cache[host];
                Assert.That(PlayerGraph.Objects(new[] { host }, true, cache).ToArray(), Is.EqualTo(expected));
                Assert.That(cache[host], Is.SameAs(edges), "Repeated roots reuse serialized edges within a scan.");
                host.linkedObjects = new Object[0];
                Assert.That(PlayerGraph.Objects(new[] { host }, true, new Dictionary<Object, Object[]>()).ToArray(), Is.EqualTo(new Object[] { host }), "Fresh scans must read edits.");
            } finally { AssetDatabase.DeleteAsset(folder); }
        }
    }
}