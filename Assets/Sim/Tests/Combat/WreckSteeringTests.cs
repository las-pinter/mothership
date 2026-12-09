using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;

namespace Mothership.Sim.Tests.Combat
{
    /// <summary>Wrecks as obstacles: flying ships steer sideways around a wreck on their way, are never inside one,
    /// and hold at the edge of a wreck that covers their goal.</summary>
    public class WreckSteeringTests
    {
        /// <summary>A small ship and a small wreck: radii 6 and 6 plus the margin.</summary>
        private const float KeepOut = 6f + 6f + Wrecks.Margin;

        private static int Ready(World world, Vector3 at)
        {
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 1000f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, at);
            Run(world, 90f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle), "ready at its spot");
            return ship;
        }

        /// <summary>A small enemy destroyed at the point leaves a wreck there.</summary>
        private static int WreckAt(World world, Vector3 at)
        {
            world.Enemies.Damage(world.Enemies.Spawn(Fighter(), 1, at)[0], 1e6f);
            var wreck = Enumerable.Range(0, world.Wrecks.Count).Last(world.Wrecks.IsAlive);
            Assert.That(world.Wrecks.Positions[wreck], Is.EqualTo(at));
            return wreck;
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));

        [Test]
        public void AShip_FliesAroundAWreckOnItsWay_AndStillArrives()
        {
            var (_, world) = Setup();
            var ship = Ready(world, new Vector3(1500f, 0f, 0f));
            var start = world.Fleet.Positions[ship];
            var wreck = WreckAt(world, start + new Vector3(500f, 0f, 0f));
            var goal = start + new Vector3(1100f, 0f, 0f);
            world.Fleet.Order(OrderKind.Move, new[] { ship }, goal);
            var closest = float.MaxValue;
            var widest = 0f;
            for (var i = 0; i < 30 * 15; i++)
            {
                world.Step();
                closest = Math.Min(closest, Flat(world.Fleet.Positions[ship], world.Wrecks.Positions[wreck]));
                widest = Math.Max(widest, Math.Abs(world.Fleet.Positions[ship].Z - start.Z));
            }

            Assert.That(closest, Is.GreaterThanOrEqualTo(KeepOut - 0.01f), "never inside the keep-out circle");
            Assert.That(widest, Is.InRange(KeepOut - 1f, 2f * KeepOut), "it went around, close by");
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            Assert.That(Flat(world.Fleet.Positions[ship], goal), Is.LessThan(1f), "the offset faded before it arrived");
        }

        [Test]
        public void AGoalInsideAWreck_IsHeldAtItsEdge()
        {
            var (_, world) = Setup();
            var ship = Ready(world, new Vector3(1500f, 0f, 0f));
            var wreck = WreckAt(world, world.Fleet.Positions[ship] + new Vector3(400f, 0f, 0f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, world.Wrecks.Positions[wreck]);
            Run(world, 10f);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            Assert.That(Flat(world.Fleet.Positions[ship], world.Wrecks.Positions[wreck]), Is.EqualTo(KeepOut).Within(0.5f));
        }

        [Test]
        public void AHoldingShip_IsMovedOutOfAWreckThatAppearsOnIt()
        {
            var (_, world) = Setup();
            var ship = Ready(world, new Vector3(1500f, 0f, 0f));
            var wreck = WreckAt(world, world.Fleet.Positions[ship] + new Vector3(5f, 0f, 0f));
            world.Step();
            Assert.That(Flat(world.Fleet.Positions[ship], world.Wrecks.Positions[wreck]), Is.GreaterThanOrEqualTo(KeepOut - 0.01f));
        }

        [Test]
        public void AParadeShip_WhoseSlotIsInAWreck_HoldsAtTheEdge_WithoutBurningFuel()
        {
            var (_, world) = Setup();
            var ship = world.Fleet.Spawn(Fighter(fuelSeconds: 1000f));
            Run(world, 90f);
            Assert.That(world.Fleet.InParade(ship), Is.True);
            Assert.That(world.Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle));
            var wreck = WreckAt(world, world.Fleet.Positions[ship] + new Vector3(5f, 0f, 0f));
            Run(world, 1f);
            var fuel = world.Fleet.FuelOf(ship);
            Run(world, 60f);
            Assert.That(world.Fleet.FuelOf(ship), Is.EqualTo(fuel), "holding, not flying");
            Assert.That(Flat(world.Fleet.Positions[ship], world.Wrecks.Positions[wreck]), Is.GreaterThanOrEqualTo(KeepOut - 0.01f));
        }

        [Test]
        public void AnEnemy_FliesAroundAWreckOnItsWay()
        {
            var (_, world) = Setup();
            var start = new Vector3(3000f, 0f, 0f);
            var enemy = world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, start)[0];
            var wreck = WreckAt(world, start + new Vector3(0f, 0f, 500f));
            world.Enemies.Move(new[] { enemy }, start + new Vector3(0f, 0f, 1000f));
            var closest = float.MaxValue;
            for (var i = 0; i < 30 * 15; i++)
            {
                world.Step();
                closest = Math.Min(closest, Flat(world.Enemies.Positions[enemy], world.Wrecks.Positions[wreck]));
            }

            Assert.That(closest, Is.GreaterThanOrEqualTo(KeepOut - 0.01f));
            Assert.That(Flat(world.Enemies.Positions[enemy], start + new Vector3(0f, 0f, 1000f)), Is.LessThan(1f));
        }

        [Test]
        public void AWreckFarAboveOrBelow_DoesNotTurnAShip()
        {
            var (_, world) = Setup();
            var ship = Ready(world, new Vector3(1500f, 0f, 0f));
            var start = world.Fleet.Positions[ship];
            WreckAt(world, start + new Vector3(500f, 60f, 0f));
            world.Fleet.Order(OrderKind.Move, new[] { ship }, start + new Vector3(1100f, 0f, 0f));
            var widest = 0f;
            for (var i = 0; i < 30 * 15; i++)
            {
                world.Step();
                widest = Math.Max(widest, Math.Abs(world.Fleet.Positions[ship].Z - start.Z));
            }

            Assert.That(widest, Is.LessThan(0.01f));
        }

        /// <summary>Civilians landing over a run, counted as flights that end.</summary>
        private static int Landings(Mothership.Sim.Hub hub, float seconds, Vector3[] wrecks, ref float closest)
        {
            var world = hub.World;
            var flying = new bool[hub.Capacity];
            var landings = 0;
            for (var i = 0; i < (int)(seconds * 30f); i++)
            {
                world.Step();
                for (var ship = 0; ship < hub.Count; ship++)
                {
                    var now = hub.StateOf(ship) == CivilianState.Flying;
                    if (flying[ship] && !now)
                    {
                        landings++;
                    }

                    flying[ship] = now;
                    if (now)
                    {
                        foreach (var wreck in wrecks)
                        {
                            var keep = 6f + Mothership.Sim.Hub.CivilianRadius(hub.SizeOf(ship)) + Wrecks.Margin;
                            closest = Math.Min(closest, Flat(hub.Positions[ship], wreck) - keep);
                        }
                    }
                }
            }

            return landings;
        }

        /// <summary>Where civilians turn in to a bay: every landing route sweeps around the ship at the clearance radius
        /// and turns straight in to the bay's line spot at the spot's angle and height.</summary>
        private static Vector3 OnTheApproach(World world, int bay)
        {
            var spot = world.BayLineSpot(bay, 0);
            var flat = Vector3.Normalize(new Vector3(spot.X, 0f, spot.Z)) * world.Clearance;
            return new Vector3(flat.X, spot.Y, flat.Z);
        }

        [Test]
        public void Civilians_StillReachTheirBays_WithAWreckOnEachApproach()
        {
            int Run(bool withWrecks, out float closest)
            {
                var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 60, fuelSeconds: 10000f));
                var world = hub.World;
                var spots = world.Bays.Bays.Select(b => OnTheApproach(world, b.Id)).ToArray();
                if (withWrecks)
                {
                    foreach (var spot in spots)
                    {
                        WreckAt(world, spot);
                    }
                }

                closest = float.MaxValue;
                return Landings(hub, 240f, withWrecks ? spots : Array.Empty<Vector3>(), ref closest);
            }

            var free = Run(false, out _);
            var blocked = Run(true, out var gap);
            Assert.That(free, Is.GreaterThan(20), "civilians come and go");
            Assert.That(blocked, Is.GreaterThanOrEqualTo(free * 8 / 10), "the wrecks barely slow the traffic");
            Assert.That(gap, Is.GreaterThanOrEqualTo(-0.01f), "no flying civilian inside a wreck");
        }

        [Test]
        public void APod_FliesAroundAWreckOnItsWay()
        {
            var (_, world) = Setup();
            var wreck = WreckAt(world, new Vector3(2300f, 0f, 0f));
            var crewed = new ShipClassDef("crewed", "Crewed", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: 40);
            world.Enemies.Damage(world.Enemies.Spawn(crewed, 1, new Vector3(2000f, 0f, 0f))[0], 1e6f);
            var pod = Enumerable.Range(0, world.Pods.Count).Last(world.Pods.IsVisible);
            var closest = float.MaxValue;
            for (var i = 0; i < 30 * 15; i++)
            {
                world.Step();
                closest = Math.Min(closest, Flat(world.Pods.Positions[pod], world.Wrecks.Positions[wreck]));
            }

            Assert.That(closest, Is.GreaterThanOrEqualTo(6f + Pods.Radius + Wrecks.Margin - 0.01f));
            Assert.That(world.Pods.Positions[pod].X, Is.GreaterThan(2500f), "it went past");
        }

        [Test]
        public void SteeringAroundWrecks_IsTheSameForTheSameSeed()
        {
            Vector3[] Play()
            {
                var (_, hub) = Hub.HubTestKit.Setup(Hub.HubTestKit.Config(start: 60, fuelSeconds: 10000f), (Hub.HubTestKit.Top, Hub.HubTestKit.LaunchBay()));
                var world = hub.World;
                var ships = Enumerable.Range(0, 3).Select(_ => world.Fleet.Spawn(Fighter(fuelSeconds: 1000f))).ToArray();
                Run(world, 40f);
                foreach (var bay in world.Bays.Bays)
                {
                    WreckAt(world, OnTheApproach(world, bay.Id));
                }

                WreckAt(world, new Vector3(1200f, 0f, 0f));
                world.Fleet.Order(OrderKind.Move, ships, new Vector3(1800f, 0f, 0f));
                Run(world, 60f);
                return world.Fleet.Positions.Take(world.Fleet.Count).Concat(hub.Positions.Take(hub.Count)).ToArray();
            }

            Assert.That(Play(), Is.EqualTo(Play()));
        }
    }
}
