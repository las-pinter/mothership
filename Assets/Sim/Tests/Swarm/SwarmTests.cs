using System.Diagnostics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class SwarmTests
    {
        [Test]
        public void Swarm_SplitsLaneAndTripShipsByShare()
        {
            var swarm = new Mothership.Sim.Swarm(new SwarmConfig());

            Assert.That(swarm.Count, Is.EqualTo(2000));
            Assert.That(swarm.TripShipCount, Is.EqualTo(400));
            Assert.That(swarm.LaneShipCount, Is.EqualTo(1600));
        }

        [Test]
        public void Swarm_2000Ships_NoShipStuck()
        {
            var config = new SwarmConfig();
            var swarm = new Mothership.Sim.Swarm(config);
            const int ticks = 1800;          // 60 s
            const int window = 300;          // last 10 s
            var travelledBeforeWindow = new float[swarm.Count];

            for (var i = 0; i < ticks; i++)
            {
                if (i == ticks - window)
                {
                    System.Array.Copy(swarm.Travelled, travelledBeforeWindow, swarm.Count);
                }

                swarm.Step();
                for (var ship = 0; ship < swarm.Count; ship++)
                {
                    var p = swarm.Positions[ship];
                    Assert.That(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z), $"ship {ship} position");
                    if (swarm.IsTripShip(ship))
                    {
                        Assert.That(swarm.TripElapsed(ship), Is.LessThanOrEqualTo(2f * swarm.TripExpected(ship)), $"trip ship {ship} stuck");
                    }
                }
            }

            var windowSeconds = window * config.StepSeconds;
            for (var ship = 0; ship < swarm.Count; ship++)
            {
                if (!swarm.IsTripShip(ship))
                {
                    var progress = swarm.Travelled[ship] - travelledBeforeWindow[ship];
                    Assert.That(progress, Is.GreaterThanOrEqualTo(0.5f * config.MinSpeed * windowSeconds), $"lane ship {ship} stuck");
                }
            }
        }

        [Test]
        public void Swarm_Deterministic()
        {
            var a = new Mothership.Sim.Swarm(new SwarmConfig { Seed = 7 });
            var b = new Mothership.Sim.Swarm(new SwarmConfig { Seed = 7 });
            var other = new Mothership.Sim.Swarm(new SwarmConfig { Seed = 8 });

            for (var i = 0; i < 900; i++)
            {
                a.Step();
                b.Step();
                other.Step();
            }

            Assert.That(b.Positions, Is.EqualTo(a.Positions), "same seed, same state");
            Assert.That(other.Positions, Is.Not.EqualTo(a.Positions), "another seed differs");
        }

        [Test]
        public void Swarm_StepTime_IsMeasured()
        {
            var swarm = new Mothership.Sim.Swarm(new SwarmConfig());
            for (var i = 0; i < 30; i++)
            {
                swarm.Step(); // warm-up
            }

            var watch = Stopwatch.StartNew();
            const int steps = 300;
            for (var i = 0; i < steps; i++)
            {
                swarm.Step();
            }

            var milliseconds = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"SWARM_STEP_MS {milliseconds:F3} for {swarm.Count} ships");
            Assert.That(milliseconds, Is.LessThan(5.0), "the study budget: a step for 2,000 ships under 5 ms");
        }
    }
}
