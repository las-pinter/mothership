using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;
using MState = Mothership.Sim.Hub.MaintenanceState;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Jobs, fuel and maintenance.</summary>
    public class HubJobTests
    {
        [Test]
        public void Jobs_GoToTheRoleWithTheMostRoom()
        {
            var (_, hub) = Setup(Config(start: 25, allSmall: true), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()));
            hub.World.Step();
            // Miners until both have 12 free, then alternating: 8 + 9 miners, 8 shuttles.
            Assert.That(hub.CountRole(CivilianRole.Miner), Is.EqualTo(17));
            Assert.That(hub.CountRole(CivilianRole.Shuttle), Is.EqualTo(8));
        }

        [Test]
        public void WithoutALaunchBay_NobodyMines_UntilOneIsBuilt()
        {
            var (tree, hub) = Setup(Config(), (Starboard, DropOff(20)));
            Run(hub, 30f);
            Assert.That(hub.CountRole(CivilianRole.Miner), Is.EqualTo(0));

            tree.Attach(ShipTree.HullNode, Top, LaunchBay(), out _);
            Run(hub, 30f);
            Assert.That(hub.CountRole(CivilianRole.Miner), Is.GreaterThan(0));
            Assert.That(Ships(hub, s => hub.RoleOf(s) == CivilianRole.Miner).Select(hub.SizeOf), Has.None.EqualTo(SizeClass.Large),
                "the Launch Bay has Medium slots");
        }

        [Test]
        public void Miners_LaunchOnlyFromTheLaunchBay()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Top, LaunchBay()));
            var launches = 0;
            Run(hub, 120f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.RoleOf(ship) == CivilianRole.Miner && h.StateOf(ship) == CivilianState.Launching)
                    {
                        Assert.That(h.Bays.Get(h.Bays.BayOf(ship)).Def.Class, Is.EqualTo(BayClass.MilitaryUtility));
                        launches++;
                    }
                }
            });

            Assert.That(launches, Is.GreaterThan(0));
        }

        [Test]
        public void Miners_AddTenPerUnload()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Top, LaunchBay()));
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
        public void DeletingTheDropOff_SendsMinersHome()
        {
            var (tree, hub) = Setup(Config(), (Starboard, DropOff(20)), (Top, LaunchBay()));
            Run(hub, 120f);
            tree.Detach(tree.Facilities().Single().Node);
            hub.World.Step();
            var resources = hub.Resources;
            Run(hub, 120f);

            Assert.That(hub.CountRole(CivilianRole.Miner), Is.EqualTo(0));
            Assert.That(hub.CountState(CivilianState.Mining), Is.EqualTo(0));
            Assert.That(hub.Resources, Is.EqualTo(resources));
        }

        [Test]
        public void QueuedShips_TakeFreedBerths_AndStopBurningFuel()
        {
            // 20 miners share one slow berth: lines form, and line heads move into the freed berth.
            var slow = ShipTreeFacilityTests.FacilityBlock(FacilityType.DropOff, berths: 1, service: 20f, jobRoom: 20);
            var (_, hub) = Setup(Config(), (Starboard, slow), (Top, LaunchBay()));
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

            Assert.That(promoted, Is.GreaterThan(0), "some ships waited in line and then got a berth");
        }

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

        [Test]
        public void Fuel_DrainsOnlyWhileMoving_AndJoblessShipsNeverDrain()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 600f), (Starboard, DropOff(20)), (Top, LaunchBay()));
            var lastFuel = new float[hub.Capacity];
            var lastState = new CivilianState[hub.Capacity];
            hub.World.Step();
            Run(hub, 200f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var state = h.StateOf(ship);
                    var still = state == CivilianState.Mining || state == CivilianState.Berthed || !h.IsVisible(ship);
                    var wasStill = lastState[ship] == CivilianState.Mining || lastState[ship] == CivilianState.Berthed
                        || lastState[ship] < CivilianState.Flying;
                    if (still && wasStill && h.FuelOf(ship) < lastFuel[ship])
                    {
                        Assert.Fail($"ship {ship} burned fuel while {state}");
                    }

                    if (h.RoleOf(ship) == CivilianRole.Jobless)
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
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Port, Depot()), (Top, LaunchBay()));
            var refuels = 0;
            var last = Enumerable.Repeat(1f, hub.Capacity).ToArray();
            Run(hub, 600f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.FuelOf(ship) > last[ship] + 0.05f && h.RoleOf(ship) != CivilianRole.Jobless)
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
        public void WithoutADepot_MinersDockToRefuel()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Top, LaunchBay()));
            var dockRefuels = 0;
            var last = Enumerable.Repeat(1f, hub.Capacity).ToArray();
            Run(hub, 900f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.RoleOf(ship) == CivilianRole.Miner && !h.IsVisible(ship) && h.FuelOf(ship) > last[ship] + 0.05f)
                    {
                        dockRefuels++;
                    }

                    last[ship] = h.FuelOf(ship);
                }
            });

            Assert.That(dockRefuels, Is.GreaterThan(0));
        }

        [Test]
        public void ShortTanks_StrandJobShips_Only()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, DropOff(20)), (Top, LaunchBay()));
            Run(hub, 300f);
            var stranded = Ships(hub, s => hub.StateOf(s) == CivilianState.Stranded);
            Assert.That(stranded, Is.Not.Empty);
            Assert.That(stranded.All(s => hub.RoleOf(s) != CivilianRole.Jobless));
        }

        [Test]
        public void MaintenanceShips_RescueStrandedShips()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, DropOff(20)), (Port, Maintenance()), (Top, LaunchBay()));
            Assert.That(hub.MaintenanceCount, Is.EqualTo(0), "ships appear on the first step");
            hub.World.Step();
            Assert.That(hub.MaintenanceCount, Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, 3).Select(hub.MaintenanceVisible), Has.All.False, "they start inside");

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
        public void WithoutALaunchBay_NobodyIsRescued()
        {
            // Miners need the Launch Bay; remove it once some are out and strand.
            var (tree, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, DropOff(20)), (Port, Maintenance()), (Top, LaunchBay()));
            var guard = 0;
            while (hub.CountState(CivilianState.Stranded) == 0 && guard++ < 30 * 600)
            {
                hub.World.Step();
                if (hub.CountState(CivilianState.Stranded) > 0)
                {
                    tree.Detach(tree.Bays().Single(b => b.Def.Class == BayClass.MilitaryUtility).Node);
                }
            }

            Assert.That(hub.CountState(CivilianState.Stranded), Is.GreaterThan(0));
            Run(hub, 120f);

            var stranded = Ships(hub, s => hub.StateOf(s) == CivilianState.Stranded);
            Assert.That(stranded, Is.Not.Empty);
            Assert.That(stranded.All(s => hub.RescuerOf(s) < 0), "no ship can launch to them");
        }

        [Test]
        public void Rescue_LaunchesRefuelsForTheServiceTimeAndLandsAgain()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, DropOff(20)), (Port, Maintenance()), (Top, LaunchBay()));
            var states = new List<MState>();
            var refuelTicks = 0;
            Run(hub, 600f, h =>
            {
                var state = h.MaintenanceStateOf(0);
                if (states.Count == 0 || states[states.Count - 1] != state)
                {
                    states.Add(state);
                }

                if (state == MState.Refuelling && states.Count <= 5)
                {
                    refuelTicks++;
                }
            });

            // After landing it may be docked for a tick or dispatched again at once.
            Assert.That(states.Take(8), Is.EqualTo(new[]
            {
                MState.Docked, MState.WaitingLaunch, MState.Launching, MState.Outbound, MState.Refuelling,
                MState.Returning, MState.LandingLine, MState.Landing,
            }));
            Assert.That(states[8], Is.EqualTo(MState.Docked).Or.EqualTo(MState.WaitingLaunch));
            Assert.That(refuelTicks / 30f, Is.EqualTo(5f).Within(0.1f), "the dock's 5 s service time");
        }

        [Test]
        public void DeletingTheMaintenanceDock_RemovesItsShips_AndTheirTargetsWait()
        {
            var (tree, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, DropOff(20)), (Port, Maintenance()), (Top, LaunchBay()));
            var guard = 0;
            while (Enumerable.Range(0, hub.Count).All(s => hub.RescuerOf(s) < 0) && guard++ < 30 * 600)
            {
                hub.World.Step();
            }

            Assert.That(Enumerable.Range(0, hub.Count).Any(s => hub.RescuerOf(s) >= 0), "a rescue started");
            tree.Detach(tree.Facilities().Single(f => f.Def.Type == FacilityType.Maintenance).Node);
            hub.World.Step();

            Assert.That(hub.MaintenanceCount, Is.EqualTo(0));
            Assert.That(Enumerable.Range(0, hub.Count).All(s => hub.RescuerOf(s) < 0));
            Assert.That(hub.CountState(CivilianState.Stranded), Is.GreaterThan(0));
        }

        [Test]
        public void ShipsTooBigForEveryBay_NeverBecomeShuttles()
        {
            var hull = Parts.TestShapes.Hull();
            var smallOnly = new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, new[]
            {
                ShipTreeBayTests.Bay(BayClass.Civilian, new System.Numerics.Vector3(0f, 0f, 125f), SizeClass.Small),
                ShipTreeBayTests.Bay(BayClass.Civilian, new System.Numerics.Vector3(0f, 0f, -125f), SizeClass.Small),
            });
            var (_, hub) = SetupOn(smallOnly, Config(), (Starboard, Dock(60)));
            Run(hub, 5f);
            var shuttles = Ships(hub, s => hub.RoleOf(s) == CivilianRole.Shuttle);
            Assert.That(shuttles, Is.Not.Empty);
            Assert.That(shuttles.Select(hub.SizeOf), Has.All.EqualTo(SizeClass.Small));
        }

        [Test]
        public void ReplacingTheMaintenanceDockAndLaunchBayAtOnce_LeavesTheNewShipsDocked()
        {
            var (tree, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, DropOff(20)), (Port, Maintenance()), (Top, LaunchBay()));
            var guard = 0;
            while (!Enumerable.Range(0, hub.MaintenanceCount).Any(i => hub.MaintenanceStateOf(i) == MState.LandingLine) && guard++ < 30 * 900)
            {
                hub.World.Step();
            }

            Assert.That(guard, Is.LessThan(30 * 900), "a maintenance ship lined up to land");
            tree.Detach(tree.Facilities().Single(f => f.Def.Type == FacilityType.Maintenance).Node);
            tree.Detach(tree.Bays().Single(b => b.Def.Class == BayClass.MilitaryUtility).Node);
            Assert.That(tree.Attach(ShipTree.HullNode, Port, Maintenance(), out _), Is.EqualTo(AttachResult.Ok));
            hub.World.Step();

            Assert.That(hub.MaintenanceCount, Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, 3).Select(hub.MaintenanceStateOf), Has.All.EqualTo(MState.Docked));
        }
    }
}
