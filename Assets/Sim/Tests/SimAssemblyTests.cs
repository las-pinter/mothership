using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Mothership.Sim.Tests
{
    public class SimAssemblyTests
    {
        [Test]
        public void SimAssembly_ReferencesNoUnityAssembly()
        {
            var unityReferences = typeof(SimAssembly).Assembly
                .GetReferencedAssemblies()
                .Select(reference => reference.Name)
                .Where(name => name.StartsWith("UnityEngine") || name.StartsWith("UnityEditor"))
                .ToList();

            Assert.That(unityReferences, Is.Empty);
        }

        [Test]
        public void SimAssemblyDefinition_HasNoEngineReferences()
        {
            var json = File.ReadAllText("Assets/Sim/Mothership.Sim.asmdef");
            var definition = JsonUtility.FromJson<AssemblyDefinition>(json);

            Assert.That(definition.noEngineReferences, Is.True);
        }

        // Only the field under test; JsonUtility ignores the rest of the file.
        private class AssemblyDefinition
        {
            public bool noEngineReferences;
        }
    }
}
