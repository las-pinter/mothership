using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Civilians flee home from enemies within 1.5 km and stay in until no enemy has been within 1.5 km of the
    /// hull for 10 s; docked ships repair 2 % of their full HP per second.</summary>
    public class ShelterTests
    {
        private static int Outside(Mothership.Sim.Hub hub) => Enumerable.Range(0, hub.Count).Count(ship =>
            hub.StateOf(ship) == CivilianState.Flying || hub.StateOf(ship) == CivilianState.Queued || hub.StateOf(ship) == CivilianState.Berthed);

        private static Mothership.Sim.Hub Traffic()
        {
            var (_, hub) = Setup(Config(start: 60, fuelSeconds: 10000f));
            Run(hub.World, 30f);
            Assert.That(Outside(hub), Is.GreaterThan(5), "civilians are out visiting bays");
            return hub;
        }

        [Test]
        public void Civilians_FleeHome_AndStayIn_WhileAnEnemyIsNearTheHull()
        {
            var hub = Traffic();
            hub.World.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, new Vector3(0f, 0f, 900f));
            hub.World.Step();
            Assert.That(hub.Sheltering, Is.True);
            Run(hub.World, 60f);
            Assert.That(Outside(hub), Is.Zero, "all landed, none launched");
        }

        [Test]
        public void AShuttleOutOnAJob_FleesHome_FromAnEnemyWithinRange_EvenFarFromTheHull()
        {
            var (_, hub) = Setup(Config(start: 60, fuelSeconds: 10000f), (Starboard, Dock(12)));
            var world = hub.World;
            int Out() => Enumerable.Range(0, hub.Count).Where(s => hub.RoleOf(s) == CivilianRole.Shuttle
                && hub.StateOf(s) == CivilianState.Flying && hub.Bays.BayOf(s) < 0
                && new Vector2(hub.Positions[s].X, hub.Positions[s].Z).Length() > 1200f).DefaultIfEmpty(-1).First();
            var ship = -1;
            for (var i = 0; i < 30 * 120 && (ship = Out()) < 0; i++)
            {
                world.Step();
            }

            Assert.That(ship, Is.GreaterThanOrEqualTo(0), "a shuttle is out on a job");
            var at = hub.Positions[ship];
            var outward = Vector3.Normalize(new Vector3(at.X, 0f, at.Z));
            var far = world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, at + outward * 1700f)[0];
            Run(world, 1f);
            Assert.That(hub.Bays.BayOf(ship), Is.LessThan(0), "1.7 km away: it keeps to its job");

            world.Enemies.Damage(far, 1e6f);
            world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, hub.Positions[ship] + outward * 1300f);
            Run(world, 1f);
            Assert.That(hub.Sheltering, Is.False, "the enemy is far from the hull");
            Assert.That(hub.Bays.BayOf(ship), Is.GreaterThanOrEqualTo(0), "it turned for a bay");
            Assert.That(hub.StateOf(ship), Is.EqualTo(CivilianState.Flying));
        }

        [Test]
        public void AShuttleAtADock_GivesUpItsBerth_WhenItFlees()
        {
            var (_, hub) = Setup(Config(start: 60, fuelSeconds: 10000f), (Starboard, Dock(12)));
            var world = hub.World;
            var ship = -1;
            for (var i = 0; i < 30 * 300 && ship < 0; i++)
            {
                world.Step();
                ship = Enumerable.Range(0, hub.Count).Where(s => hub.StateOf(s) == CivilianState.Berthed).DefaultIfEmpty(-1).First();
            }

            Assert.That(ship, Is.GreaterThanOrEqualTo(0), "a shuttle is berthed at the dock");
            Assert.That(hub.Facilities.FacilityOf(ship), Is.GreaterThanOrEqualTo(0));
            world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, hub.Positions[ship] + new Vector3(0f, 300f, 0f));
            Run(world, 1f);
            Assert.That(hub.StateOf(ship), Is.Not.EqualTo(CivilianState.Berthed));
            Assert.That(hub.Facilities.FacilityOf(ship), Is.LessThan(0), "the berth is free again");
        }

        [Test]
        public void Civilians_LaunchAgain_10sAfterTheLastEnemyLeaves()
        {
            var hub = Traffic();
            var world = hub.World;
            world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, new Vector3(0f, 0f, 900f));
            Run(world, 60f);
            Assert.That(Outside(hub), Is.Zero);

            world.Enemies.Clear();
            Run(world, 9.5f);
            Assert.That(hub.Sheltering, Is.True, "still within 10 s");
            Assert.That(Outside(hub), Is.Zero);
            Run(world, 1f);
            Assert.That(hub.Sheltering, Is.False);
            Run(world, 30f);
            Assert.That(Outside(hub), Is.GreaterThan(0), "they come out again");
        }

        [Test]
        public void AnEnemyFarAway_ChangesNothing()
        {
            var hub = Traffic();
            hub.World.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, new Vector3(0f, 0f, 4000f));
            Run(hub.World, 60f);
            Assert.That(hub.Sheltering, Is.False);
            Assert.That(Outside(hub), Is.GreaterThan(5));
        }

        [Test]
        public void ADockedPlayerShip_Repairs2PercentPerSecond()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 1000f));
            Run(world, 40f);
            world.Fleet.Damage(ship, 60f);
            Run(world, 5f);
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(40f), "no repair outside");
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            for (var i = 0; i < 30 * 120 && world.Fleet.StateOf(ship) != PlayerShipState.Docked; i++)
            {
                world.Step();
            }

            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Docked));
            var hp = world.Fleet.HpOf(ship);
            Run(world, 10f);
            Assert.That(world.Fleet.HpOf(ship) - hp, Is.EqualTo(20f).Within(0.1f), "2 HP per second of 100");
            Run(world, 60f);
            Assert.That(world.Fleet.HpOf(ship), Is.EqualTo(100f), "never above full");
        }

        [Test]
        public void ADockedCivilian_Repairs2PercentPerSecond()
        {
            var hub = Traffic();
            var world = hub.World;
            var ship = Enumerable.Range(0, hub.Count).First(s => hub.StateOf(s) == CivilianState.Flying);
            var full = hub.HpOf(ship);
            hub.Damage(ship, full / 2f);
            for (var i = 0; i < 30 * 120 && hub.StateOf(ship) != CivilianState.Docked; i++)
            {
                world.Step();
            }

            Assert.That(hub.StateOf(ship), Is.EqualTo(CivilianState.Docked));
            world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, new Vector3(0f, 0f, 900f)); // keeps it in
            var hp = hub.HpOf(ship);
            Run(world, 5f);
            Assert.That(hub.HpOf(ship) - hp, Is.EqualTo(0.1f * full).Within(0.01f * full));
        }

        [Test]
        public void DefaultThreatSettings_AreUnchanged()
        {
            var config = new HubConfig();
            Assert.That(new[] { config.FleeRange, config.ShelterSeconds, config.RepairShare }, Is.EqualTo(new[] { 1500f, 10f, 0.02f }));
        }
    }
}
