using System;
using System.Reflection;
using NUnit.Framework;

namespace RiseOn.Transitions.Tests {
    [EditorResources]
    public sealed class OperationRegistryTests {
        private sealed class ReferenceAssembly : Assembly {
            private readonly AssemblyName[] references;

            public ReferenceAssembly(Assembly reference) {
                references = new[] { reference.GetName() };
            }

            public override AssemblyName[] GetReferencedAssemblies() {
                return references;
            }
        }

        [Test]
        public void ReachesPackThroughAnotherLoadedAssembly() {
            var pack = typeof(IOperation).Assembly;
            var plugin = new ReferenceAssembly(typeof(OperationRegistryTests).Assembly);
            Assert.That(plugin.GetReferencedAssemblies()[0].Name, Is.Not.EqualTo(pack.GetName().Name));
            Assert.That(OperationRegistry.Reaches(plugin, pack), Is.True);
        }

        [TestCase(typeof(IOperation), true)]
        [TestCase(typeof(string), false)]
        public void ReachabilityDistinguishesDirectAndUnrelatedReferences(Type reference, bool expected) {
            Assert.That(OperationRegistry.Reaches(new ReferenceAssembly(reference.Assembly), typeof(IOperation).Assembly), Is.EqualTo(expected));
        }
    }
}