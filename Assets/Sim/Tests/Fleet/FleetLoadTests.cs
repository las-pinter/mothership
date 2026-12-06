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
