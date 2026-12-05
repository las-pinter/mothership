using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>Player ship routes: straight unless the line cuts through the ship, then the shortest way around.</summary>
    public class DirectRouteTests
    {
        private const float Clearance = 500f;
        private const float Speed = 100f;
        private const float Dt = 1f / 30f;

        private static List<Vector3> Fly(Route route)
        {
            var points = new List<Vector3>();
            for (var i = 0; i < 100000 && !route.Done; i++)
            {
                points.Add(route.Advance(Dt));
            }

            Assert.That(route.Done, Is.True);
            return points;
        }

        private static float PlaneRadius(Vector3 p) => MathF.Sqrt(p.X * p.X + p.Z * p.Z);

        [Test]
        public void ALineThatMissesTheShip_IsFlownStraight()
        {
            var from = new Vector3(1500f, 0f, 0f);
            var to = new Vector3(1500f, 0f, 2000f);
            var route = Route.PlanDirect(from, to, Clearance, Speed);
            Assert.That(route.Length, Is.EqualTo(2000f).Within(0.5f));
            foreach (var p in Fly(route))
            {
                Assert.That(p.X, Is.EqualTo(1500f).Within(0.01f), "on the line");
            }
        }

        [Test]
        public void ALineThroughTheShip_GoesAroundTheShortWay_NeverInside()
        {
            var from = new Vector3(-1500f, 0f, 200f);
            var to = new Vector3(1500f, 0f, 300f);
            var route = Route.PlanDirect(from, to, Clearance, Speed);
            var points = Fly(route);
            Assert.That(points.TrueForAll(p => PlaneRadius(p) >= Clearance - 0.5f), Is.True, "never inside the clearance");
            Assert.That(points.Exists(p => p.Z > 0f) && !points.Exists(p => p.Z < -1f), Is.True, "around the side the line was on");

            var polar = Route.Plan(from, to, Clearance, Speed);
            Assert.That(route.Length, Is.LessThan(polar.Length), "shorter than the civilian sweep");
            Assert.That(route.Length, Is.LessThan(3000f * 1.2f), "close to the straight distance");
            Assert.That(points[points.Count - 1], Is.EqualTo(to));
        }

        [Test]
        public void SpeedStaysConstant_AlongLinesAndTheArc()
        {
            var route = Route.PlanDirect(new Vector3(-1500f, 0f, 0f), new Vector3(1500f, 0f, 10f), Clearance, Speed);
            var points = Fly(route);
            for (var i = 1; i < points.Count - 1; i++)
            {
                Assert.That(Vector3.Distance(points[i - 1], points[i]), Is.EqualTo(Speed * Dt).Within(0.05f), "step " + i);
            }
        }

        [Test]
        public void AnEndInsideTheClearance_IsLeftAndReachedRadially()
        {
            var from = new Vector3(100f, 0f, 0f);
            var to = new Vector3(0f, 0f, -150f);
            var route = Route.PlanDirect(from, to, Clearance, Speed);
            var points = Fly(route);
            Assert.That(points[points.Count - 1], Is.EqualTo(to));
            Assert.That(route.Length, Is.EqualTo(400f + 350f + Clearance * MathF.PI / 2f).Within(2f), "out, a quarter around, in");
        }

        [Test]
        public void HeightChangesSmoothly()
        {
            var route = Route.PlanDirect(new Vector3(-1500f, -40f, 0f), new Vector3(1500f, 40f, 0f), Clearance, Speed);
            var points = Fly(route);
            for (var i = 1; i < points.Count; i++)
            {
                Assert.That(points[i].Y, Is.GreaterThanOrEqualTo(points[i - 1].Y - 1e-3f));
            }
        }
    }
}
