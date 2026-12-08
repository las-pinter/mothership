using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;
using MState = Mothership.Sim.Hub.MaintenanceState;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Jobs, fuel and maintenance.</summary>
    public class HubJobTests
    {
        [Test]
        public void Shuttles_FillTheDockRoom()
        {
            var (_, hub) = Setup(Config(start: 25, allSmall: true), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()));

            hub.World.Step();

            Assert.That(hub.CountRole(CivilianRole.Shuttle), Is.EqualTo(12));
            Assert.That(hub.CountRole(CivilianRole.Jobless), Is.EqualTo(13), "a drop-off gives civilians no job");
        }

        [Test]
        public void Civilians_NeverMine()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()));

            Run(hub, 300f);

            Assert.That(hub.Resources, Is.Zero);
            Assert.That(hub.Facilities.BerthedCount(hub.World.Tree.Facilities().First(f => f.Def.Type == FacilityType.DropOff).Node),
                Is.Zero);
        }

        [Test]
        public void DeletingTheDock_SendsShuttlesHome()
        {
            var (tree, hub) = Setup(Config(), (Starboard, Dock(12)), (Top, LaunchBay()));
            Run(hub, 120f);
            var before = hub.CountRole(CivilianRole.Shuttle);

            tree.Detach(tree.Facilities().Single().Node);
            Run(hub, 120f);

            Assert.That(before, Is.GreaterThan(0));
            Assert.That(hub.CountRole(CivilianRole.Shuttle), Is.EqualTo(0));
            Assert.That(hub.CountState(CivilianState.Berthed) + hub.CountState(CivilianState.Queued), Is.EqualTo(0));
        }

        [Test]
        public void QueuedShips_TakeFreedBerths_AndStopBurningFuel()
        {
            // 20 shuttles share one slow berth: lines form, and line heads move into the freed berth.
            var slow = ShipTreeFacilityTests.FacilityBlock(FacilityType.Dock, berths: 1, service: 20f, jobRoom: 20);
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
            var (_, hub) = Setup(Config(fuelSeconds: 600f), (Starboard, Dock(12)), (Top, LaunchBay()));
            var lastFuel = new float[hub.Capacity];
            var lastState = new CivilianState[hub.Capacity];
            hub.World.Step();
            Run(hub, 200f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var state = h.StateOf(ship);
                    var still = state == CivilianState.Berthed || !h.IsVisible(ship);
                    var wasStill = lastState[ship] == CivilianState.Berthed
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
            // Two docks: shuttles fly dock to dock (a single dock sends them out to far points; see the M5 study).
            var (_, hub) = Setup(Config(), (Starboard, Dock(12)), (Port, Depot()), (Top, LaunchBay()), (PortEnd, Dock(12)));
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
        public void WithoutADepot_ShuttlesDockToRefuel()
        {
            var (_, hub) = Setup(Config(), (Starboard, Dock(12)), (Top, LaunchBay()));
            var dockRefuels = 0;
            var last = Enumerable.Repeat(1f, hub.Capacity).ToArray();
            Run(hub, 900f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.RoleOf(ship) == CivilianRole.Shuttle && !h.IsVisible(ship) && h.FuelOf(ship) > last[ship] + 0.05f)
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
            var (_, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, Dock(12)), (Top, LaunchBay()));
            Run(hub, 300f);
            var stranded = Ships(hub, s => hub.StateOf(s) == CivilianState.Stranded);
            Assert.That(stranded, Is.Not.Empty);
            Assert.That(stranded.All(s => hub.RoleOf(s) != CivilianRole.Jobless));
        }

        [Test]
        public void MaintenanceShips_RescueStrandedShips()
        {
            var (_, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
            Assert.That(hub.MaintenanceCount, Is.EqualTo(0), "ships appear on the first step");
            hub.World.Step();
            Assert.That(hub.MaintenanceCount, Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, 3).Select(hub.MaintenanceVisible), Has.All.False, "they start inside");

            var rescues = 0;
            var wasStranded = new bool[hub.Capacity];
            var wasVisible = new bool[3];
            var landings = 0;
            Run(hub, 600f, h =>
            {
                for (var m = 0; m < 3; m++)
                {
                    var visible = h.MaintenanceVisible(m);
                    if (wasVisible[m] && !visible)
                    {
                        landings++;
                        var door = h.Bays.Bays.Min(b => Vector3.Distance(b.Launch.Position, h.MaintenancePreviousPosition(m)));
                        Assert.That(door, Is.LessThan(1f), "a maintenance ship lands at the door");
                    }

                    wasVisible[m] = visible;
                }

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
            Assert.That(landings, Is.GreaterThan(0));
        }

        [Test]
        public void WithoutALaunchBay_NobodyIsRescued()
        {
            // Maintenance ships need the Launch Bay; remove it once some shuttles strand.
            var (tree, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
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
            var (_, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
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
            var (tree, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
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
            var (tree, hub) = Setup(Config(fuelSeconds: 40f), (Starboard, Dock(12)), (Port, Maintenance()), (Top, LaunchBay()));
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
