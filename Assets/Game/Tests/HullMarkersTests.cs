using System.Collections;
using System.Linq;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Game.Sandbox;
using Mothership.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mothership.Game.Tests
{
    /// <summary>The markers of bays, berths, platforms, factory exits and the drone hatch in the sandbox scene.</summary>
    public class HullMarkersTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Sandbox.unity";
        private SandboxGame _game;
        private ShipBuilder _builder;

        private World World => _game.World;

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
            _game = Object.FindAnyObjectByType<SandboxGame>();
            _builder = Object.FindAnyObjectByType<ShipBuilder>();
            _game.Clock.TogglePause(); // the tests step the sim themselves
        }

        private int Attach(string id, string slotName, bool asSite = false)
        {
            var slot = Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == slotName);
            Assert.That(_builder.Attach(ShipTree.HullNode, slot, _builder.Parts.Single(p => p.id == id), out var node, asSite),
                Is.EqualTo(AttachResult.Ok), id);
            return node;
        }

        private HullMarker[] Refresh(float seconds = 1f)
        {
            _game.HullMarkers.Update(World, seconds);
            return _game.HullMarkers.Markers.ToArray();
        }

        private HullMarker Single(MarkerKind kind) => Refresh().Single(m => m.Kind == kind);

        [UnityTest]
        public IEnumerator Markers_CoverEveryBayBerthPlatformExit_AndTheHatch()
        {
            Attach("launch-bay", "Side Aft Starboard");
            Attach("dock-arm", "Top Aft"); // Large parts need the top slots
            Attach("fuel-depot", "Side Aft Port");
            Attach("drop-off-bay", "Side Fore Port");
            Attach("frigate-factory", "Top Fore");
            _game.Advance(1);

            var markers = Refresh();

            var bays = World.Bays.Bays;
            Assert.That(markers.Where(m => m.Kind == MarkerKind.CivilianBay || m.Kind == MarkerKind.MilitaryBay).Select(m => m.Id),
                Is.EquivalentTo(bays.Select(b => b.Id)));
            Assert.That(markers.Count(m => m.Kind == MarkerKind.MilitaryBay), Is.EqualTo(bays.Count(b => b.Def.Class == BayClass.MilitaryUtility)));
            foreach (var facility in World.Facilities.Facilities)
            {
                var expected = facility.Def.Type == FacilityType.Platform ? 1 : facility.Def.Berths;
                Assert.That(markers.Count(m => m.Id == facility.Node && m.Kind != MarkerKind.FactoryExit && m.Kind != MarkerKind.CivilianDoor),
                    Is.EqualTo(expected),
                    facility.Def.Type.ToString());
            }

            Assert.That(markers.Count(m => m.Kind == MarkerKind.Platform), Is.EqualTo(1));
            Assert.That(markers.Where(m => m.Kind == MarkerKind.FactoryExit).Select(m => m.Id),
                Is.EquivalentTo(World.Tree.Factories().Select(f => f.Node)));
            Assert.That(markers.Count(m => m.Kind == MarkerKind.DroneHatch), Is.EqualTo(1));
            yield return null; // and they draw without errors
        }

        [UnityTest]
        public IEnumerator EveryCivilianDoor_HasAFrameMarker_AndABuiltHabModuleAddsTwo()
        {
            _game.Advance(1);
            var doors = Refresh().Where(m => m.Kind == MarkerKind.CivilianDoor).ToArray();
            Assert.That(doors.Select(m => m.Id), Is.EquivalentTo(World.Doors.Select(d => d.Id)));
            Assert.That(doors.Length, Is.EqualTo(4));
            foreach (var marker in doors)
            {
                var door = World.Doors.Single(d => d.Id == marker.Id);
                Assert.That(Vector3.Distance(marker.Position, PartConverter.ToUnity(door.Pose.Position)), Is.LessThan(0.01f));
            }

            Attach("hab-module", "Side Fore Starboard");
            _game.Advance(1);
            Assert.That(Refresh().Count(m => m.Kind == MarkerKind.CivilianDoor), Is.EqualTo(6));
            yield return null; // and they draw without errors
        }

        [UnityTest]
        public IEnumerator BayDoor_OpensForALaunch_AndClosesAfterIt()
        {
            Attach("launch-bay", "Side Aft Starboard");
            _game.Advance(1);
            var closed = Single(MarkerKind.MilitaryBay);
            var fighter = _game.ShipClasses.Single(c => c.role == ShipRole.Fighter);

            _game.Panels.AddShip(fighter);
            _game.Advance(1);
            var open = Single(MarkerKind.MilitaryBay);
            var opening = _game.HullMarkers.DoorOpening(MarkerKind.MilitaryBay, open.Id);
            _game.Advance(30 * 10);
            var after = Single(MarkerKind.MilitaryBay);

            Assert.That((closed.DoorOpen, closed.Lit, closed.Active), Is.EqualTo((false, true, false)), "idle: closed, a slot free");
            Assert.That((open.DoorOpen, open.Active, opening), Is.EqualTo((true, true, 1f)), "launching: open and blinking");
            Assert.That((after.DoorOpen, _game.HullMarkers.DoorOpening(MarkerKind.MilitaryBay, after.Id)), Is.EqualTo((false, 0f)));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Hatch_FlashesWhenADroneLeaves()
        {
            var before = Single(MarkerKind.DroneHatch);

            Attach("hab-module", "Side Fore Starboard", asSite: true);
            _game.Advance(1);
            var leaving = Single(MarkerKind.DroneHatch);

            Assert.That(before.Active, Is.False);
            Assert.That(leaving.Active, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FactoryExits_SitOnTheFactoryFace_OrLieOnThePad()
        {
            var utility = Attach("utility-factory", "Side Fore Starboard");
            var frigate = Attach("frigate-factory", "Top Fore");
            _game.Advance(1);

            var markers = Refresh();

            var face = markers.Single(m => m.Kind == MarkerKind.FactoryExit && m.Id == utility);
            var exit = World.Tree.Factories().Single(f => f.Node == utility).Exit;
            var outward = face.Rotation * Vector3.forward;
            var simExit = new Vector3(exit.Position.X, exit.Position.Y, exit.Position.Z);
            Assert.That(Vector3.Dot(simExit - face.Position, outward), Is.EqualTo(8f).Within(0.01f),
                "the data exit is 10 m in front of the face; the frame sits 2 m in front of it");
            Assert.That(face.OnPad, Is.False);
            Assert.That(face.Size.x, Is.EqualTo(54f).Within(0.01f), "90 % of the 60 x 60 face");
            Assert.That(face.Size.y, Is.EqualTo(54f).Within(0.01f));

            var pad = markers.Single(m => m.Kind == MarkerKind.FactoryExit && m.Id == frigate);
            Assert.That(pad.OnPad, Is.True);
            yield return null; // and they draw without errors
        }

        [UnityTest]
        public IEnumerator BayLights_GreenOnTheLeft_BlinkingOnTheRight_SeenFromOutside()
        {
            Attach("launch-bay", "Side Aft Starboard");
            _game.Advance(1);
            var bay = Single(MarkerKind.MilitaryBay);
            var shapes = new System.Collections.Generic.List<(Color Color, Matrix4x4 Matrix)>();

            _game.HullMarkers.Draw((c, m) => shapes.Add((c, m)), 0f);

            var green = shapes.Select(s => (s.Color, Position: s.Matrix.GetPosition()))
                .Single(s => s.Color == HullMarkers.LightOn && Vector3.Distance(s.Position, bay.Position) < 60f).Position;
            var outward = bay.Rotation * Vector3.forward;
            var viewerRight = Vector3.Cross(Vector3.up, -outward); // looking at the bay along -outward
            Assert.That(Vector3.Dot(green - bay.Position, viewerRight), Is.LessThan(0f), "green is on the viewer's left");
            yield return null;
        }

        [UnityTest]
        public IEnumerator FactoryExit_FlashesWhenAShipIsReleased()
        {
            Attach("launch-bay", "Side Aft Starboard");
            var factory = Attach("utility-factory", "Side Fore Starboard");
            _game.Advance(1);
            World.Production.Enqueue(factory, _game.ShipClasses.Single(c => c.role == ShipRole.Miner).ToSim());
            var building = Single(MarkerKind.FactoryExit);

            for (var i = 0; i < 30 * 60 && World.Fleet.Count == 0; i++)
            {
                _game.Advance(1);
            }

            var released = Single(MarkerKind.FactoryExit);

            Assert.That(building.Active, Is.False);
            Assert.That(World.Fleet.Count, Is.EqualTo(1));
            Assert.That(released.Active, Is.True);
            yield return null;
        }
    }
}
