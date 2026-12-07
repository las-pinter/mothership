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
    public class SandboxSceneTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Sandbox.unity";
        private SandboxGame _game;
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
            _game = Object.FindAnyObjectByType<SandboxGame>();
            _builder = Object.FindAnyObjectByType<ShipBuilder>();
            Assert.That(_game, Is.Not.Null, "SandboxGame in " + ScenePath);
            Assert.That(_builder, Is.Not.Null, "ShipBuilder in " + ScenePath);
        }

        private int HullSlot(string name) =>
            Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == name);

        [UnityTest]
        public IEnumerator Sandbox_StartsDocked_AndShipsLaunch()
        {
            Assert.That(_game.Hub.CountInside(), Is.EqualTo(100), "everyone starts inside");
            _game.Advance(30 * 60);
            yield return null;
            var outside = Enumerable.Range(0, _game.Hub.Count).Count(_game.Hub.IsVisible);
            Assert.That(outside, Is.GreaterThan(0), "ships launched within a minute");
        }

        [UnityTest]
        public IEnumerator Paused_TheTickStays_UntilResumed()
        {
            _game.Clock.TogglePause();
            var tick = _game.World.Tick;
            yield return new WaitForSeconds(0.5f);
            Assert.That(_game.World.Tick, Is.EqualTo(tick));

            _game.Clock.TogglePause();
            yield return new WaitForSeconds(0.5f);
            Assert.That(_game.World.Tick, Is.GreaterThan(tick));
        }

        [UnityTest]
        public IEnumerator ShipClasses_HaveTheAgreedNumbers()
        {
            var defs = _game.ShipClasses.Select(c => c.ToSim()).ToDictionary(d => d.Role);
            Assert.That(defs.Keys, Is.EquivalentTo(new[] { ShipRole.Fighter, ShipRole.Miner, ShipRole.Tanker, ShipRole.Frigate }));

            var fighter = defs[ShipRole.Fighter];
            Assert.That((fighter.Size, fighter.Speed, fighter.FuelSeconds), Is.EqualTo((SizeClass.Small, 120f, 120f)));
            Assert.That(defs.Values.Select(d => (d.Role, d.Crew, d.BuildSeconds)),
                Is.EquivalentTo(new[] { (ShipRole.Fighter, 1, 10f), (ShipRole.Miner, 1, 20f), (ShipRole.Tanker, 2, 20f), (ShipRole.Frigate, 10, 90f) }));
            Assert.That(defs.Values.Select(d => (d.Role, d.Hp)),
                Is.EquivalentTo(new[] { (ShipRole.Fighter, 100f), (ShipRole.Miner, 150f), (ShipRole.Tanker, 200f), (ShipRole.Frigate, 1500f) }), "M6 study Q28");
            Assert.That(fighter.Hardpoints.Count, Is.EqualTo(1));
            var gun = fighter.Hardpoints[0];
            Assert.That((gun.Weapon.Damage, gun.Weapon.ShotsPerSecond, gun.Weapon.Range, gun.Weapon.ShotSpeed, gun.HalfAngleDegrees),
                Is.EqualTo((10f, 2f, 600f, 800f, 5f)), "fighter gun, M6 study Q28 and Q33");
            Assert.That(System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, gun.Local.Rotation).X, Is.EqualTo(1f).Within(1e-5f), "along the bow");
            var turrets = defs[ShipRole.Frigate].Hardpoints;
            Assert.That(turrets.Select(m => (m.Weapon.Damage, m.Weapon.ShotsPerSecond, m.Weapon.Range, m.Weapon.ShotSpeed, m.HalfAngleDegrees)),
                Is.EqualTo(Enumerable.Repeat((15f, 1.5f, 900f, 700f, 90f), 3)), "three Light Turrets");
            Assert.That(defs[ShipRole.Miner].Hardpoints, Is.Empty);
            Assert.That(defs[ShipRole.Tanker].Hardpoints, Is.Empty);
            var frigate = defs[ShipRole.Frigate];
            Assert.That((frigate.Size, frigate.Speed, frigate.FuelSeconds), Is.EqualTo((SizeClass.Large, 50f, 600f)));
            var miner = defs[ShipRole.Miner];
            Assert.That((miner.Size, miner.Speed, miner.FuelSeconds, miner.Cargo), Is.EqualTo((SizeClass.Medium, 60f, 240f, 10)));
            var tanker = defs[ShipRole.Tanker];
            Assert.That((tanker.Size, tanker.Speed, tanker.FuelSeconds, tanker.FuelCargoTanks, tanker.PumpSecondsPerTank),
                Is.EqualTo((SizeClass.Medium, 50f, 300f, 4, 5f)));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Sandbox_TicksWithAHundredCivilians()
        {
            var start = _game.Hub.Tick;
            yield return new WaitForSeconds(0.5f);
            Assert.That(_game.Hub.Tick, Is.GreaterThan(start));
            Assert.That(_game.Hub.Count, Is.EqualTo(100));
        }

        [UnityTest]
        public IEnumerator AddCivilians_AddsTen()
        {
            Assert.That(_game.Hub.AddCivilians(10), Is.EqualTo(10));
            yield return null;
            Assert.That(_game.Hub.Count, Is.EqualTo(110));
        }

        [UnityTest]
        public IEnumerator ADropOffAndALaunchBay_StartNoCivilianMining()
        {
            var dropOff = _builder.Parts.Single(p => p.id == "drop-off-bay");
            var launch = _builder.Parts.Single(p => p.id == "launch-bay");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), dropOff, out _, asSite: false), Is.EqualTo(AttachResult.Ok));
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Aft Starboard"), launch, out _, asSite: false), Is.EqualTo(AttachResult.Ok));
            _game.Advance(30 * 360);
            yield return null;

            Assert.That(_game.Hub.Resources, Is.Zero, "only built miners mine");
        }

        [UnityTest]
        public IEnumerator AddShip_TakesCrew_AndIsRefusedWithoutEnough()
        {
            var launch = _builder.Parts.Single(p => p.id == "launch-bay");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Aft Starboard"), launch, out _, asSite: false), Is.EqualTo(AttachResult.Ok));
            _game.Advance(1);
            var tanker = _game.ShipClasses.Single(c => c.role == ShipRole.Tanker);
            var population = _game.Hub.Population;

            Assert.That(_game.Panels.AddShip(tanker), Is.GreaterThanOrEqualTo(0));
            Assert.That(_game.Hub.Population, Is.EqualTo(population - 2));

            _game.Hub.TakeCrew(_game.Hub.Population - 1);
            Assert.That(_game.Panels.AddHint(tanker), Does.Contain("crew"));
            Assert.That(_game.Panels.AddShip(tanker), Is.EqualTo(-1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlacedPart_IsASite_ThatTheDronesBuild()
        {
            var hab = _builder.Parts.Single(p => p.id == "hab-module");
            Assert.That(_builder.Attach(ShipTree.HullNode, HullSlot("Side Fore Starboard"), hab, out var node), Is.EqualTo(AttachResult.Ok));
            yield return null;
            Assert.That(_builder.Tree.IsBuilt(node), Is.False);
            Assert.That(_builder.SiteBarCount, Is.EqualTo(1));

            _game.Advance(30 * 120);
            yield return null;

            Assert.That(_builder.Tree.IsBuilt(node), Is.True);
            Assert.That(_builder.SiteBarCount, Is.Zero);
            Assert.That(_game.World.Construction.Count, Is.EqualTo(6));
        }

        [UnityTest]
        public IEnumerator AddFrigate_AppearsOutside_WithItsModel()
        {
            var frigateClass = _game.ShipClasses.Single(c => c.role == ShipRole.Frigate);

            var ship = _game.Panels.AddShip(frigateClass);
            yield return null;

            Assert.That(ship, Is.GreaterThanOrEqualTo(0), "a frigate needs no Launch Bay");
            Assert.That(_game.World.Fleet.IsVisible(ship), Is.True);
            Assert.That(_game.Models.BoxCount("frigate"), Is.EqualTo(8), "hull 2 boxes, three turrets of 2");
        }

        [UnityTest]
        public IEnumerator StartsInCommandMode_AndBuildModeShowsTheSlotMarkers()
        {
            Assert.That(_builder.BuildMode, Is.False);
            Assert.That(_game.Commands.Active, Is.True);
            Assert.That(_builder.SlotMarkerCount, Is.EqualTo(0));
            _builder.BuildMode = true;
            yield return null;
            Assert.That(_builder.SlotMarkerCount, Is.GreaterThan(0));
            Assert.That(_game.Commands.Active, Is.False);
        }
    }
}
