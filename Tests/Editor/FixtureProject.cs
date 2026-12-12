using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;

namespace RiseOn.Transitions.Tests {
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    internal sealed class RequiresFixtureProjectAttribute : Attribute, ITestAction {
        public bool Content { get; set; }
        public ActionTargets Targets => ActionTargets.Test;
        public void BeforeTest(ITest test) => FixtureProject.Require(Content);
        public void AfterTest(ITest test) { }
    }

    internal static class FixtureProject {
        internal static void Require(bool content = false) {
            RequireSetup(PlayerGraph.Contains(typeof(AssetTarget)), "RiseOn.Transitions.TestFixtures must be a runtime assembly in the Player graph.");
            if (content) RequireSetup(EditorFixtureHooks.AddressablesAdd is not null, "Install Tests/Player~/Editor/S1AddressablesSetup.cs and build the fixture Addressables content.");
        }

        internal static string WorkDirectory {
            get {
                var path = Environment.GetEnvironmentVariable("S1_WORK_DIRECTORY") ?? Path.GetFullPath("Temp/TransitionsFixtureTests");
                Directory.CreateDirectory(path);
                return path;
            }
        }

        internal static void RequireSetup(bool present, string setup) {
            if (!present) Assert.Inconclusive("Missing fixture setup: " + setup + " See Tests/README.md, Fixture project contract.");
        }
    }
}