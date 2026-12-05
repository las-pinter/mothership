using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    public class FleetMissionTests
    {
        private static World WorldWith(params (int Slot, PartDef Part)[] parts)
        {
            var config = Config(start: 0);
            var all = new List<(int, PartDef)> { (Top, LaunchBay()) };
            all.AddRange(parts);
            return Setup(config, all.ToArray()).Hub.World;
        }

        private static int Ready(World world, ShipClassDef def, Vector3 at)
        {
            var ship = world.Fleet.Spawn(def);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, at);
            Run(world, 90f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle), "ready at its spot");
            return ship;
        }

        [Test]
        public void Patrol_LoopsThroughTheWaypointsInOrder()
        {
            var world = WorldWith();
            var ship = Ready(world, Fighter(fuelSeconds: 1000f), new Vector3(1500f, 0f, 0f));
            var points = new[] { new Vector3(1500f, 0f, 600f), new Vector3(2000f, 0f, 600f), new Vector3(2000f, 0f, 0f) };
            world.Fleet.Patrol(new[] { ship }, points);
            var visits = new List<int>();
            for (var i = 0; i < 30 * 120; i++)
            {
                world.Step();
                for (var p = 0; p < points.Length; p++)
                {
                    if (world.Fleet.Positions[ship] == points[p] && (visits.Count == 0 || visits.Last() != p))
                    {
                        visits.Add(p);
                    }
                }
            }

            Assert.That(visits.Take(5), Is.EqualTo(new[] { 0, 1, 2, 0, 1 }));
            Assert.That(world.Fleet.MissionOf(ship), Is.EqualTo(ShipMission.Patrol));
        }

        [Test]
        public void OneWaypoint_PatrolsBetweenTheShipAndThePoint()
        {
            var world = WorldWith();
            var start = new Vector3(1500f, 0f, 0f);
            var ship = Ready(world, Fighter(fuelSeconds: 1000f), start);
            var far = new Vector3(1500f, 0f, 900f);
            world.Fleet.Patrol(new[] { ship }, new[] { far });
            var atFar = 0;
            var atStart = 0;
            var last = Vector3.Zero;
            for (var i = 0; i < 30 * 60; i++)
            {
                world.Step();
                var p = world.Fleet.Positions[ship];
                if (p == far && last != far) atFar++;
                if (p == start && last != start) atStart++;
                last = p;
            }

            Assert.That(atFar, Is.GreaterThanOrEqualTo(2));
            Assert.That(atStart, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void ANewMove_EndsTheMission()
        {
            var world = WorldWith();
            var ship = Ready(world, Fighter(), new Vector3(1500f, 0f, 0f));
            world.Fleet.Patrol(new[] { ship }, new[] { new Vector3(1500f, 0f, 900f) });
            Run(world, 3f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, new Vector3(1200f, 0f, 0f));
            Run(world, 20f);
            Assert.That(world.Fleet.MissionOf(ship), Is.EqualTo(ShipMission.None));
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
        }

        [Test]
        public void RightClickOnAShip_TankersRefuel_OthersEscort()
        {
            var world = WorldWith();
            var target = Ready(world, Miner(), new Vector3(1500f, 0f, 0f));
            var fighter = Ready(world, Fighter(), new Vector3(1500f, 0f, 300f));
            var tanker = Ready(world, Tanker(), new Vector3(1500f, 0f, -300f));
            world.Fleet.OrderOnShip(new[] { fighter, tanker, target }, target);
            world.Step();
            Assert.That(world.Fleet.MissionOf(fighter), Is.EqualTo(ShipMission.Escort));
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.Refuel));
            Assert.That(world.Fleet.MissionOf(target), Is.EqualTo(ShipMission.None), "a ship does not follow itself");
            Assert.That(world.Fleet.TargetOf(fighter), Is.EqualTo(target));
        }

        [Test]
        public void Escort_StaysCloseToItsShip()
        {
            var world = WorldWith();
            var leader = Ready(world, Tanker(), new Vector3(1500f, 0f, 0f));
            var escort = Ready(world, Fighter(), new Vector3(1500f, 0f, 400f));
            world.Fleet.OrderOnShip(new[] { escort }, leader);
            Run(world, 10f);
            world.Fleet.Order(OrderKind.Move, new[] { leader }, new Vector3(1500f, 0f, -1500f));
            var worst = 0f;
            for (var i = 0; i < 30 * 60; i++)
            {
                world.Step();
                if (i > 30 * 10)
                {
                    worst = System.Math.Max(worst, Vector3.Distance(world.Fleet.Positions[escort], world.Fleet.Positions[leader]));
                }
            }

            Assert.That(worst, Is.LessThan(150f), "the faster escort keeps up");
        }

        [Test]
        public void Guard_CirclesTheMothership()
        {
            var world = WorldWith();
            var ships = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter(fuelSeconds: 1000f))).ToArray();
            world.Fleet.Order(OrderKind.Guard, ships);
            Run(world, 60f);
            var angles = ships.Select(s => Polar.FromWorld(world.Fleet.Positions[s]).X).ToArray();
            Run(world, 10f);
            foreach (var ship in ships)
            {
                var polar = Polar.FromWorld(world.Fleet.Positions[ship]);
                Assert.That(polar.Y, Is.EqualTo(world.Fleet.GuardRadius).Within(30f), "on the circle");
                Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Following));
            }

            var moved = ships.Select((s, i) => System.MathF.Abs(Polar.ShortestAngle(angles[i], Polar.FromWorld(world.Fleet.Positions[s]).X)));
            Assert.That(moved, Has.All.GreaterThan(0.1f), "they keep circling");
        }

        [Test]
        public void Miners_LoopRockToDropOff_AndRefuelByThemselves()
        {
            var world = WorldWith((Starboard, DropOff(20)));
            var miners = Enumerable.Range(0, 4).Select(_ => world.Fleet.Spawn(Miner())).ToArray();
            // The field on the Launch Bay's side (it sits at -X), so trips stay within one tank.
            var rock = world.Asteroids.OrderBy(a => Vector3.Distance(a, new Vector3(-3000f, 0f, 0f))).First();
            world.Fleet.Order(OrderKind.Mine, miners, rock);
            var seen = new List<long>();
            var refills = 0;
            var last = miners.Select(_ => 1f).ToArray();
            for (var i = 0; i < 30 * 900; i++)
            {
                world.Step();
                if (seen.Count == 0 || seen.Last() != world.Resources) seen.Add(world.Resources);
                for (var m = 0; m < miners.Length; m++)
                {
                    var fuel = world.Fleet.FuelOf(miners[m]);
                    if (fuel > last[m] + 0.05f) refills++;
                    last[m] = fuel;
                }

                Assert.That(world.Fleet.CountState(PlayerShipState.Stranded), Is.EqualTo(0));
            }

            Assert.That(world.Resources, Is.GreaterThanOrEqualTo(40));
            Assert.That(seen.All(r => r % 10 == 0), Is.True, "whole loads of 10");
            Assert.That(refills, Is.GreaterThan(0), "they docked to refuel without being told");
            Assert.That(miners.Select(world.Fleet.MissionOf), Has.All.EqualTo(ShipMission.Mine));
        }

        [Test]
        public void MineOrder_MovesShipsThatAreNotMiners()
        {
            var world = WorldWith((Starboard, DropOff(20)));
            var fighter = world.Fleet.Spawn(Fighter());
            var point = world.Asteroids[0];
            world.Fleet.Order(OrderKind.Mine, new[] { fighter }, point);
            Run(world, 120f);
            Assert.That(world.Fleet.MissionOf(fighter), Is.EqualTo(ShipMission.None));
            Assert.That(world.Fleet.Positions[fighter], Is.EqualTo(point));
        }

        [Test]
        public void Tanker_RefuelsAStrandedShip_FromItsHold()
        {
            var world = WorldWith();
            var tanker = Ready(world, Tanker(), new Vector3(1500f, 0f, 0f));
            var fighter = world.Fleet.Spawn(Fighter(fuelSeconds: 15f));
            world.Fleet.Order(OrderKind.Move, new[] { fighter }, new Vector3(1500f, 0f, 4000f));
            Run(world, 30f);
            Assert.That(world.Fleet.StateOf(fighter), Is.EqualTo(PlayerShipState.Stranded));

            world.Fleet.OrderOnShip(new[] { tanker }, fighter);
            world.Step();
            var pumping = 0;
            for (var i = 0; i < 30 * 300 && world.Fleet.MissionOf(tanker) == ShipMission.Refuel; i++)
            {
                world.Step();
                if (world.Fleet.StateOf(tanker) == PlayerShipState.Pumping) pumping++;
            }

            Assert.That(world.Fleet.FuelOf(fighter), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(world.Fleet.StateOf(fighter), Is.EqualTo(PlayerShipState.Idle), "it can fly again");
            Assert.That(world.Fleet.FuelCargoOf(tanker), Is.EqualTo(3f).Within(1e-3f), "one tank given");
            Assert.That(pumping / 30f, Is.EqualTo(5f).Within(0.2f), "5 s per tank");
        }

        [Test]
        public void IdleTankers_HelpStrandedShipsWithin2Km_Only()
        {
            var world = WorldWith();
            var tanker = Ready(world, Tanker(), new Vector3(1500f, 0f, 0f));
            var far = world.Fleet.Spawn(Fighter(fuelSeconds: 15f));
            world.Fleet.Order(OrderKind.Move, new[] { far }, new Vector3(-6000f, 0f, 0f));
            Run(world, 40f);
            Assert.That(world.Fleet.StateOf(far), Is.EqualTo(PlayerShipState.Stranded));
            Assert.That(Vector3.Distance(world.Fleet.Positions[far], world.Fleet.Positions[tanker]), Is.GreaterThan(2000f));
            Assert.That(world.Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.None), "too far away");

            var near = world.Fleet.Spawn(Fighter(fuelSeconds: 14f)); // runs dry about halfway, within 2 km of the tanker
            world.Fleet.Order(OrderKind.Move, new[] { near }, new Vector3(3500f, 0f, 400f));
            var stranded = false;
            var helped = false;
            for (var i = 0; i < 30 * 200 && !(stranded && helped); i++)
            {
                world.Step();
                stranded |= world.Fleet.StateOf(near) == PlayerShipState.Stranded;
                helped |= world.Fleet.MissionOf(tanker) == ShipMission.Refuel && world.Fleet.TargetOf(tanker) == near;
            }

            Assert.That(stranded, Is.True, "the near ship ran dry");
            Assert.That(helped, Is.True, "helped without an order");
            Run(world, 60f);
            Assert.That(world.Fleet.FuelOf(near), Is.GreaterThan(0f));
            Assert.That(world.Fleet.StateOf(far), Is.EqualTo(PlayerShipState.Stranded));
        }

        [Test]
        public void AnEmptyTanker_RefillsAtAFuelDepot()
        {
            var world = WorldWith((Starboard, Depot()));
            var tanker = Ready(world, new ShipClassDef("t1", "T1", ShipRole.Tanker, SizeClass.Medium, 50f, 300f, fuelCargoTanks: 1, pumpSecondsPerTank: 2f),
                new Vector3(1500f, 0f, 0f));
            var fighter = world.Fleet.Spawn(Fighter(fuelSeconds: 15f));
            world.Fleet.Order(OrderKind.Move, new[] { fighter }, new Vector3(2500f, 0f, 1500f));
            Run(world, 40f);
            world.Fleet.OrderOnShip(new[] { tanker }, fighter);
            var gave = false;
            for (var i = 0; i < 30 * 300 && !gave; i++)
            {
                world.Step();
                gave = world.Fleet.FuelCargoOf(tanker) < 1f;
            }

            Assert.That(gave, Is.True, "it gave its only tank");
            Run(world, 300f);
            Assert.That(world.Fleet.FuelCargoOf(tanker), Is.EqualTo(1f), "refilled at the depot");
        }
    }
}
