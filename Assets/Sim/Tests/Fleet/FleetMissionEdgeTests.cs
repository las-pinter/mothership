using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    /// <summary>How missions end, hold and resume, and that they stay deterministic.</summary>
    public class FleetMissionEdgeTests
    {
        private static World WorldWith(params (int Slot, PartDef Part)[] parts) =>
            Setup(Config(start: 0), new[] { (Top, LaunchBay()) }.Concat(parts).ToArray()).Hub.World;

        private static int Ready(World world, ShipClassDef def, Vector3 at)
        {
            var ship = world.Fleet.Spawn(def);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, at);
            Run(world, 90f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle), "ready at its spot");
            return ship;
        }

        private static Vector3 RockOnTheBaySide(World world) =>
            world.Asteroids.OrderBy(a => Vector3.Distance(a, new Vector3(-3000f, 0f, 0f))).First();

        private static bool StepUntil(World world, Func<bool> done, float seconds)
        {
            for (var i = 0; i < (int)(seconds * 30f); i++)
            {
                world.Step();
                if (done())
                {
                    return true;
                }
            }

            return false;
        }

        [TestCase(OrderKind.Formation)]
        [TestCase(OrderKind.Patrol)]
        [TestCase(OrderKind.OnShip)]
        public void Order_RefusesKindsThatHaveTheirOwnMethod(OrderKind kind)
        {
            var (_, world) = Setup();
            Assert.Throws<ArgumentException>(() => world.Fleet.Order(kind, new[] { 0 }));
        }

        [Test]
        public void ADockOrder_EndsTheMission()
        {
            var world = WorldWith();
            var ship = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(1500f, 0f, 0f));
            world.Fleet.Patrol(new[] { ship }, new[] { new Vector3(1500f, 0f, 900f) });
            Run(world, 5f);
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            world.Step();
            Assert.That(world.Fleet.MissionOf(ship), Is.EqualTo(ShipMission.None));
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Docked, 120f), Is.True);
            Run(world, 10f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Docked), "stays inside");
        }

        [Test]
        public void RunningDry_EndsTheMission()
        {
            var world = WorldWith();
            var ship = Ready(world, Fighter(fuelSeconds: 60f), new Vector3(1500f, 0f, 0f));
            world.Fleet.Patrol(new[] { ship }, new[] { new Vector3(1500f, 0f, 1500f) });
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Stranded, 120f), Is.True);
            Assert.That(world.Fleet.MissionOf(ship), Is.EqualTo(ShipMission.None));
        }

        [Test]
        public void RemovingTheDropOff_MinersHoldWithTheirLoad_AndUnloadWhenOneIsBuilt()
        {
            var world = WorldWith((Starboard, DropOff(20)));
            var miner = world.Fleet.Spawn(Miner());
            world.Fleet.Order(OrderKind.Mine, new[] { miner }, RockOnTheBaySide(world));
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(miner) == PlayerShipState.Queued
                || world.Fleet.StateOf(miner) == PlayerShipState.Berthed, 300f), Is.True, "at the drop-off");

            world.Tree.Detach(world.Tree.Facilities().Single(f => f.Def.Type == FacilityType.DropOff).Node);
            Run(world, 5f);
            Assert.That(world.Fleet.StateOf(miner), Is.EqualTo(PlayerShipState.Idle), "holds");
            Assert.That(world.Fleet.CargoOf(miner), Is.EqualTo(10), "keeps its load");
            Assert.That(world.Fleet.MissionOf(miner), Is.EqualTo(ShipMission.Mine));
            Assert.That(world.Resources, Is.EqualTo(0));

            world.Tree.Attach(ShipTree.HullNode, Starboard, DropOff(20), out _);
            Assert.That(StepUntil(world, () => world.Resources == 10, 300f), Is.True, "unloads at the new drop-off");
        }

        [Test]
        public void AnEscort_WaitsWhileItsShipIsInside_AndFollowsAgainWhenItComesOut()
        {
            var world = WorldWith();
            var leader = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(1500f, 0f, 0f));
            var escort = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(1500f, 0f, 400f));
            world.Fleet.OrderOnShip(new[] { escort }, leader);
            world.Fleet.Order(OrderKind.Dock, new[] { leader });
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(leader) == PlayerShipState.Docked, 120f), Is.True);
            var waiting = world.Fleet.Positions[escort];
            Run(world, 5f);
            Assert.That(world.Fleet.Positions[escort], Is.EqualTo(waiting), "waits where it is");
            Assert.That(world.Fleet.MissionOf(escort), Is.EqualTo(ShipMission.Escort));

            world.Fleet.Order(OrderKind.Move, new[] { leader }, new Vector3(1500f, 0f, -1000f));
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(leader) == PlayerShipState.Idle, 120f), Is.True);
            Run(world, 20f);
            Assert.That(Vector3.Distance(world.Fleet.Positions[escort], world.Fleet.Positions[leader]), Is.LessThan(150f));
        }

        [Test]
        public void ATanker_StopsWhenItsShipDocks()
        {
            var world = WorldWith();
            var tanker = Ready(world, Tanker(), new Vector3(1500f, 0f, 0f));
            var fighter = Ready(world, Fighter(), new Vector3(-1500f, 0f, 1500f));
            world.Fleet.OrderOnShip(new[] { tanker }, fighter);
            world.Fleet.Order(OrderKind.Dock, new[] { fighter });
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(fighter) == PlayerShipState.Docked, 120f), Is.True);
            world.Step();
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None));
            Assert.That(world.Fleet.FuelCargoOf(tanker), Is.EqualTo(4f), "nothing given");
        }

        [Test]
        public void AGuardOrderWhileLanding_LandsFirst_ThenLaunchesToGuard()
        {
            var world = WorldWith();
            var ship = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(-1000f, 0f, 0f));
            world.Fleet.Order(OrderKind.Dock, new[] { ship });
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Landing, 120f), Is.True);
            world.Fleet.Order(OrderKind.Guard, new[] { ship });
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) != PlayerShipState.Landing, 30f), Is.True);
            Assert.That(world.Fleet.IsVisible(ship), Is.False, "lands first");
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(ship) == PlayerShipState.Following, 120f), Is.True, "then guards");
            Assert.That(world.Fleet.MissionOf(ship), Is.EqualTo(ShipMission.Guard));
        }

        [Test]
        public void AFollowingShip_NeverJumps()
        {
            // A slow escort behind a fast ship that patrols back and forth: it switches between flying straight and
            // flying a route around the hull many times, and each step stays within its speed.
            var world = WorldWith();
            var leader = Ready(world, Fighter(fuelSeconds: 10000f), new Vector3(1500f, 0f, 0f));
            var slow = new ShipClassDef("slow", "Slow", ShipRole.Fighter, SizeClass.Small, 60f, 10000f);
            var escort = Ready(world, slow, new Vector3(1500f, 0f, 300f));
            world.Fleet.OrderOnShip(new[] { escort }, leader);
            world.Fleet.Patrol(new[] { leader }, new[] { new Vector3(1500f, 0f, 2500f), new Vector3(1500f, 0f, -2500f) });
            var worst = 0f;
            var previous = world.Fleet.Positions[escort];
            for (var i = 0; i < 30 * 300; i++)
            {
                world.Step();
                worst = Math.Max(worst, Vector3.Distance(previous, world.Fleet.Positions[escort]));
                previous = world.Fleet.Positions[escort];
            }

            Assert.That(worst, Is.LessThanOrEqualTo(1.6f * slow.Speed / 30f), "speed plus the separation push per step");
        }

        [Test]
        public void TheDestination_IsTheMovePoint_TheGuardPoint_OrTheEscortedShip()
        {
            var world = WorldWith();
            var leader = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(1500f, 0f, 0f));
            var other = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(1500f, 0f, 600f));
            Assert.That(world.Fleet.TryGetDestination(leader, out _), Is.False, "holding");

            var goal = new Vector3(1500f, 0f, -1500f);
            world.Fleet.Order(OrderKind.Move, new[] { leader }, goal);
            world.Step();
            Assert.That(world.Fleet.TryGetDestination(leader, out var point), Is.True);
            Assert.That(point, Is.EqualTo(goal));

            world.Fleet.OrderOnShip(new[] { other }, leader);
            world.Step();
            Assert.That(world.Fleet.TryGetDestination(other, out point), Is.True);
            Assert.That(Vector3.Distance(point, world.Fleet.Positions[leader]), Is.LessThan(200f), "near the ship it escorts");

            world.Fleet.Order(OrderKind.Guard, new[] { leader });
            Assert.That(StepUntil(world, () => world.Fleet.StateOf(leader) == PlayerShipState.Following, 120f), Is.True);
            Assert.That(world.Fleet.TryGetDestination(leader, out point), Is.True);
            Assert.That(Polar.FromWorld(point).Y, Is.EqualTo(world.Fleet.GuardRadius).Within(1f), "on the guard circle");
        }

        [Test]
        public void SameMissions_GiveTheSameFleet()
        {
            (Vector3[], PlayerShipState[], float[], long) Once()
            {
                var world = WorldWith((Starboard, DropOff(20)), (Port, Depot()));
                var miners = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Miner())).ToArray();
                var guards = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter(fuelSeconds: 60f))).ToArray();
                var patrol = world.Fleet.Spawn(Fighter(fuelSeconds: 40f));
                var tanker = world.Fleet.Spawn(Tanker());
                Run(world, 1f);
                world.Fleet.Order(OrderKind.Mine, miners, RockOnTheBaySide(world));
                world.Fleet.Order(OrderKind.Guard, guards);
                world.Fleet.Patrol(new[] { patrol }, new[] { new Vector3(1500f, 0f, 1500f), new Vector3(-1500f, 0f, 1500f) });
                world.Fleet.OrderOnShip(new[] { tanker }, patrol);
                Run(world, 300f);
                var ships = Enumerable.Range(0, world.Fleet.Count).ToArray();
                return (ships.Select(s => world.Fleet.Positions[s]).ToArray(), ships.Select(world.Fleet.StateOf).ToArray(),
                    ships.Select(world.Fleet.FuelOf).ToArray(), world.Resources);
            }

            var first = Once();
            var second = Once();
            Assert.That(second.Item1, Is.EqualTo(first.Item1));
            Assert.That(second.Item2, Is.EqualTo(first.Item2));
            Assert.That(second.Item3, Is.EqualTo(first.Item3));
            Assert.That(second.Item4, Is.EqualTo(first.Item4));
            Assert.That(first.Item4, Is.GreaterThan(0), "the miners delivered something");
        }
    }
}
