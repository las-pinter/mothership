using System;
using System.Numerics;
using NUnit.Framework;

namespace Mothership.Sim.Tests.Parts
{
    public class OrientedBoxTests
    {
        private static readonly Vector3 Half = new Vector3(0.5f, 0.5f, 0.5f);
        private static readonly Quaternion Turn45 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f);

        private static OrientedBox Cube(float x, Quaternion rotation)
        {
            return new OrientedBox(new Vector3(x, 0f, 0f), Half, rotation);
        }

        [Test]
        public void Separated_DoNotOverlap()
        {
            Assert.That(OrientedBox.Overlap(Cube(0f, Quaternion.Identity), Cube(2f, Quaternion.Identity)), Is.False);
        }

        [Test]
        public void Touching_DoNotOverlap()
        {
            Assert.That(OrientedBox.Overlap(Cube(0f, Quaternion.Identity), Cube(1f, Quaternion.Identity)), Is.False);
        }

        [Test]
        public void Intersecting_Overlap()
        {
            Assert.That(OrientedBox.Overlap(Cube(0f, Quaternion.Identity), Cube(0.9f, Quaternion.Identity)), Is.True);
        }

        [Test]
        public void Contained_Overlap()
        {
            var small = new OrientedBox(Vector3.Zero, Half * 0.2f, Turn45);
            Assert.That(OrientedBox.Overlap(Cube(0f, Quaternion.Identity), small), Is.True);
        }

        [Test]
        public void RotatedNearMiss_DoesNotOverlap()
        {
            // The turned cube reaches 0.707 towards the other: 1.25 - 0.707 = 0.543 > 0.5.
            Assert.That(OrientedBox.Overlap(Cube(0f, Quaternion.Identity), Cube(1.25f, Turn45)), Is.False);
        }

        [Test]
        public void RotatedHit_Overlaps()
        {
            // 1.15 - 0.707 = 0.443 < 0.5.
            Assert.That(OrientedBox.Overlap(Cube(0f, Quaternion.Identity), Cube(1.15f, Turn45)), Is.True);
        }

        // Two ridges crossing like an X: A is turned 45 degrees about Z (top ridge along Z at y = 0.707),
        // B is turned 45 degrees about X (bottom ridge along X at height - 0.707). At height 1.5 only the
        // edge-edge axis (Y) separates them; every face axis still overlaps.
        [TestCase(1.5f, false)]
        [TestCase(1.3f, true)]
        public void CrossedRidges_UseTheEdgeEdgeAxis(float height, bool expected)
        {
            var a = new OrientedBox(Vector3.Zero, Half, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4f));
            var b = new OrientedBox(new Vector3(0f, height, 0f), Half, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 4f));
            Assert.That(OrientedBox.Overlap(a, b), Is.EqualTo(expected));
        }

        [Test]
        public void Transformed_MovesWithThePose()
        {
            var box = new BoxDef(new Vector3(0f, 0f, 1f), Half, Quaternion.Identity);
            var pose = new Pose(new Vector3(10f, 0f, 0f), TestShapes.Facing(Vector3.UnitX));
            var world = OrientedBox.From(box, pose);
            Assert.That(Vector3.Distance(world.Center, new Vector3(11f, 0f, 0f)), Is.LessThan(1e-4f));
        }
    }
}
