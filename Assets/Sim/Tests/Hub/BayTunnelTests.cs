using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Where ships in a bay slot are drawn: inside the bay's tunnel, between its door and its end.</summary>
    public class BayTunnelTests
    {
        [Test]
        public void TheTunnel_IsTwoLengthsOfTheBaysLargestShip_StraightIntoTheShip()
        {
            var (_, hub) = Setup(Config());
            var world = hub.World;
            foreach (var bay in world.Bays.Bays)
            {
                var largest = bay.Def.Slots.Max();
                var depth = Vector3.Distance(bay.Launch.Position, world.TunnelEnd(bay.Id));
                Assert.That(depth, Is.EqualTo(2f * Formation.ShipLength(largest)).Within(0.01f), "bay " + bay.Id);
                var inward = Vector3.Normalize(world.TunnelEnd(bay.Id) - bay.Launch.Position);
                Assert.That(Vector3.Dot(inward, world.BayOutward(bay.Id)), Is.EqualTo(-1f).Within(1e-4f), "straight in");
            }
        }

        [Test]
        public void ALaunchingShip_ComesOutOfTheTunnel_ToTheDoor()
        {
            var (_, hub) = Setup(Config());
            var world = hub.World;
            var seen = new Dictionary<int, List<Vector3>>();
            for (var step = 0; step < 30 * 20; step++)
            {
                world.Step();
                for (var ship = 0; ship < hub.Count; ship++)
                {
                    if (world.TryGetTunnel(ship, out _, out var at) && world.Bays.IsLaunching(ship))
                    {
                        (seen.TryGetValue(ship, out var list) ? list : seen[ship] = new List<Vector3>()).Add(at);
                    }
                }
            }

            Assert.That(seen.Count, Is.GreaterThan(5));
            foreach (var pair in seen)
            {
                var bay = world.Bays.Bays.OrderBy(b => Vector3.Distance(b.Launch.Position, pair.Value[0])).First();
                var door = bay.Launch.Position;
                var depths = pair.Value.Select(p => Vector3.Distance(p, door)).ToArray();
                for (var i = 1; i < depths.Length; i++)
                {
                    Assert.That(depths[i], Is.LessThanOrEqualTo(depths[i - 1] + 1e-3f), $"ship {pair.Key} moves out");
                }

                Assert.That(depths.Last(), Is.LessThan(depths.First()), $"ship {pair.Key} gets nearer the door");
            }
        }

        [Test]
        public void ALandingShip_FliesFromTheDoorToTheTunnelEnd_BeforeItDisappears()
        {
            var (_, hub) = Setup(Config(start: 200));
            var world = hub.World;
            var deepest = new Dictionary<int, float>();
            var landed = 0;
            var lastTunnel = new Dictionary<int, (Vector3 At, int Bay)>();
            Run(hub, 180f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.StateOf(ship) == CivilianState.Landing && world.TryGetTunnel(ship, out var previous, out var at))
                    {
                        var bay = world.Bays.BayOf(ship);
                        float Depth(Vector3 p) => Vector3.Dot(world.Bays.Get(bay).Launch.Position - p, world.BayOutward(bay));
                        Assert.That(Depth(previous), Is.LessThanOrEqualTo(Depth(at) + 1e-3f), "moves inward");
                        Assert.That(Depth(at), Is.GreaterThanOrEqualTo(-1e-3f), "inside the door");
                        lastTunnel[ship] = (at, bay);
                    }
                    else if (!h.IsVisible(ship) && lastTunnel.TryGetValue(ship, out var last))
                    {
                        var share = Vector3.Distance(last.At, world.Bays.Get(last.Bay).Launch.Position)
                            / Vector3.Distance(world.TunnelEnd(last.Bay), world.Bays.Get(last.Bay).Launch.Position);
                        // Ships speed up inside, so the last step before the slot ends covers the most ground.
                        Assert.That(share, Is.GreaterThan(0.8f), $"ship {ship} was deep in the tunnel when it landed");
                        landed++;
                        lastTunnel.Remove(ship);
                    }
                }
            });

            Assert.That(landed, Is.GreaterThan(20));
        }

        [Test]
        public void ALandingShip_NeverStops_FromTheApproachToTheTunnelEnd()
        {
            var (worstJump, slowest, landed) = DrawnSpeeds(landing: true);
            Assert.That(landed, Is.GreaterThan(20));
            Assert.That(slowest, Is.GreaterThan(10f), "m/s in the slowest drawn step");
            Assert.That(worstJump, Is.LessThan(2.5f), "speed ratio between two drawn steps");
        }

        [Test]
        public void ALaunchingShip_NeverStops_FromTheTunnelEndOut()
        {
            var (worstJump, slowest, launched) = DrawnSpeeds(landing: false);
            Assert.That(launched, Is.GreaterThan(20));
            Assert.That(slowest, Is.GreaterThan(10f), "m/s in the slowest drawn step");
            Assert.That(worstJump, Is.LessThan(2.5f), "speed ratio between two drawn steps");
        }

        /// <summary>Drawn speeds of civilians in the steps around their tunnel trips: the largest ratio between
        /// two following steps, the slowest step, and how many trips were seen. Landing: from three steps before
        /// the door until the ship is gone. Launching: from the tunnel end until three steps outside.</summary>
        private static (float WorstJump, float Slowest, int Trips) DrawnSpeeds(bool landing)
        {
            const float NearDoor = 4f; // about three steps at the glide speed

            var (_, hub) = Setup(Config(start: 200));
            var world = hub.World;
            var speeds = new Dictionary<int, List<float>>();
            var outside = new Dictionary<int, int>();
            var worstJump = 1f;
            var slowest = float.MaxValue;
            var trips = 0;

            void Finish(int ship)
            {
                var list = speeds[ship];
                speeds.Remove(ship);
                outside.Remove(ship);
                // A ship may start slowly from rest at the tunnel end: it is measured from its first step above
                // 10 m/s, and from then on it must not stop or change speed abruptly.
                var first = list.FindIndex(speed => speed > 10f);
                for (var i = System.Math.Max(first, 0); i < list.Count; i++)
                {
                    slowest = System.Math.Min(slowest, list[i]);
                    if (i > 0 && i > first)
                    {
                        worstJump = System.Math.Max(worstJump, System.Math.Max(list[i] / list[i - 1], list[i - 1] / list[i]));
                    }
                }

                trips++;
            }

            Run(hub, 120f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var inTunnel = world.TryGetTunnel(ship, out var previous, out var current);
                    if (!inTunnel && h.IsVisible(ship))
                    {
                        previous = h.PreviousPositions[ship];
                        current = h.Positions[ship];
                    }

                    var speed = Vector3.Distance(previous, current) * 30f;
                    if (landing)
                    {
                        var onTrip = h.StateOf(ship) == CivilianState.Landing && (inTunnel
                            || Vector3.Distance(current, world.Bays.Get(world.Bays.BayOf(ship)).Launch.Position) < NearDoor);
                        if (onTrip)
                        {
                            (speeds.TryGetValue(ship, out var list) ? list : speeds[ship] = new List<float>()).Add(speed);
                        }
                        else if (speeds.ContainsKey(ship))
                        {
                            Finish(ship);
                        }

                        continue;
                    }

                    if (inTunnel && world.Bays.IsLaunching(ship))
                    {
                        if (world.Bays.SlotTimeLeft(ship) < BayRegistry.SlotSeconds(world.Bays.SizeOf(ship)) - 0.01f)
                        {
                            (speeds.TryGetValue(ship, out var list) ? list : speeds[ship] = new List<float>()).Add(speed);
                        }
                    }
                    else if (speeds.ContainsKey(ship) && h.IsVisible(ship))
                    {
                        speeds[ship].Add(speed);
                        outside[ship] = outside.TryGetValue(ship, out var n) ? n + 1 : 1;
                        if (outside[ship] == 3)
                        {
                            Finish(ship);
                        }
                    }
                }
            });

            return (worstJump, slowest, trips);
        }

        [Test]
        public void AFlyingOrDockedShip_IsNotInATunnel()
        {
            var (_, hub) = Setup(Config());
            var world = hub.World;
            Assert.That(Enumerable.Range(0, hub.Count).Any(s => world.TryGetTunnel(s, out _, out _)), Is.False, "all docked");
            Run(hub, 60f);
            foreach (var ship in Ships(hub, s => hub.StateOf(s) == CivilianState.Flying))
            {
                Assert.That(world.TryGetTunnel(ship, out _, out _), Is.False);
            }
        }
    }
}
