using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class HubTests
    {
        private const int Starboard = 0;
        private const int Port = 1;
        private const int Top = 2;

        private static HubConfig Config(int start = 100, int max = 2000, float fuelSeconds = 240f)
        {
            return new HubConfig { StartCivilians = start, MaxCivilians = max, FuelSeconds = fuelSeconds };
        }

        private static PartDef DropOff(int room = 20) => ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 4, service: 4f, jobRoom: room);
        private static PartDef Dock(int room = 12) => ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock, berths: 4, service: 5f, jobRoom: room);
        private static PartDef Depot() => ShipTreeFacilityTests.FacilityBlock(FacilityType.Refuel, berths: 3, service: 6f, jobRoom: 0);
        private static PartDef Maintenance() => ShipTreeFacilityTests.FacilityBlock(FacilityType.Maintenance, berths: 1, service: 5f, jobRoom: 0, maintenanceShips: 3);

        private static (ShipTree Tree, Mothership.Sim.Hub Hub) Setup(HubConfig config, params (int Slot, PartDef Part)[] parts)
        {
            var tree = new ShipTree(TestShapes.Hull());
            foreach (var (slot, part) in parts)
            {
                Assert.That(tree.Attach(ShipTree.HullNode, slot, part, out _), Is.EqualTo(AttachResult.Ok));
            }

            return (tree, new Mothership.Sim.Hub(config, tree));
        }

        private static void Run(Mothership.Sim.Hub hub, float seconds, Action<Mothership.Sim.Hub> eachTick = null)
        {
            var ticks = (int)(seconds * 30f);
            for (var i = 0; i < ticks; i++)
            {
                hub.Step();
                eachTick?.Invoke(hub);
            }
        }

        // Task 4: population, jobs, mining, counter, fallback.

        [Test]
        public void WithoutFacilities_EveryoneFliesTraffic()
        {
            var (_, hub) = Setup(Config());
            Run(hub, 1f);
            Assert.That(hub.Count, Is.EqualTo(100));
            Assert.That(hub.CountRole(CivilianRole.Traffic), Is.EqualTo(100));
        }

        [Test]
        public void AddCivilians_StopsAtTheCap()
        {
            var (_, hub) = Setup(Config(start: 100, max: 150));
            Assert.That(hub.AddCivilians(10), Is.EqualTo(10));
            Assert.That(hub.AddCivilians(100), Is.EqualTo(40));
            Assert.That(hub.Count, Is.EqualTo(150));
        }

        [Test]
        public void Jobs_GoToTheRoleWithTheMostRoom()
        {
            var (_, hub) = Setup(Config(start: 25), (Starboard, DropOff(20)), (Port, Dock(12)));
            hub.Step();
            // Miners until both have 12 free, then alternating: 8 + 9 miners, 8 shuttles.
            Assert.That(hub.CountRole(CivilianRole.Miner), Is.EqualTo(17));
            Assert.That(hub.CountRole(CivilianRole.Shuttle), Is.EqualTo(8));
        }

        [Test]
        public void BuildingADropOff_PullsTrafficIntoMining()
        {
            var (tree, hub) = Setup(Config());
            Run(hub, 1f);
            tree.Attach(ShipTree.HullNode, Starboard, DropOff(20), out _);
            hub.Step();
            Assert.That(hub.CountRole(CivilianRole.Miner), Is.EqualTo(20));
            Assert.That(hub.CountRole(CivilianRole.Traffic), Is.EqualTo(80));
        }

        [Test]
        public void Miners_AddTenPerUnload()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)));
            var seen = new List<long>();
            Run(hub, 360f, h =>
            {
                if (seen.Count == 0 || seen[seen.Count - 1] != h.Resources)
                {
                    seen.Add(h.Resources);
                }
            });

            Assert.That(hub.Resources, Is.GreaterThan(0));
            Assert.That(seen.All(r => r % 10 == 0), Is.True, "every change is a whole unload of 10");
        }

        [Test]
        public void DeletingTheDropOff_SendsMinersBackToTraffic()
        {
            var (tree, hub) = Setup(Config(), (Starboard, DropOff(20)));
            Run(hub, 120f);
            tree.Detach(tree.Facilities().Single().Node);
            hub.Step();
            var resources = hub.Resources;
            Run(hub, 60f);

            Assert.That(hub.CountRole(CivilianRole.Miner), Is.EqualTo(0));
            Assert.That(hub.Resources, Is.EqualTo(resources));
        }

        [Test]
        public void JobShips_NeverFlyThroughTheHull()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, Depot()));
            Run(hub, 300f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var p = h.Positions[ship];
                    var inside = MathF.Abs(p.X) < 500f && MathF.Abs(p.Y) < 75f && MathF.Abs(p.Z) < 125f;
                    Assert.That(inside, Is.False, $"ship {ship} at {p} ({h.RoleOf(ship)}, {h.StateOf(ship)})");
                }
            });
        }

        [Test]
        public void QueuedShips_TakeFreedBerths_AndStopBurningFuel()
        {
            // 20 miners share one slow berth: queues form, and queue heads move into the freed berth.
            var slow = ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 1, service: 20f, jobRoom: 20);
            var (_, hub) = Setup(Config(), (Starboard, slow));
            var promoted = 0;
            var wasQueued = new bool[hub.Capacity];
            Run(hub, 600f, h =>
            {
                Assert.That(h.CountState(CivilianState.Berthed), Is.LessThanOrEqualTo(1));
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var berthed = h.Facilities.IsBerthed(ship);
                    Assert.That(h.StateOf(ship) == CivilianState.Berthed, Is.EqualTo(berthed), $"ship {ship} state {h.StateOf(ship)}");
                    if (wasQueued[ship] && berthed)
                    {
                        promoted++;
                    }

                    wasQueued[ship] = h.StateOf(ship) == CivilianState.Queued;
                }
            });

            Assert.That(promoted, Is.GreaterThan(0), "some ships waited in the queue and then got a berth");
        }

        [Test]
        public void SameSeedAndBuilds_GiveTheSameHub()
        {
            (Vector3[], long) Once()
            {
                var (_, hub) = Setup(Config(fuelSeconds: 90f), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, Maintenance()));
                Run(hub, 300f);
                return (hub.Positions.Take(hub.Count).ToArray(), hub.Resources);
            }

            var a = Once();
            var b = Once();
            Assert.That(b.Item1, Is.EqualTo(a.Item1));
            Assert.That(b.Item2, Is.EqualTo(a.Item2));
        }

        [Test]
        public void TwoThousandCivilians_StepUnderFiveMilliseconds()
        {
            var (_, hub) = Setup(Config(start: 2000), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, Depot()));
            Run(hub, 60f); // warm-up: jobs assigned, queues and lanes formed

            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int steps = 300;
            Run(hub, steps / 30f);
            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"HUB_STEP_MS {milliseconds:F3} for {hub.Count} civilians");
            Assert.That(milliseconds, Is.LessThan(5.0));
        }

        // Task 5: shuttles.

        [Test]
        public void Shuttles_TravelBetweenDifferentDocks()
        {
            var (_, hub) = Setup(Config(start: 20), (Starboard, Dock(12)), (Port, Dock(12)));
            var visited = new Dictionary<int, HashSet<int>>();
            Run(hub, 300f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.RoleOf(ship) == CivilianRole.Shuttle && h.LastDockOf(ship) >= 0)
                    {
                        if (!visited.TryGetValue(ship, out var set))
                        {
                            visited[ship] = set = new HashSet<int>();
                        }

                        set.Add(h.LastDockOf(ship));
                    }
                }
            });

            Assert.That(visited.Values.Count(v => v.Count == 2), Is.GreaterThan(0));
        }

        [Test]
        public void OneDock_ShuttlesFlyOutAndComeBack()
        {
            var (_, hub) = Setup(Config(start: 10), (Starboard, Dock(12)));
            var berthings = new int[10];
            var wasBerthed = new bool[10];
            Run(hub, 400f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var berthed = h.StateOf(ship) == CivilianState.Berthed;
                    if (berthed && !wasBerthed[ship])
                    {
                        berthings[ship]++;
                    }

                    wasBerthed[ship] = berthed;
                }
            });

            Assert.That(berthings.Max(), Is.GreaterThanOrEqualTo(2));
        }

        // Task 6: fuel.

        [Test]
        public void Fuel_DrainsOnlyWhileMoving_AndTrafficNeverDrains()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 600f), (Starboard, DropOff(20)));
            var lastFuel = new float[hub.Capacity];
            var lastState = new CivilianState[hub.Capacity];
            hub.Step();
            Run(hub, 200f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var state = h.StateOf(ship);
                    var still = state == CivilianState.Mining || state == CivilianState.Berthed;
                    var wasStill = lastState[ship] == CivilianState.Mining || lastState[ship] == CivilianState.Berthed;
                    if (still && wasStill && h.FuelOf(ship) < lastFuel[ship])
                    {
                        Assert.Fail($"ship {ship} burned fuel while {state}");
                    }

                    if (h.RoleOf(ship) == CivilianRole.Traffic)
                    {
                        Assert.That(h.FuelOf(ship), Is.EqualTo(1f));
                    }

                    lastFuel[ship] = h.FuelOf(ship);
                    lastState[ship] = state;
                }
            });
        }

        [Test]
        public void LowFuel_GoesToRefuel_AndNobodyStrands()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Port, Depot()));
            var refuels = 0;
            var last = Enumerable.Repeat(1f, hub.Capacity).ToArray();
            Run(hub, 600f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.FuelOf(ship) > last[ship] + 0.05f && h.RoleOf(ship) != CivilianRole.Traffic)
                    {
                        refuels++;
                    }

                    last[ship] = h.FuelOf(ship);
                }

                Assert.That(h.CountState(CivilianState.Stranded), Is.EqualTo(0));
            });

            Assert.That(refuels, Is.GreaterThan(0));
        }

        [Test]
        public void WithoutADepot_JobShipsStrand()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 60f), (Starboard, DropOff(20)));
            Run(hub, 240f);
            var stranded = Enumerable.Range(0, hub.Count).Where(s => hub.StateOf(s) == CivilianState.Stranded).ToArray();
            Assert.That(stranded, Is.Not.Empty);
            Assert.That(stranded.All(s => hub.RoleOf(s) != CivilianRole.Traffic));
        }

        // Task 7: maintenance and rescue.

        [Test]
        public void MaintenanceShips_RescueStrandedShips()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 60f), (Starboard, DropOff(20)), (Port, Maintenance()));
            Assert.That(hub.MaintenanceCount, Is.EqualTo(0), "ships appear on the first step");
            hub.Step();
            Assert.That(hub.MaintenanceCount, Is.EqualTo(3));

            var rescues = 0;
            var wasStranded = new bool[hub.Capacity];
            Run(hub, 600f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var stranded = h.StateOf(ship) == CivilianState.Stranded;
                    if (wasStranded[ship] && !stranded)
                    {
                        rescues++;
                        Assert.That(h.FuelOf(ship), Is.GreaterThan(0.9f));
                    }

                    wasStranded[ship] = stranded;
                }
            });

            Assert.That(rescues, Is.GreaterThan(0));
        }

        [Test]
        public void Rescue_GoesOutRefuelsForTheServiceTimeAndReturns()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 60f), (Starboard, DropOff(20)), (Port, Maintenance()));
            var states = new List<Mothership.Sim.Hub.MaintenanceState>();
            var refuelTicks = 0;
            Run(hub, 600f, h =>
            {
                var state = h.MaintenanceStateOf(0);
                if (states.Count == 0 || states[states.Count - 1] != state)
                {
                    states.Add(state);
                }

                if (state == Mothership.Sim.Hub.MaintenanceState.Refuelling && states.Count <= 3)
                {
                    refuelTicks++;
                }
            });

            Assert.That(states.Take(5), Is.EqualTo(new[]
            {
                Mothership.Sim.Hub.MaintenanceState.Idle, Mothership.Sim.Hub.MaintenanceState.Outbound,
                Mothership.Sim.Hub.MaintenanceState.Refuelling, Mothership.Sim.Hub.MaintenanceState.Returning,
                Mothership.Sim.Hub.MaintenanceState.Idle,
            }));
            Assert.That(refuelTicks / 30f, Is.EqualTo(5f).Within(0.1f), "the dock's 5 s service time");
        }

        [Test]
        public void Dispatch_SendsAnIdleShipToTheNearestStranded()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 60f), (Starboard, DropOff(20)), (Port, Maintenance()));
            var checkedOnce = false;
            var wasIdle = true;
            Run(hub, 600f, h =>
            {
                var state = h.MaintenanceStateOf(0);
                if (!checkedOnce && wasIdle && state == Mothership.Sim.Hub.MaintenanceState.Outbound)
                {
                    // The first dispatch of ship 0: its target is the nearest stranded ship it could pick.
                    var origin = h.MaintenancePreviousPosition(0);
                    var target = Enumerable.Range(0, h.Count).Single(s => h.RescuerOf(s) == 0);
                    var others = Enumerable.Range(0, h.Count).Where(s => h.StateOf(s) == CivilianState.Stranded && h.RescuerOf(s) < 0);
                    var nearest = Vector3.DistanceSquared(origin, h.Positions[target]);
                    Assert.That(others.All(s => Vector3.DistanceSquared(origin, h.Positions[s]) >= nearest));
                    checkedOnce = true;
                }

                wasIdle = state == Mothership.Sim.Hub.MaintenanceState.Idle;
            });

            Assert.That(checkedOnce, Is.True);
        }

        [Test]
        public void DeletingTheMaintenanceDock_RemovesItsShips_AndTheirTargetsWait()
        {
            var (tree, hub) = Setup(Config(fuelSeconds: 60f), (Starboard, DropOff(20)), (Port, Maintenance()));
            var guard = 0;
            while (Enumerable.Range(0, hub.Count).All(s => hub.RescuerOf(s) < 0) && guard++ < 30 * 600)
            {
                hub.Step();
            }

            Assert.That(Enumerable.Range(0, hub.Count).Any(s => hub.RescuerOf(s) >= 0), "a rescue started");
            tree.Detach(tree.Facilities().Single(f => f.Def.Type == FacilityType.Maintenance).Node);
            hub.Step();

            Assert.That(hub.MaintenanceCount, Is.EqualTo(0));
            Assert.That(Enumerable.Range(0, hub.Count).All(s => hub.RescuerOf(s) < 0));
            Assert.That(hub.CountState(CivilianState.Stranded), Is.GreaterThan(0));
        }
    }
}
