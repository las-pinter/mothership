using System.Collections;
using System.Linq;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mothership.Game.Tests
{
    public class BuilderSceneTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Builder.unity";
        private ShipBuilder _builder;

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("needs the editor to load the scene by path");
#endif
            yield return null;
            _builder = Object.FindAnyObjectByType<ShipBuilder>();
            Assert.That(_builder, Is.Not.Null, "ShipBuilder in " + ScenePath);
        }

        private PartAsset Part(string id) => _builder.Parts.Single(p => p.id == id);

        private int HullSlot(string name) =>
            Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == name);

        [UnityTest]
        public IEnumerator StartsWithTheHullAndAMarkerPerSlot()
        {
            Assert.That(_builder.DrawnBoxCount, Is.EqualTo(1));
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(10));
            yield return null;
        }

        [UnityTest]
        public IEnumerator AttachAndDetach_UpdateTheDrawing()
        {
            var hab = Part("hab-module");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), hab, out var id), Is.EqualTo(AttachResult.Ok));
            yield return null;
            Assert.That(_builder.DrawnBoxCount, Is.EqualTo(1 + hab.boxes.Length));
            Assert.That(_builder.Tree.IsBuilt(id), Is.True, "the Builder scene places parts built at once");
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(10 - 1 + hab.slots.Length));

            Assert.That(_builder.Detach(id), Is.EqualTo(1));
            yield return null;
            Assert.That(_builder.DrawnBoxCount, Is.EqualTo(1));
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(10));
        }

        [UnityTest]
        public IEnumerator Candidates_ListFittingParts_AndShowOverlapRefusals()
        {
            var top = _builder.Candidates(ShipTree.HullNode, HullSlot("Top Fore")).Select(c => c.Part.id).ToArray();
            Assert.That(top, Is.EquivalentTo(new[]
            {
                "connector-strut", "hab-module", "dock-arm", "heavy-cannon", "drop-off-bay", "fuel-depot", "maintenance-dock",
                "launch-bay", "fighter-factory", "utility-factory", "frigate-factory",
            }));

            // A hab on each starboard side slot; a strut chain from the fore hab reaches the aft hab.
            var hab = Part("hab-module");
            var strut = Part("connector-strut");
            _builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), hab, out var fore);
            _builder.Attach(ShipTree.HullNode, HullSlot("Side Aft Starboard"), hab, out _);
            var end = fore;
            var endSlot = 1; // the hab's Left slot, facing aft
            for (var i = 0; i < 4; i++)
            {
                Assert.That(_builder.Attach(end, endSlot, strut, out end), Is.EqualTo(AttachResult.Ok), "strut " + i);
                endSlot = 0;
            }

            var blocked = _builder.Candidates(end, 0).Single(c => c.Part == strut);
            Assert.That(blocked.Result, Is.EqualTo(AttachResult.Overlap));
            yield return null;
        }
    }
}
