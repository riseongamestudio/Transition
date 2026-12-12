using RiseOn.Transitions;
using RiseOn.Transitions.TestFixtures;
using UnityEngine.Scripting;
namespace Odd {
    public class SourceTarget {
        public float Value { get; set; }
        public float Unused { get; set; }
    }
    public static class Bridge {
        [Preserve] public static System.Type NodeType => typeof(TransitionProperty<SourceTarget, float>);
        [Preserve] public static void Run(object node) {
            LinkerProbe.Node<SourceTarget>("Value");
            LinkerProbe.Apply<SourceTarget>(node, "Value");
        }
    }
}