using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Wrecks: what a destroyed ship leaves behind. A quarter of the ship's HP, solid for shots, broken by fire,
    /// cleared by a button, and cleared by the construction drones when near the hull (after the building sites).</summary>
    public class WreckTests
    {
        private static readonly WeaponDef Gun = new WeaponDef(10f, 1f, 600f, 2000f);

        private static ShipClassDef Frigate() =>
            new ShipClassDef("frigate", "Frigate", ShipRole.Frigate, SizeClass.Large, 50f, 600f, crew: 10, hp: 1500f);

        private static BodyRef Shooter => new BodyRef(BodyKind.Enemy, 99);

        /// <summary>An enemy destroyed at the point: its wreck's number.</summary>
        private static int WreckAt(World world, Vector3 point, ShipClassDef def = null)
        {
            var enemy = world.Enemies.Spawn(def ?? Fighter(), 1, point)[0];
            Assert.That(world.Enemies.Damage(enemy, 1e6f), Is.True);
            Assert.That(world.Wrecks.Alive, Is.GreaterThan(0));
            return Enumerable.Range(0, world.Wrecks.Count).Last(world.Wrecks.IsAlive);
        }

        [Test]
        public void ADestroyedShip_LeavesAWreck_WithAQuarterOfItsHp_WhereItDied()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter());
            Run(world, 40f);
            var at = world.Fleet.Positions[ship];
            world.Fleet.Damage(ship, 1000f);
            Assert.That(world.Wrecks.Alive, Is.EqualTo(1));
            Assert.That(world.Wrecks.Positions[0], Is.EqualTo(at));
            Assert.That(world.Wrecks.HpOf(0), Is.EqualTo(25f));
            Assert.That(world.Wrecks.SideOf(0), Is.EqualTo(BodyKind.Player));
            Assert.That(world.Wrecks.SizeOf(0), Is.EqualTo(SizeClass.Small));

            var wreck = WreckAt(world, new Vector3(3000f, 0f, 0f), Frigate());
            Assert.That(world.Wrecks.HpOf(wreck), Is.EqualTo(375f));
            Assert.That(world.Wrecks.SideOf(wreck), Is.EqualTo(BodyKind.Enemy));
            Assert.That(world.Wrecks.SizeOf(wreck), Is.EqualTo(SizeClass.Large));
        }

        [Test]
        public void AWreck_KeepsItsShipClass_AndItsStartingHp_WhenHit()
        {
            var (_, world) = Setup();
            var frigate = Frigate();
            var wreck = WreckAt(world, new Vector3(3000f, 0f, 0f), frigate);
            world.Wrecks.Damage(wreck, 100f);
            Assert.That(world.Wrecks.ClassOf(wreck), Is.SameAs(frigate));
            Assert.That(world.Wrecks.MaxHpOf(wreck), Is.EqualTo(375f));
            Assert.That(world.Wrecks.HpOf(wreck), Is.EqualTo(275f));
        }

        [Test]
        public void CiviliansAndTheMothership_LeaveNoWreck()
        {
            var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 50));
            var world = hub.World;
            Run(world, 5f);
            var civilian = Enumerable.Range(0, hub.Count).First(hub.IsVisible);
            Assert.That(hub.Damage(civilian, 1e6f), Is.True);
            Assert.That(world.DamageMothership(1e9f), Is.True);
            Assert.That(world.Wrecks.Alive, Is.Zero);
        }

        [Test]
        public void AWreck_StopsAShot_AndBreaksAtZero()
        {
            var (_, world) = Setup();
            var wreck = WreckAt(world, new Vector3(0f, 0f, 2000f));
            var behind = world.Enemies.Spawn(Fighter(), 1, new Vector3(0f, 0f, 1800f))[0];
            var line = world.Enemies.Positions[behind].Y;
            world.Shots.Fire(Shooter, new Vector3(0f, world.Wrecks.Positions[wreck].Y, 2300f), -Vector3.UnitZ, Gun);
            Run(world, 1f);
            Assert.That(world.Wrecks.HpOf(wreck), Is.EqualTo(15f), "the wreck took the shot");
            Assert.That(world.Enemies.HpOf(behind), Is.EqualTo(100f));

            Assert.That(world.Wrecks.Damage(wreck, 15f), Is.True, "it breaks at zero");
            Assert.That(world.Wrecks.IsAlive(wreck), Is.False);
            Assert.That(world.Wrecks.Alive, Is.Zero);
            world.Shots.Fire(Shooter, new Vector3(0f, line, 2300f), -Vector3.UnitZ, Gun);
            Run(world, 1f);
            Assert.That(world.Enemies.HpOf(behind), Is.EqualTo(90f), "nothing in the way any more");
        }

        [Test]
        public void ClearWrecks_RemovesThemAll_AndTheirNumbersAreReused()
        {
            var (_, world) = Setup();
            WreckAt(world, new Vector3(2000f, 0f, 0f));
            WreckAt(world, new Vector3(2500f, 0f, 0f));
            Assert.That(world.Wrecks.Alive, Is.EqualTo(2));
            world.Wrecks.Clear();
            Assert.That(world.Wrecks.Alive, Is.Zero);
            Assert.That(WreckAt(world, new Vector3(3000f, 0f, 0f)), Is.EqualTo(0));
        }

        [Test]
        public void TheWreckCap_RefusesMoreWrecks()
        {
            var config = Hub.HubTestKit.Config(start: 0);
            config.MaxWrecks = 2;
            var world = new World(config, new ShipTree(TestShapes.Hull()));
            for (var i = 0; i < 3; i++)
            {
                var enemy = world.Enemies.Spawn(Fighter(), 1, new Vector3(2000f + 300f * i, 0f, 0f))[0];
                world.Enemies.Damage(enemy, 1e6f);
            }

            Assert.That(world.Wrecks.Alive, Is.EqualTo(2));
        }

        private static World WithDrones(int drones)
        {
            var hull = TestShapes.Hull();
            var withDrones = new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, constructionDrones: drones);
            return new World(Hub.HubTestKit.Config(start: 0), new ShipTree(withDrones));
        }

        [Test]
        public void DronesClearAWreckNearTheHull_ButNotOneFurtherOut()
        {
            var world = WithDrones(1);
            var near = WreckAt(world, new Vector3(0f, 0f, 400f)); // 275 m from the hull's side
            var far = WreckAt(world, new Vector3(0f, 0f, 500f)); // 375 m
            Run(world, 60f);
            Assert.That(world.Wrecks.IsAlive(near), Is.False, "10 drone-seconds for a small wreck, plus the flights");
            Assert.That(world.Wrecks.IsAlive(far), Is.True);
            Assert.That(world.Construction.StateOf(0), Is.EqualTo(DroneState.Home));
        }

        [Test]
        public void BuildingSitesComeFirst_ThenTheWrecks()
        {
            var world = WithDrones(1);
            var wreck = WreckAt(world, new Vector3(0f, 0f, 300f));
            Assert.That(world.Tree.Attach(ShipTree.HullNode, 0, TestShapes.Block("m", SizeClass.Medium, SizeClass.Small), out var site, asSite: true),
                Is.EqualTo(AttachResult.Ok));
            for (var i = 0; i < 30 * 120 && !world.Tree.IsBuilt(site); i++)
            {
                world.Step();
                Assert.That(world.Wrecks.IsAlive(wreck), Is.True, "the wreck waits for the site");
            }

            Assert.That(world.Tree.IsBuilt(site), Is.True);
            Run(world, 40f);
            Assert.That(world.Wrecks.IsAlive(wreck), Is.False);
        }

        [Test]
        public void AWreckBrokenUnderADrone_IsDropped_EvenWhenANewWreckTakesItsNumber()
        {
            var world = WithDrones(1);
            var wreck = WreckAt(world, new Vector3(0f, 0f, 400f), Frigate()); // 60 drone-seconds
            for (var i = 0; i < 30 * 60 && world.Construction.StateOf(0) != DroneState.Working; i++)
            {
                world.Step();
            }

            Assert.That(world.Construction.WreckOf(0), Is.EqualTo(wreck));
            world.Wrecks.Damage(wreck, 1e6f);
            var reused = WreckAt(world, new Vector3(0f, 0f, 3000f), Frigate()); // far out, same number
            Assert.That(reused, Is.EqualTo(wreck));
            world.Step();
            Assert.That(world.Construction.WreckOf(0), Is.EqualTo(-1));
            Assert.That(world.Construction.StateOf(0), Is.Not.EqualTo(DroneState.Working));
            Run(world, 90f);
            Assert.That(world.Wrecks.IsAlive(reused), Is.True, "beyond the drones' range");
        }

        [Test]
        public void TheWreckNumbers_MatchTheStudy()
        {
            var config = new HubConfig();
            Assert.That(new[] { config.WreckClearSmall, config.WreckClearMedium, config.WreckClearLarge }, Is.EqualTo(new[] { 10f, 30f, 60f }));
            Assert.That(config.WreckClearRange, Is.EqualTo(300f));
            Assert.That(config.WreckHpShare, Is.EqualTo(0.25f));
        }
    }
}
