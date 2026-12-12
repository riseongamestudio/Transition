using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("RiseOn.Transitions.Tests")]
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace RiseOn.Transitions.TestFixtures {
    internal static class EditorFixtureHooks {
        internal static Action Prepare { get; set; }
        internal static Action<string> AddressablesAdd { get; set; }
        internal static Action PayloadSetup { get; set; }
        internal static Type RuntimeChoice { get; set; }
        internal static Type EditorChoice { get; set; }
    }
}