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
                        Assert.That(Vector3.Distance(previous, world.Bays.Get(bay).Launch.Position),
                            Is.LessThanOrEqualTo(Vector3.Distance(at, world.Bays.Get(bay).Launch.Position) + 1e-3f), "moves inward");
                        lastTunnel[ship] = (at, bay);
                    }
                    else if (!h.IsVisible(ship) && lastTunnel.TryGetValue(ship, out var last))
                    {
                        var share = Vector3.Distance(last.At, world.Bays.Get(last.Bay).Launch.Position)
                            / Vector3.Distance(world.TunnelEnd(last.Bay), world.Bays.Get(last.Bay).Launch.Position);
                        Assert.That(share, Is.GreaterThan(0.85f), $"ship {ship} was deep in the tunnel when it landed");
                        landed++;
                        lastTunnel.Remove(ship);
                    }
                }
            });

            Assert.That(landed, Is.GreaterThan(20));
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
