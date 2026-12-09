using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Mothership.Sim.Tests.Parts;
using NUnit.Framework;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Population, docking and launching, visits, motion.</summary>
    public class HubTests
    {
        [Test]
        public void ALandingCivilian_ReachesTheDoor_BeforeItDisappears()
        {
            var (_, hub) = Setup(Config(start: 200));
            var door = new Dictionary<int, Vector3>();
            var last = new Dictionary<int, Vector3>();
            var worst = 0f;
            var landings = 0;
            Run(hub, 180f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.StateOf(ship) == CivilianState.Landing)
                    {
                        door[ship] = h.Bays.Get(h.Bays.BayOf(ship)).Launch.Position;
                        last[ship] = h.Positions[ship];
                    }
                    else if (!h.IsVisible(ship) && door.TryGetValue(ship, out var at))
                    {
                        worst = System.Math.Max(worst, Vector3.Distance(last[ship], at));
                        landings++;
                        door.Remove(ship);
                    }
                }
            });

            Assert.That(landings, Is.GreaterThan(20));
            Assert.That(worst, Is.LessThan(1f), "metres from the door in the last step it was seen");
        }

        [Test]
        public void AtTheStart_EveryoneIsDockedInside()
        {
            var (_, hub) = Setup(Config());
            Assert.That(hub.Count, Is.EqualTo(100));
            Assert.That(hub.CountState(CivilianState.Docked), Is.EqualTo(100));
            Assert.That(hub.CountInside(), Is.EqualTo(100));
            Assert.That(Ships(hub, hub.IsVisible), Is.Empty);
        }

        [Test]
        public void Civilians_ComeInAllThreeSizes_MostlySmall()
        {
            var (_, hub) = Setup(Config(start: 1000));
            var small = Ships(hub, s => hub.SizeOf(s) == SizeClass.Small).Length;
            var medium = Ships(hub, s => hub.SizeOf(s) == SizeClass.Medium).Length;
            var large = Ships(hub, s => hub.SizeOf(s) == SizeClass.Large).Length;
            Assert.That(small, Is.InRange(540, 660));
            Assert.That(medium, Is.InRange(240, 360));
            Assert.That(large, Is.InRange(60, 140));
        }

        [Test]
        public void Launches_AreSteady_FromTheStart()
        {
            var (_, hub) = Setup(Config());
            var launchesPerWindow = new int[12];
            var wasVisible = new bool[hub.Capacity];
            var tick = 0;
            Run(hub, 120f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var visible = h.IsVisible(ship);
                    if (visible && !wasVisible[ship])
                    {
                        launchesPerWindow[tick / 300]++;
                    }

                    wasVisible[ship] = visible;
                }

                tick++;
            });

            Assert.That(launchesPerWindow, Has.All.GreaterThan(0), string.Join(",", launchesPerWindow));
            Assert.That(hub.CountInside(), Is.GreaterThan(0), "some still rest inside");
        }

        [Test]
        public void Visits_LandAtAnotherBay_AndTheShipDocksAgain()
        {
            var (_, hub) = Setup(Config(start: 30));
            var launchBay = Enumerable.Repeat(-1, hub.Capacity).ToArray();
            var visits = 0;
            Run(hub, 240f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var state = h.StateOf(ship);
                    if (state == CivilianState.Launching)
                    {
                        launchBay[ship] = h.Bays.BayOf(ship);
                    }
                    else if (state == CivilianState.Landing && launchBay[ship] >= 0)
                    {
                        Assert.That(h.Bays.BayOf(ship), Is.Not.EqualTo(launchBay[ship]), $"ship {ship} landed where it launched");
                        launchBay[ship] = -1;
                        visits++;
                    }
                }
            });

            Assert.That(visits, Is.GreaterThan(10));
        }

        [Test]
        public void WithoutASecondBay_NobodyLaunches()
        {
            var noBays = SetupOn(TestShapes.Hull(), Config()).Hub;
            Run(noBays, 150f);
            Assert.That(noBays.CountState(CivilianState.Docked), Is.EqualTo(100));

            var hull = ShipTreeBayTests.HullWithBays();
            var oneBay = new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, hull.Bays.Take(1).ToArray());
            var single = SetupOn(oneBay, Config()).Hub;
            Run(single, 150f);
            Assert.That(single.CountState(CivilianState.Docked), Is.EqualTo(100));
        }

        [Test]
        public void SlotSizes_KeepLargeShipsOutOfSmallSlots()
        {
            // Hab-style bays with only Small slots: Large and Medium civilians stay home.
            var hull = TestShapes.Hull();
            var smallOnly = new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, new[]
            {
                ShipTreeBayTests.Bay(BayClass.Civilian, new Vector3(0f, 0f, 125f), SizeClass.Small, SizeClass.Small),
                ShipTreeBayTests.Bay(BayClass.Civilian, new Vector3(0f, 0f, -125f), SizeClass.Small),
            });
            var (_, hub) = SetupOn(smallOnly, Config());
            Run(hub, 150f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (h.SizeOf(ship) != SizeClass.Small)
                    {
                        Assert.That(h.StateOf(ship), Is.EqualTo(CivilianState.Docked));
                    }
                }
            });

            Assert.That(Ships(hub, s => hub.SizeOf(s) == SizeClass.Small && hub.StateOf(s) != CivilianState.Docked), Is.Not.Empty);
        }

        [Test]
        public void AddCivilians_StopsAtTheCap_AndNewcomersStartDockedInside()
        {
            var (_, hub) = Setup(Config(start: 0, max: 15));
            Assert.That(hub.AddCivilians(10), Is.EqualTo(10));
            Assert.That(hub.AddCivilians(100), Is.EqualTo(5));
            Assert.That(hub.Count, Is.EqualTo(15));
            Assert.That(Enumerable.Range(0, 15).Select(hub.StateOf), Has.All.EqualTo(CivilianState.Docked));
            Assert.That(Ships(hub, hub.IsVisible), Is.Empty);

            var launched = new bool[15];
            Run(hub, 240f, h =>
            {
                for (var ship = 0; ship < 15; ship++)
                {
                    launched[ship] |= h.IsVisible(ship);
                }
            });

            Assert.That(launched, Has.All.True, "every newcomer launches from a bay on an outing");
        }

        [Test]
        public void VisibleShips_NeverJump()
        {
            var (_, hub) = Setup(Config(start: 300, fuelSeconds: 120f),
                (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Maintenance()));
            hub.AddCivilians(50);
            var wasVisible = new bool[hub.Capacity];
            // One tick at the top speed, with a little room for float error; the old queue snap was 60 m.
            var limit = 1.05f * new HubConfig().MaxSpeed / 30f;
            Run(hub, 400f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var visible = h.IsVisible(ship);
                    if (visible && wasVisible[ship])
                    {
                        var step = Vector3.Distance(h.PreviousPositions[ship], h.Positions[ship]);
                        Assert.That(step, Is.LessThanOrEqualTo(limit), $"ship {ship} jumped {step} m ({h.RoleOf(ship)}, {h.StateOf(ship)})");
                    }

                    wasVisible[ship] = visible;
                }
            });
        }

        [Test]
        public void States_AgreeWithTheRegistries_OverALongRun()
        {
            var (_, hub) = Setup(Config(start: 300, fuelSeconds: 90f),
                (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Maintenance()));
            Run(hub, 400f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var problem = Mismatch(h, ship);
                    if (problem != null)
                    {
                        Assert.Fail($"tick {h.Tick}, ship {ship} {h.RoleOf(ship)} {h.StateOf(ship)}: {problem}");
                    }
                }
            });
        }

        private static string Mismatch(Mothership.Sim.Hub h, int ship)
        {
            var state = h.StateOf(ship);
            if ((state == CivilianState.Berthed) != h.Facilities.IsBerthed(ship)) return "berth";
            if ((state == CivilianState.Queued) != h.Facilities.IsQueued(ship)) return "facility line";
            if ((state == CivilianState.WaitingLaunch) != h.Bays.IsWaitingToLaunch(ship)) return "launch queue";
            if ((state == CivilianState.Launching) != h.Bays.IsLaunching(ship)) return "launch slot";
            if ((state == CivilianState.LandingLine) != (h.Bays.LineIndex(ship) >= 0)) return "landing line";
            if ((state == CivilianState.Landing) != h.Bays.IsLanding(ship)) return "landing slot";
            var idle = state == CivilianState.Docked || state == CivilianState.Stranded;
            if (idle && (h.Bays.BayOf(ship) >= 0 || h.Facilities.FacilityOf(ship) >= 0)) return "idle but booked";
            if (h.RoleOf(ship) == CivilianRole.Jobless && h.Facilities.FacilityOf(ship) >= 0) return "jobless at a facility";
            return null;
        }

        [Test]
        public void JobShips_NeverFlyThroughTheHull()
        {
            var (_, hub) = Setup(Config(), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            Run(hub, 300f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    if (!h.IsVisible(ship))
                    {
                        continue;
                    }

                    var p = h.Positions[ship];
                    var inside = System.MathF.Abs(p.X) < 499f && System.MathF.Abs(p.Y) < 74f && System.MathF.Abs(p.Z) < 124f;
                    Assert.That(inside, Is.False, $"ship {ship} at {p} ({h.RoleOf(ship)}, {h.StateOf(ship)})");
                }
            });
        }

        [Test]
        public void RemovingABay_SendsItsShipsElsewhere()
        {
            var (tree, hub) = Setup(Config(start: 200), (Top, LaunchBay()));
            var launchBayNode = tree.Bays().Single(b => b.Def.Class == BayClass.MilitaryUtility).Node;
            bool UsingIt() => Ships(hub, s => hub.Bays.BayOf(s) >= 0 && hub.Bays.Get(hub.Bays.BayOf(s)).Node == launchBayNode).Any();
            for (var i = 0; i < 30 * 120 && !UsingIt(); i++)
            {
                hub.World.Step();
            }

            Assert.That(UsingIt(), Is.True, "civilians use the Launch Bay too");
            tree.Detach(launchBayNode);
            Run(hub, 120f, h =>
            {
                for (var ship = 0; ship < h.Count; ship++)
                {
                    var bay = h.Bays.BayOf(ship);
                    Assert.That(bay < 0 || h.Bays.Exists(bay), Is.True);
                }
            });

            Assert.That(hub.CountState(CivilianState.Docked), Is.GreaterThan(0));
        }

        [Test]
        public void SameSeedAndBuilds_GiveTheSameHub()
        {
            (Vector3[], CivilianState[], long) Once()
            {
                var (_, hub) = Setup(Config(fuelSeconds: 90f), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Maintenance()));
                Run(hub, 300f);
                return (hub.Positions.Take(hub.Count).ToArray(), Enumerable.Range(0, hub.Count).Select(hub.StateOf).ToArray(), hub.Resources);
            }

            var a = Once();
            var b = Once();
            Assert.That(b.Item1, Is.EqualTo(a.Item1));
            Assert.That(b.Item2, Is.EqualTo(a.Item2));
            Assert.That(b.Item3, Is.EqualTo(a.Item3));
        }

        [Test]
        public void TwoThousandCivilians_StepUnderFiveMilliseconds()
        {
            // The worst case: 1,900 newcomers join at once and crowd the launch and landing lines.
            var (_, hub) = Setup(Config(start: 100), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            hub.AddCivilians(1900);
            Run(hub, 120f); // warm-up: jobs assigned, ships arrive and line up

            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int steps = 300;
            Run(hub, steps / 30f);
            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"HUB_STEP_MS {milliseconds:F3} for {hub.Count} civilians, {hub.CountInside()} inside");
            Assert.That(milliseconds, Is.LessThan(5.0));
        }
    }
}
