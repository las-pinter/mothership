using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Hub
{
    /// <summary>The mothership's outline and player flights around it.</summary>
    public class FootprintTests
    {
        private const float Speed = 100f;
        private const float Dt = 1f / 30f;

        /// <summary>A long thin ship along x: 2000 m by 200 m.</summary>
        private static readonly Vector2[] Long = { new Vector2(-1000f, -100f), new Vector2(1000f, -100f), new Vector2(1000f, 100f), new Vector2(-1000f, 100f) };

        private static List<Vector3> Fly(FlightPath path)
        {
            var points = new List<Vector3>();
            for (var i = 0; i < 100000 && !path.Done; i++)
            {
                points.Add(path.Advance(Dt));
            }

            Assert.That(path.Done, Is.True);
            return points;
        }

        [Test]
        public void TheOutline_IsTheConvexHullOfTheBoxesGrownByTheMargin()
        {
            var tree = new ShipTree(Parts.TestShapes.Hull());
            var outline = Footprint.Of(tree, 40f);
            Assert.That(outline.Length, Is.GreaterThanOrEqualTo(4));
            var extent = tree.Extent();
            Assert.That(outline.Max(p => p.Length()), Is.GreaterThan(extent), "grown by the margin");
            Assert.That(outline.Max(p => p.Length()), Is.LessThan((extent + 40f) * 1.5f));
            Assert.That(Footprint.Contains(outline, Vector2.Zero), Is.True);
        }

        [Test]
        public void ALineThatMissesTheShip_IsFlownStraight()
        {
            var path = FlightPath.Plan(new Vector3(-1500f, 0f, 300f), new Vector3(1500f, 0f, 300f), Long, Speed);
            Assert.That(path.Length, Is.EqualTo(3000f).Within(0.1f));
            Assert.That(Fly(path).TrueForAll(p => MathF.Abs(p.Z - 300f) < 0.01f), Is.True, "passes alongside the hull, no detour");
        }

        [Test]
        public void ALineThroughTheShip_SkirtsItsOutline_TheShortWay()
        {
            // Across the thin middle of the long ship: around its nearer short side is far; over the long side is short.
            var from = new Vector3(200f, 0f, -600f);
            var to = new Vector3(300f, 0f, 600f);
            var path = FlightPath.Plan(from, to, Long, Speed);
            var points = Fly(path);
            Assert.That(points.TrueForAll(p => !Footprint.Contains(Long, new Vector2(p.X, p.Z)) || OnEdge(p)), Is.True, "never through the hull");
            Assert.That(points[points.Count - 1], Is.EqualTo(to));
            // The shortest way goes round the corner (1000, ±100): 2 tangents and the 200 m end.
            var expected = Vector2.Distance(new Vector2(200f, -600f), new Vector2(1000f, -100f)) + 200f
                + Vector2.Distance(new Vector2(1000f, 100f), new Vector2(300f, 600f));
            Assert.That(path.Length, Is.EqualTo(expected).Within(0.5f));
            Assert.That(path.Length, Is.LessThan(2600f), "hugs the hull instead of a wide circle");
        }

        private static bool OnEdge(Vector3 p) => MathF.Abs(MathF.Abs(p.X) - 1000f) < 0.5f || MathF.Abs(MathF.Abs(p.Z) - 100f) < 0.5f;

        [Test]
        public void AnEndInsideTheOutline_IsLeftByTheNearestWayOut()
        {
            var from = new Vector3(0f, 0f, 90f); // 10 m from the long side
            var to = new Vector3(0f, 0f, 700f);
            var path = FlightPath.Plan(from, to, Long, Speed);
            Assert.That(path.Length, Is.EqualTo(610f).Within(1.5f), "straight out through the near side");
            Assert.That(Fly(path).Last(), Is.EqualTo(to));
        }

        [Test]
        public void AGoalInsideTheOutline_IsReachedFromItsOpenSide()
        {
            // A bay line spot near the +x end, open to +z (a pocket): the nearest edge is the end (+x), but the
            // ship must come in from +z.
            var from = new Vector3(0f, 0f, -600f);
            var to = new Vector3(950f, 0f, 20f);
            var path = FlightPath.Plan(from, to, Long, Speed, approach: Vector3.UnitZ);
            var points = Fly(path);
            var entry = points.FindIndex(p => Footprint.Contains(Long, new Vector2(p.X, p.Z)) && !OnEdge(p));
            Assert.That(entry, Is.GreaterThan(0));
            Assert.That(points[entry - 1].Z, Is.GreaterThan(99f), "enters across the +z side");
            for (var i = entry; i < points.Count; i++)
            {
                Assert.That(points[i].X, Is.EqualTo(950f).Within(0.01f), "straight in along the approach");
            }
        }

        [Test]
        public void SpeedStaysConstant_AndHeightChangesEvenly()
        {
            var path = FlightPath.Plan(new Vector3(0f, -40f, -800f), new Vector3(0f, 40f, 800f), Long, Speed);
            var points = Fly(path);
            Assert.That(points.Count, Is.EqualTo((int)MathF.Ceiling(path.Length / (Speed * Dt))).Within(1), "the whole way at full speed");
            for (var i = 1; i < points.Count; i++)
            {
                // A step that turns a corner cuts it, so straight-line steps are at most the speed.
                Assert.That(Vector3.Distance(points[i - 1], points[i]), Is.LessThanOrEqualTo(Speed * Dt + 0.01f), "step " + i);
                Assert.That(points[i].Y, Is.GreaterThanOrEqualTo(points[i - 1].Y - 1e-3f));
            }
        }
    }
}
