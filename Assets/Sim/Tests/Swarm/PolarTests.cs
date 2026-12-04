using System;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Swarm
{
    public class PolarTests
    {
        [TestCase(0.1f, 6.2f, -0.18318531f)]
        [TestCase(6.2f, 0.1f, 0.18318531f)]
        [TestCase(0f, 3f, 3f)]
        [TestCase(-3f, 3f, -0.28318531f)]
        public void ShortestAngle_TakesTheShortWayRound(float from, float to, float expected)
        {
            Assert.That(Polar.ShortestAngle(from, to), Is.EqualTo(expected).Within(1e-4f));
        }

        [Test]
        public void WorldAndPolar_RoundTrip()
        {
            var world = new Vector3(-300f, 42f, 400f);
            var back = Polar.ToWorld(Polar.FromWorld(world));
            Assert.That(Vector3.Distance(world, back), Is.LessThan(1e-3f));
        }

        [Test]
        public void Lerp_SweepsAroundInsteadOfThrough()
        {
            // From +X to -X at radius 1000: half way is on the circle, not at the centre.
            var from = Polar.FromWorld(new Vector3(1000f, 0f, 0f));
            var to = Polar.FromWorld(new Vector3(-1000f, 0f, 1f));
            var mid = Polar.Lerp(from, to, 0.5f);
            Assert.That(new Vector2(mid.X, mid.Z).Length(), Is.EqualTo(1000f).Within(0.5f));
        }

        [Test]
        public void PathLength_IsTheArcForAPureTurn()
        {
            var from = new Vector3(0f, 1000f, 0f);
            var to = new Vector3(MathF.PI / 2f, 1000f, 0f);
            Assert.That(Polar.PathLength(from, to), Is.EqualTo(MathF.PI * 500f).Within(0.1f));
        }
    }
}
