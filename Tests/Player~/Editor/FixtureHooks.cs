using UnityEditor;
using RiseOn.Transitions.TestFixtures;

[InitializeOnLoad]
internal static class FixtureHooks {
    static FixtureHooks() {
        EditorFixtureHooks.AddressablesAdd = S1AddressablesSetup.Add;
        EditorFixtureHooks.PayloadSetup = S4Fixtures.Add;
        EditorFixtureHooks.RuntimeChoice = typeof(RuntimeChoiceTarget);
        EditorFixtureHooks.EditorChoice = typeof(EditorOnlyChoiceTarget);
    }
}