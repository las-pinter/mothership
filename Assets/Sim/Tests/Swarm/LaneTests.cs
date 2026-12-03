using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class LaneTests
    {
        private static Lane Square()
        {
            // A 100 x 100 square loop: length 400.
            return new Lane(new[]
            {
                new Vector3(0, 0, 0),
                new Vector3(100, 0, 0),
                new Vector3(100, 0, 100),
                new Vector3(0, 0, 100),
            });
        }

        [Test]
        public void Length_IsTheClosedLoopPerimeter()
        {
            Assert.That(Square().Length, Is.EqualTo(400f).Within(1e-3f));
        }

        [Test]
        public void PositionAt_InterpolatesAlongSegments()
        {
            var lane = Square();

            Assert.That(lane.PositionAt(50f), Is.EqualTo(new Vector3(50, 0, 0)));
            Assert.That(lane.PositionAt(150f), Is.EqualTo(new Vector3(100, 0, 50)));
            Assert.That(lane.PositionAt(350f), Is.EqualTo(new Vector3(0, 0, 50)));
        }

        [Test]
        public void PositionAt_WrapsAroundTheLoop()
        {
            var lane = Square();

            Assert.That(lane.PositionAt(0f), Is.EqualTo(lane.PositionAt(400f)));
            Assert.That(lane.PositionAt(450f), Is.EqualTo(lane.PositionAt(50f)));
            Assert.That(lane.PositionAt(-50f), Is.EqualTo(lane.PositionAt(350f)));
        }

        [Test]
        public void TooFewPoints_IsRefused()
        {
            Assert.Throws<System.ArgumentException>(() => new Lane(new[] { Vector3.Zero, Vector3.One }));
        }

        [Test]
        public void GeneratedLanes_StayInTheSlabAndOutsideTheHull()
        {
            var config = new SwarmConfig();
            var lanes = LaneGenerator.Generate(config, new SimRandom(config.Seed));

            Assert.That(lanes.Count, Is.EqualTo(config.LaneCount));
            foreach (var lane in lanes)
            {
                for (var d = 0f; d < lane.Length; d += 25f)
                {
                    var p = lane.PositionAt(d);
                    Assert.That(System.Math.Abs(p.Y), Is.LessThanOrEqualTo(config.HeightBand));
                    var radius = new Vector2(p.X, p.Z).Length();
                    Assert.That(radius, Is.GreaterThan(config.HullRadius));
                }
            }
        }
    }
}
