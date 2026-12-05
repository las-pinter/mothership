using System.Linq;
using System.Numerics;
using NUnit.Framework;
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

            var watch = System.Diagnostics.Stopwatch.StartNew();
            const int steps = 300;
            Run(world, steps / 30f);
            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"WORLD_STEP_MS {milliseconds:F3} for {hub.Count} civilians and {world.Fleet.Count} player ships, " +
                $"{Enumerable.Range(0, world.Fleet.Count).Count(world.Fleet.IsVisible)} outside");
            Assert.That(milliseconds, Is.LessThan(5.0));
        }
    }
}
