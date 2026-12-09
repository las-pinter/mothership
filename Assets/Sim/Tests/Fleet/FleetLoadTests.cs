using System.Linq;
using System.Numerics;
using NUnit.Framework;
using Mothership.Sim.Tests.Hub;
using static Mothership.Sim.Tests.Fleet.FleetTests;
using static Mothership.Sim.Tests.Hub.HubTestKit;

namespace Mothership.Sim.Tests.Fleet
{
    public class FleetLoadTests
    {
        [Test]
        public void AHundredPlayerShips_AndTwoThousandCivilians_StepUnderFiveMilliseconds()
        {
            // The milestone target: a full fleet on mixed missions next to the full civilian swarm.
            var (_, hub) = Setup(Config(start: 100), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            Populate(hub);

            var milliseconds = MeasureStep(hub);

            Assert.That(milliseconds, Is.LessThan(5.0));
        }

        [Test]
        public void TheFullLoad_WithSixDronesBuildingSites_StepsUnderFiveMilliseconds()
        {
            // M5: the same load while six construction drones work a chain of open sites.
            var (tree, hub) = SetupOn(WithDrones(ShipTreeBayTests.HullWithBays(), 6), Config(start: 100),
                (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            Populate(hub);
            var end = tree.Facilities().Single(f => f.Def.Type == FacilityType.DropOff).Node;
            for (var i = 0; i < 6; i++)
            {
                var site = Parts.TestShapes.Block("site" + i, SizeClass.Small, SizeClass.Small); // 10 work each, built one after another
                Assert.That(tree.Attach(end, 0, site, out end, asSite: true), Is.EqualTo(AttachResult.Ok), "site " + i);
            }

            var milliseconds = MeasureStep(hub);

            Assert.That(tree.SiteCount, Is.GreaterThan(0), "sites were still open while measured");
            Assert.That(Enumerable.Range(0, hub.World.Construction.Count).Count(d => hub.World.Construction.StateOf(d) != DroneState.Home),
                Is.GreaterThan(0));
            Assert.That(milliseconds, Is.LessThan(5.0));
        }

        [Test]
        public void AFullParade_WithShipsLeavingAndJoining_StepsUnderFiveMilliseconds()
        {
            // Parade study task 7: 100 ships in the parade next to 2,000 civilians, while front ships leave and rejoin
            // every third of a second, so their blocks close up and re-route each time.
            var (_, hub) = Setup(Config(start: 100), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            var world = hub.World;
            hub.AddCivilians(1900);
            for (var i = 0; i < 100; i++)
            {
                world.Fleet.Spawn(i % 2 == 0 ? Fighter(fuelSeconds: 1000f) : i % 4 == 1 ? Miner() : Tanker());
            }

            Run(world, 120f); // warm-up: everyone launched and in the parade
            Assert.That(Enumerable.Range(0, 100).Count(world.Fleet.InParade), Is.EqualTo(100));

            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int steps = 300;
            for (var step = 0; step < steps; step++)
            {
                if (step % 10 == 0)
                {
                    var front = Enumerable.Range(0, 100).Where(s => world.Fleet.ParadeIndexOf(s) == 0).ToArray();
                    world.Fleet.Order(OrderKind.Move, front, new Vector3(0f, 0f, -2500f)); // the front of every block leaves
                    world.Fleet.Order(OrderKind.Parade, Enumerable.Range(0, 100).Where(s => !world.Fleet.InParade(s)).Except(front).ToArray());
                }

                world.Step();
            }

            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"WORLD_STEP_MS {milliseconds:F3} for {hub.Count} civilians and a 100-ship parade with churn");
            Assert.That(milliseconds, Is.LessThan(5.0));
        }

        [Test]
        public void ABattle_OfAHundredShipsAside_NextToTwoThousandCivilians_StepsUnderFiveMilliseconds()
        {
            // M6: 100 armed player ships (aggressive) against 100 armed enemies near the hull, with 2,000 civilians
            // around. Both sides are too tough to die in the measured time, so the battle keeps its full size. Besides
            // the forward gun every ship has a turret on each side, so nearly every ship fires all the time: more shots
            // than real fighters make.
            var gun = new WeaponDef(10f, 2f, 600f, 800f);
            ShipClassDef Armed() => new ShipClassDef("fighter", "Fighter", ShipRole.Fighter, SizeClass.Small, 120f, 1000f,
                hp: 1e7f, hardpoints: new[]
                {
                    Hardpoint.Gun(new Vector3(6f, 0f, 0f), gun),
                    Hardpoint.Turret(new Pose(Vector3.Zero, Parts.TestShapes.Facing(Vector3.UnitZ)), gun),
                    Hardpoint.Turret(new Pose(Vector3.Zero, Parts.TestShapes.Facing(-Vector3.UnitZ)), gun),
                });

            var (_, hub) = Setup(Config(start: 100), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            var world = hub.World;
            hub.AddCivilians(1900);
            var fighters = Enumerable.Range(0, 100).Select(_ => world.Fleet.Spawn(Armed())).ToArray();
            world.Fleet.SetStance(fighters, Stance.Aggressive);
            Run(world, 60f); // warm-up: everyone launched
            for (var group = 0; group < 4; group++)
            {
                var angle = group * System.MathF.PI / 2f;
                world.Enemies.Spawn(Armed(), 25, new Vector3(1500f * System.MathF.Cos(angle), 0f, 1500f * System.MathF.Sin(angle)));
            }

            Run(world, 40f); // the two sides close in and engage
            var shots = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var slowest = 0.0;
            const int steps = 300;
            for (var step = 0; step < steps; step++)
            {
                var before = watch.Elapsed.TotalMilliseconds;
                world.Step();
                slowest = System.Math.Max(slowest, watch.Elapsed.TotalMilliseconds - before);
                shots += world.Shots.Count;
            }

            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"WORLD_STEP_MS {milliseconds:F3} (slowest {slowest:F3}) for {hub.Count} civilians, " +
                $"{world.Fleet.Count} player ships, {world.Enemies.Alive} enemies, {shots / steps} shots in flight on average");
            Assert.That(world.Enemies.Alive, Is.EqualTo(100));
            Assert.That(Enumerable.Range(0, 100).Count(world.Fleet.IsVisible), Is.EqualTo(100), "the whole fleet is out");
            Assert.That(shots / steps, Is.GreaterThan(100), "a heavy battle: many shots in flight");
            Assert.That(milliseconds, Is.LessThan(5.0));
        }

        [Test]
        public void TwoThousandCiviliansOnTheLanes_WithDoorsAndAHundredPlayerShips_StepUnderTwoMilliseconds_AndRebuildUnderTwenty()
        {
            // M6b: the full civilian swarm on the lane net, with door stops and lane gaps, next to the full fleet.
            var bays = ShipTreeBayTests.HullWithBays();
            var hull = new HullDef(bays.Id, bays.Name, bays.Faction, bays.ShipClass, bays.Slots, bays.Boxes, bays.Bays, doors: new[]
            {
                new DoorDef(new Pose(new Vector3(0f, 0f, 125f), Parts.TestShapes.Facing(Vector3.UnitZ))),
                new DoorDef(new Pose(new Vector3(0f, 0f, -125f), Parts.TestShapes.Facing(-Vector3.UnitZ))),
                new DoorDef(new Pose(new Vector3(0f, 75f, 0f), Parts.TestShapes.Facing(Vector3.UnitY))),
            });
            var (tree, hub) = SetupOn(hull, Config(start: 100), (Starboard, DropOff(20)), (Port, Dock(12)), (Top, LaunchBay()), (PortEnd, Depot()));
            Populate(hub);
            var onLanes = Enumerable.Range(0, hub.Count).Count(s => hub.StateOf(s) == CivilianState.Flying && hub.FlightOf(s).Lane >= 0);
            Assert.That(onLanes, Is.GreaterThan(100), "civilians on the lanes while measured");
            var inDoors = hub.CountState(CivilianState.InDoor);
            Assert.That(inDoors, Is.GreaterThan(0), "and stopping in doors");

            var milliseconds = MeasureStep(hub);

            var dropOff = tree.Facilities().Single(f => f.Def.Type == FacilityType.DropOff).Node;
            Assert.That(tree.Attach(dropOff, 0, Parts.TestShapes.Block("new-block", SizeClass.Small, SizeClass.Small), out var site, asSite: true),
                Is.EqualTo(AttachResult.Ok));
            hub.World.Step();
            tree.AddWork(site, 1e6f);
            var version = hub.World.LanesVersion;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            hub.World.Step(); // rebuilds the net and plans every flying civilian again
            var rebuild = watch.Elapsed.TotalMilliseconds;
            TestContext.Out.WriteLine($"LANE_REBUILD_STEP_MS {rebuild:F3} with {onLanes} civilians on lanes, {inDoors} in doors");

            Assert.That(hub.World.LanesVersion, Is.EqualTo(version + 1));
            Assert.That(milliseconds, Is.LessThan(2.0));
            Assert.That(rebuild, Is.LessThan(20.0));
        }

        private static HullDef WithDrones(HullDef hull, int drones) =>
            new HullDef(hull.Id, hull.Name, hull.Faction, hull.ShipClass, hull.Slots, hull.Boxes, hull.Bays, constructionDrones: drones);

        /// <summary>1,900 more civilians and 100 player ships on mixed missions, warmed up for two minutes.</summary>
        private static void Populate(Mothership.Sim.Hub hub)
        {
            var world = hub.World;
            hub.AddCivilians(1900);
            var fighters = Enumerable.Range(0, 50).Select(_ => world.Fleet.Spawn(Fighter(fuelSeconds: 1000f))).ToArray();
            var miners = Enumerable.Range(0, 30).Select(_ => world.Fleet.Spawn(Miner())).ToArray();
            var tankers = Enumerable.Range(0, 20).Select(_ => world.Fleet.Spawn(Tanker())).ToArray();
            Assert.That(world.Fleet.Count, Is.EqualTo(100));

            world.Fleet.Order(OrderKind.Guard, fighters.Take(20).ToArray());
            world.Fleet.Patrol(fighters.Skip(20).ToArray(), new[] { new Vector3(2000f, 0f, 2000f), new Vector3(-2000f, 0f, 2000f) });
            world.Fleet.Order(OrderKind.Mine, miners, world.Asteroids[0]);
            world.Fleet.OrderOnShip(tankers, fighters[20]);
            Run(world, 120f); // warm-up: everyone launched and busy
        }

        private static double MeasureStep(Mothership.Sim.Hub hub)
        {
            var world = hub.World;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int steps = 300;
            Run(world, steps / 30f);
            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"WORLD_STEP_MS {milliseconds:F3} for {hub.Count} civilians and {world.Fleet.Count} player ships, " +
                $"{Enumerable.Range(0, world.Fleet.Count).Count(world.Fleet.IsVisible)} outside");
            return milliseconds;
        }
    }
}
