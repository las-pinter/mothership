using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Door stops (M6b): a jobless outing passes 1 to 3 doors, stopping 5 to 20 s inside each, comes out of a
    /// random door and then lands; a ship inside a door stays in while enemies are near.</summary>
    public class HubDoorTests
    {
        private static readonly Vector3[] DoorPlaces =
        {
            new Vector3(0f, 0f, 125f), new Vector3(0f, 0f, -125f), new Vector3(0f, 75f, 0f),
        };

        /// <summary>The bay test hull with three doors: both long sides and the top.</summary>
        private static HullDef HullWithBaysAndDoors()
        {
            var hull = ShipTreeBayTests.HullWithBays();
            return new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, hull.Bays, doors: new[]
            {
                new DoorDef(new Pose(DoorPlaces[0], TestShapes.Facing(Vector3.UnitZ))),
                new DoorDef(new Pose(DoorPlaces[1], TestShapes.Facing(-Vector3.UnitZ))),
                new DoorDef(new Pose(DoorPlaces[2], TestShapes.Facing(Vector3.UnitY))),
            });
        }

        private sealed class Outings
        {
            public readonly List<int> StopsPerOuting = new List<int>();
            public readonly List<float> StopSeconds = new List<float>();
            public int SameDoor;
            public int OtherDoor;
            public int SeenInside;
            public int VisibleInside;
        }

        private static Outings Watch(Mothership.Sim.Hub hub, float seconds)
        {
            var result = new Outings();
            var stops = new int[hub.Capacity];
            var inside = new float[hub.Capacity];
            var entered = new Vector3[hub.Capacity];
            var was = new CivilianState[hub.Capacity];
            Run(hub, seconds, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var now = h.StateOf(ship);
                    if (now == CivilianState.InDoor)
                    {
                        result.SeenInside++;
                        result.VisibleInside += h.IsVisible(ship) ? 1 : 0;
                        if (was[ship] != CivilianState.InDoor)
                        {
                            stops[ship]++;
                            inside[ship] = 0f;
                            entered[ship] = h.Positions[ship];
                        }

                        inside[ship] += h.World.StepSeconds;
                    }
                    else if (was[ship] == CivilianState.InDoor)
                    {
                        result.StopSeconds.Add(inside[ship]);
                        var exit = h.FlightOf(ship).Path[0].Position;
                        if (Vector3.Distance(exit, entered[ship]) < 1f) result.SameDoor++; else result.OtherDoor++;
                    }

                    if (now == CivilianState.LandingLine && was[ship] != CivilianState.LandingLine && stops[ship] > 0)
                    {
                        result.StopsPerOuting.Add(stops[ship]);
                        stops[ship] = 0;
                    }

                    was[ship] = now;
                }
            });

            return result;
        }

        [Test]
        public void AnOuting_PassesOneToThreeDoors_ThenLands()
        {
            var (_, hub) = SetupOn(HullWithBaysAndDoors(), Config(start: 60, fuelSeconds: 10000f));
            var outings = Watch(hub, 300f);
            Assert.That(outings.StopsPerOuting.Count, Is.GreaterThan(10));
            Assert.That(outings.StopsPerOuting, Has.All.InRange(1, 3));
            Assert.That(outings.StopsPerOuting.Distinct().OrderBy(n => n), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(outings.SeenInside, Is.GreaterThan(0));
            Assert.That(outings.VisibleInside, Is.Zero, "a ship inside a door is hidden");
            Assert.That(hub.DoorStops, Is.GreaterThanOrEqualTo(outings.StopSeconds.Count), "the hub counts every stop");
        }

        [Test]
        public void AStop_Lasts5To20s_AndTheShipComesOutOfAnyDoor()
        {
            var (_, hub) = SetupOn(HullWithBaysAndDoors(), Config(start: 60, fuelSeconds: 10000f));
            var outings = Watch(hub, 300f);
            var step = hub.World.StepSeconds;
            Assert.That(outings.StopSeconds.Count, Is.GreaterThan(20));
            Assert.That(outings.StopSeconds, Has.All.InRange(5f - step, 20f + step));
            Assert.That(outings.StopSeconds.Min(), Is.LessThan(9f), "spread over the range");
            Assert.That(outings.StopSeconds.Max(), Is.GreaterThan(16f));
            Assert.That(outings.SameDoor, Is.GreaterThan(0), "sometimes back out of the same door");
            Assert.That(outings.OtherDoor, Is.GreaterThan(outings.SameDoor), "mostly out of another one");
        }

        [Test]
        public void AShipInsideADoor_StaysIn_UntilTheAllClear()
        {
            var (_, hub) = SetupOn(HullWithBaysAndDoors(), Config(start: 60, fuelSeconds: 10000f));
            var world = hub.World;
            for (var i = 0; i < 30 * 120 && hub.CountState(CivilianState.InDoor) < 3; i++)
            {
                world.Step();
            }

            var inside = Ships(hub, s => hub.StateOf(s) == CivilianState.InDoor);
            Assert.That(inside.Length, Is.GreaterThanOrEqualTo(3));
            var enemy = world.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, new Vector3(0f, 0f, 1000f))[0];
            Run(world, 30f);
            Assert.That(inside.Select(hub.StateOf), Has.All.EqualTo(CivilianState.InDoor), "30 s with an enemy near: still inside");

            world.Enemies.Damage(enemy, 1e6f);
            Run(world, 40f);
            Assert.That(inside.Count(s => hub.StateOf(s) != CivilianState.InDoor), Is.GreaterThan(0), "out again after the all-clear");
        }

        private static bool BoundForADoor(Mothership.Sim.Hub hub, int ship) => hub.StateOf(ship) == CivilianState.Flying
            && DoorPlaces.Any(d => Vector3.Distance(hub.FlightOf(ship).Destination, d) < 0.01f);

        private static int[] StepUntil(Mothership.Sim.Hub hub, System.Func<int, bool> where, int count)
        {
            var ships = new int[0];
            for (var i = 0; i < 30 * 120 && (ships = Ships(hub, s => where(s))).Length < count; i++)
            {
                hub.World.Step();
            }

            Assert.That(ships.Length, Is.GreaterThanOrEqualTo(count));
            return ships;
        }

        [Test]
        public void ANetChange_KeepsShipsBoundForTheirDoors()
        {
            var (tree, hub) = SetupOn(HullWithBaysAndDoors(), Config(start: 60, fuelSeconds: 10000f));
            var bound = StepUntil(hub, s => BoundForADoor(hub, s), 3);
            var goals = bound.ToDictionary(s => s, s => hub.FlightOf(s).Destination);
            tree.Attach(ShipTree.HullNode, Starboard, TestShapes.Block("bow-block", SizeClass.Medium, SizeClass.Small), out _);
            hub.World.Step();
            foreach (var ship in bound.Where(s => hub.StateOf(s) == CivilianState.Flying))
            {
                Assert.That(hub.FlightOf(ship).Destination, Is.EqualTo(goals[ship]), "still bound for the same door");
            }

            Run(hub, 60f);
            Assert.That(bound.Count(s => hub.StateOf(s) != CivilianState.Flying || !BoundForADoor(hub, s)), Is.GreaterThan(0),
                "they get there");
        }

        [Test]
        public void AShipInADoorOfARemovedPart_ComesOut_AndLands()
        {
            var bays = ShipTreeBayTests.HullWithBays();
            var (tree, hub) = SetupOn(bays, Config(start: 60, fuelSeconds: 10000f));
            tree.Attach(ShipTree.HullNode, Top, ShipTreeDoorTests.BlockWithDoors(), out var block);
            var inside = StepUntil(hub, s => hub.StateOf(s) == CivilianState.InDoor, 1);
            tree.Detach(block);
            Run(hub, 25f);
            Assert.That(inside.Select(hub.StateOf), Has.None.EqualTo(CivilianState.InDoor), "out after its stop");
            Run(hub, 120f);
            Assert.That(inside.Select(hub.StateOf), Has.None.EqualTo(CivilianState.Flying), "landed, not stuck outside");
        }

        [Test]
        public void AShipLeavingADoor_WithNoBayLeft_StillFliesOutOfTheDoor()
        {
            var hull = ShipTreeDoorTests.HullWithDoor();
            var (tree, hub) = SetupOn(hull, Config(start: 60, fuelSeconds: 10000f), (Starboard, LaunchBay()), (Port, LaunchBay()));
            var inside = StepUntil(hub, s => hub.StateOf(s) == CivilianState.InDoor, 1);
            foreach (var bay in tree.Bays().Select(b => b.Node).Distinct().ToArray())
            {
                tree.Detach(bay);
            }

            var door = hub.World.Doors.Single();
            var farthest = new float[hub.Capacity];
            Run(hub, 25f, h =>
            {
                foreach (var ship in inside.Where(s => h.StateOf(s) == CivilianState.Flying))
                {
                    farthest[ship] = System.Math.Max(farthest[ship], Vector3.Distance(h.Positions[ship], door.Pose.Position));
                }
            });

            // With one door the next stop may be the same door again; what matters is that it flew out of it.
            Assert.That(inside.Select(s => farthest[s]), Has.All.GreaterThan(new HubConfig().LaneDistance - 1f),
                "out to the approach point, not stuck in the opening");
        }

        [Test]
        public void AShipBoundForADoor_FleesToABay_WhenAnEnemyComes()
        {
            var (_, hub) = SetupOn(HullWithBaysAndDoors(), Config(start: 60, fuelSeconds: 10000f));
            var bound = StepUntil(hub, s => BoundForADoor(hub, s), 1);
            hub.World.Enemies.Spawn(Fighter(fuelSeconds: 1000f), 1, new Vector3(0f, 0f, 1000f));
            Run(hub.World, 1f);
            Assert.That(bound.Where(s => hub.StateOf(s) == CivilianState.Flying).Select(hub.Bays.BayOf), Has.All.GreaterThanOrEqualTo(0),
                "turned for a bay");
        }

        [Test]
        public void WithoutDoors_AVisitFliesStraightToABay()
        {
            var (_, hub) = Setup(Config(start: 60, fuelSeconds: 10000f));
            var outings = Watch(hub, 120f);
            Assert.That(outings.SeenInside, Is.Zero);
        }
    }
}
