using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class TripTests
    {
        private static SwarmConfig TripsOnly()
        {
            return new SwarmConfig { ShipCount = 200, TripShare = 1f };
        }

        [Test]
        public void TripShips_ArriveWithinTheirExpectedTime()
        {
            var config = TripsOnly();
            var swarm = new Mothership.Sim.Swarm(config);
            var arrivals = new int[swarm.Count];
            var previousElapsed = new float[swarm.Count];

            // The longest trip: half way round at the outer radius, full radius and height change, slowest speed.
            var arc = System.MathF.PI * config.TripMaxRadius;
            var dr = config.TripMaxRadius - config.TripMinRadius;
            var dh = 1.6f * config.HeightBand;
            var longestTrip = System.MathF.Sqrt(arc * arc + dr * dr + dh * dh) / config.MinSpeed;
            var ticks = (int)(1.1f * longestTrip * config.TickRate);

            for (var i = 0; i < ticks; i++)
            {
                swarm.Step();
                for (var ship = 0; ship < swarm.Count; ship++)
                {
                    var elapsed = swarm.TripElapsed(ship);
                    Assert.That(elapsed, Is.LessThanOrEqualTo(swarm.TripExpected(ship) + config.StepSeconds));
                    if (elapsed < previousElapsed[ship])
                    {
                        arrivals[ship]++;
                    }

                    previousElapsed[ship] = elapsed;
                }
            }

            Assert.That(arrivals, Has.All.GreaterThan(0), "every trip ship arrives within the longest possible trip time");
        }

        [Test]
        public void TripRoutes_NeverEnterTheHull()
        {
            var config = TripsOnly();
            var swarm = new Mothership.Sim.Swarm(config);

            for (var i = 0; i < 1800; i++)
            {
                swarm.Step();
                foreach (var p in swarm.Positions)
                {
                    Assert.That(new Vector2(p.X, p.Z).Length(), Is.GreaterThan(config.HullRadius));
                    Assert.That(System.Math.Abs(p.Y), Is.LessThanOrEqualTo(config.HeightBand));
                }
            }
        }
    }
}
