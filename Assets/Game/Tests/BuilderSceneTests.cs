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
        private const int HullSlots = 16;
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
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(HullSlots));
            yield return null;
        }

        [UnityTest]
        public IEnumerator EachBay_HasAnOpenTunnel_ClosedByADarkPlate()
        {
            yield return null;
            var hull = Object.FindObjectsByType<PartMarker>(FindObjectsSortMode.None).Where(m => m.Node == ShipTree.HullNode)
                .Select(m => m.GetComponent<Renderer>().bounds).ToArray();
            Assert.That(hull.Length, Is.GreaterThan(1), "the hull box is drawn in pieces around its bay tunnels");
            foreach (var bay in _builder.Tree.Bays())
            {
                var door = PartConverter.ToUnity(bay.Launch.Position);
                var inward = -(PartConverter.ToUnity(bay.Launch.Rotation) * Vector3.forward);
                var inside = door + inward * (0.5f * bay.Def.TunnelDepth);
                Assert.That(hull.Any(b => b.Contains(inside)), Is.False, $"bay {bay.Id}: the tunnel is open");
                Assert.That(hull.Any(b => b.Contains(door + inward * (bay.Def.TunnelDepth + 5f))), Is.True, $"bay {bay.Id}: hull behind the tunnel");
            }

            foreach (var door in _builder.Tree.Doors())
            {
                var opening = PartConverter.ToUnity(door.Pose.Position);
                var inward = -PartConverter.ToUnity(door.Outward);
                Assert.That(hull.Any(b => b.Contains(opening + inward * (0.5f * DoorDef.Depth))), Is.False, $"door {door.Id}: the tunnel is open");
                Assert.That(hull.Any(b => b.Contains(opening + inward * (DoorDef.Depth + 5f))), Is.True, $"door {door.Id}: hull behind it");
            }

            // Civilian doors (M6b) get the same dark tunnel as the bays.
            var openings = _builder.Tree.Bays().Count + _builder.Tree.Doors().Count;
            Assert.That(_builder.Tree.Doors().Count, Is.EqualTo(4));
            var plates = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t => t.name == "Tunnel end");
            Assert.That(plates, Is.EqualTo(openings));

            // Inside, the tunnel is dark: four dark liners per opening, and they leave the middle open.
            yield return null; // removed colliders are gone after the frame
            var walls = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.name == "Tunnel wall").ToArray();
            Assert.That(walls.Length, Is.EqualTo(4 * openings));
            var block = new MaterialPropertyBlock();
            foreach (var wall in walls)
            {
                wall.GetPropertyBlock(block);
                Assert.That(block.GetColor("_BaseColor").maxColorComponent, Is.LessThan(0.1f), "dark liner");
                Assert.That(wall.GetComponent<Collider>() == null, Is.True, "clicks reach the hull"); // Unity null: destroyed
            }

            foreach (var bay in _builder.Tree.Bays())
            {
                var middle = PartConverter.ToUnity(bay.Launch.Position)
                    - PartConverter.ToUnity(bay.Launch.Rotation) * Vector3.forward * (0.5f * bay.Def.TunnelDepth);
                Assert.That(walls.Any(w => w.bounds.Contains(middle)), Is.False, $"bay {bay.Id}: liners leave the tunnel open");
            }
        }

        [UnityTest]
        public IEnumerator AttachAndDetach_UpdateTheDrawing()
        {
            var hab = Part("hab-module");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), hab, out var id), Is.EqualTo(AttachResult.Ok));
            yield return null;
            Assert.That(_builder.DrawnBoxCount, Is.EqualTo(1 + hab.boxes.Length));
            Assert.That(_builder.Tree.IsBuilt(id), Is.True, "the Builder scene places parts built at once");
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(HullSlots - 1 + hab.slots.Length));

            Assert.That(_builder.Detach(id), Is.EqualTo(1));
            yield return null;
            Assert.That(_builder.DrawnBoxCount, Is.EqualTo(1));
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(HullSlots));
        }

        [UnityTest]
        public IEnumerator EverySlotOfTheHull_TakesItsLargestPart_AllAtOnce()
        {
            var large = new[] { "Top Fore", "Top Aft", "Bottom Fore", "Bottom Aft" };
            var medium = new[]
            {
                "Side Fore Starboard", "Side Aft Starboard", "Side Fore Port", "Side Aft Port",
                "Side Bow Starboard", "Side Stern Starboard", "Side Bow Port", "Side Stern Port",
            };

            foreach (var slot in large)
            {
                Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot(slot), Part("frigate-factory"), out _), Is.EqualTo(AttachResult.Ok), slot);
            }

            foreach (var slot in medium)
            {
                Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot(slot), Part("launch-bay"), out _), Is.EqualTo(AttachResult.Ok), slot);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator Candidates_ListFittingParts_AndShowOverlapRefusals()
        {
            var top = _builder.Candidates(ShipTree.HullNode, HullSlot("Top Fore")).Select(c => c.Part.id).ToArray();
            Assert.That(top, Is.EquivalentTo(new[]
            {
                "hab-module", "dock-arm", "heavy-cannon", "drop-off-bay", "fuel-depot", "maintenance-dock",
                "launch-bay", "fighter-factory", "utility-factory", "frigate-factory",
            }));

            // Habs on two neighbouring starboard side slots: a Light Turret on the fore hab's side hardpoint that faces
            // the bow hab runs into it; on the other side hardpoint it fits.
            var hab = Part("hab-module");
            var turret = Part("light-turret");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), hab, out var fore), Is.EqualTo(AttachResult.Ok));
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Bow Starboard"), hab, out _), Is.EqualTo(AttachResult.Ok));
            var results = new[] { 0, 1 }.Select(slot => _builder.Candidates(fore, slot).Single(c => c.Part == turret).Result);
            Assert.That(results, Is.EquivalentTo(new[] { AttachResult.Ok, AttachResult.Overlap }));
            yield return null;
        }

        [UnityTest]
        public IEnumerator WeaponParts_AreDrawnInTheHullColour_OtherPartsInTheirOwn()
        {
            var cannon = Part("heavy-cannon");
            var hab = Part("hab-module");
            Assert.That(cannon.color, Is.Not.EqualTo(ColorOf("Box 0")), "the cannon's own colour differs from the hull's");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Top Fore"), cannon, out var gun), Is.EqualTo(AttachResult.Ok));
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), hab, out var home), Is.EqualTo(AttachResult.Ok));
            yield return null;

            Assert.That(ColorOf("Box " + gun), Is.EqualTo(ColorOf("Box 0")));
            Assert.That(ColorOf("Box " + home), Is.EqualTo(hab.color));
        }

        private Color ColorOf(string boxName)
        {
            var box = _builder.transform.Cast<Transform>().First(t => t.name == boxName);
            var block = new MaterialPropertyBlock();
            box.GetComponent<MeshRenderer>().GetPropertyBlock(block);
            return block.GetColor(Shader.PropertyToID("_BaseColor"));
        }
    }
}
