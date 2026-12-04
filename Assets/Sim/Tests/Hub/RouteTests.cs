using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    public class RouteTests
    {
        private const float Dt = 1f / 30f;

        [Test]
        public void SpeedStaysConstant_FromFarOutDownToTheClearance()
        {
            // A newcomer's flight: from 6 km on one side to a bay inside the clearance on the other.
            const float speed = 60f;
            var route = Route.Plan(new Vector3(6000f, 100f, 0f), new Vector3(-500f, 0f, 60f), 650f, speed);
            var previous = new Vector3(6000f, 100f, 0f);
            var ticks = 0;
            while (!route.Done)
            {
                var position = route.Advance(Dt);
                var step = Vector3.Distance(previous, position);
                if (!route.Done)
                {
                    Assert.That(step, Is.EqualTo(speed * Dt).Within(0.03f * speed * Dt), $"tick {ticks}");
                }

                previous = position;
                ticks++;
            }

            Assert.That(previous, Is.EqualTo(new Vector3(-500f, 0f, 60f)));
            Assert.That(ticks * Dt, Is.EqualTo(route.Length / speed).Within(0.005f * route.Length / speed), "Length matches the time flown");
        }
    }
}
