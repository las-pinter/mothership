using System;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class LaneTrafficTests
    {
        private static SwarmConfig LanesOnly(int ships)
        {
            return new SwarmConfig { ShipCount = ships, TripShare = 0f };
        }

        [Test]
        public void LaneShips_NeverCloserThanTheMinimumGap()
        {
            var config = LanesOnly(2000);
            var swarm = new Mothership.Sim.Swarm(config);

            for (var i = 0; i < 1800; i++)
            {
                swarm.Step();
                Assert.That(swarm.MinLaneGap(), Is.GreaterThanOrEqualTo(config.MinGap - 0.01f), $"tick {swarm.Tick}");
            }
        }

        [Test]
        public void LaneOverCapacity_IsRefused()
        {
            var config = new SwarmConfig
            {
                ShipCount = 2000, TripShare = 0f, LaneCount = 1,
                LaneMinRadius = 1000f, LaneMaxRadius = 1000f, MinGap = 40f,
            };

            Assert.Throws<ArgumentException>(() => new Mothership.Sim.Swarm(config));
        }

        [Test]
        public void ShipAloneOnALane_FliesAtItsDesiredSpeed()
        {
            var config = LanesOnly(8);
            var swarm = new Mothership.Sim.Swarm(config);

            for (var i = 0; i < config.TickRate; i++)
            {
                swarm.Step();
            }

            for (var ship = 0; ship < swarm.Count; ship++)
            {
                Assert.That(swarm.Travelled[ship], Is.InRange(config.MinSpeed - 0.5f, config.MaxSpeed + 0.5f));
            }
        }
    }
}
