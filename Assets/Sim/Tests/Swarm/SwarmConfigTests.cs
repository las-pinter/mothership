using System;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class SwarmConfigTests
    {
        [Test]
        public void DefaultConfig_IsValid()
        {
            Assert.DoesNotThrow(() => new SwarmConfig().Validate());
        }

        [TestCase("TickRate")]
        [TestCase("ShipCountNegative")]
        [TestCase("TripShareAboveOne")]
        [TestCase("TripShareNegative")]
        [TestCase("LaneInsideHull")]
        [TestCase("LaneRadiiSwapped")]
        [TestCase("LaneOutsideBand")]
        [TestCase("TripInsideHull")]
        [TestCase("TripRadiiSwapped")]
        [TestCase("SpeedZero")]
        [TestCase("SpeedsSwapped")]
        [TestCase("TooFewLaneSegments")]
        [TestCase("NoLanesForLaneShips")]
        public void InvalidConfig_IsRefusedBySwarm(string broken)
        {
            var config = new SwarmConfig();
            switch (broken)
            {
                case "TickRate": config.TickRate = 0; break;
                case "ShipCountNegative": config.ShipCount = -1; break;
                case "TripShareAboveOne": config.TripShare = 1.5f; break;
                case "TripShareNegative": config.TripShare = -0.1f; break;
                case "LaneInsideHull": config.LaneMinRadius = 500f; break;
                case "LaneRadiiSwapped": config.LaneMinRadius = 5000f; break;
                case "LaneOutsideBand": config.LaneMaxHeight = 600f; break;
                case "TripInsideHull": config.TripMinRadius = 500f; break;
                case "TripRadiiSwapped": config.TripMinRadius = 6000f; break;
                case "SpeedZero": config.MinSpeed = 0f; break;
                case "SpeedsSwapped": config.MinSpeed = 100f; break;
                case "TooFewLaneSegments": config.LaneSegments = 2; break;
                case "NoLanesForLaneShips": config.LaneCount = 0; break;
            }

            Assert.Throws<ArgumentException>(() => new Mothership.Sim.Swarm(config));
        }
    }
}
