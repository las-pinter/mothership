using System.Collections.Generic;
using System.Linq;
using Mothership.Game.Builder;
using NUnit.Framework;
using UnityEngine;

namespace Mothership.Game.Tests
{
    public class BoxCarverTests
    {
        private static float Volume(IEnumerable<Bounds> pieces) => pieces.Sum(p => p.size.x * p.size.y * p.size.z);

        private static bool Inside(IEnumerable<Bounds> pieces, Vector3 point) =>
            pieces.Any(p => p.min.x < point.x && point.x < p.max.x && p.min.y < point.y && point.y < p.max.y && p.min.z < point.z && point.z < p.max.z);

        [Test]
        public void WithoutHoles_TheBoxStaysWhole()
        {
            var box = new Bounds(Vector3.zero, new Vector3(10f, 4f, 6f));
            var pieces = BoxCarver.Carve(box, new Bounds[0]);
            Assert.That(pieces, Is.EqualTo(new[] { box }));
        }

        [Test]
        public void AHoleInOneFace_LeavesATunnel_AndKeepsTheRest()
        {
            var box = new Bounds(Vector3.zero, new Vector3(100f, 40f, 60f));
            var hole = new Bounds(new Vector3(0f, 0f, 20f), new Vector3(20f, 10f, 20f)); // from the +Z face 20 m in
            var pieces = BoxCarver.Carve(box, new[] { hole });

            Assert.That(Volume(pieces), Is.EqualTo(100f * 40f * 60f - 20f * 10f * 20f).Within(0.01f));
            Assert.That(Inside(pieces, new Vector3(0f, 0f, 25f)), Is.False, "the tunnel is open");
            Assert.That(Inside(pieces, new Vector3(0f, 0f, 5f)), Is.True, "behind the tunnel's end");
            Assert.That(Inside(pieces, new Vector3(15f, 0f, 25f)), Is.True, "beside the tunnel");
            Assert.That(Inside(pieces, new Vector3(0f, 8f, 25f)), Is.True, "above the tunnel");
            Assert.That(pieces.Count, Is.LessThanOrEqualTo(6));
        }

        [Test]
        public void TwoHoles_InOppositeFaces_AreBothCut_WithoutOverlappingPieces()
        {
            var box = new Bounds(Vector3.zero, new Vector3(100f, 40f, 60f));
            var holes = new[]
            {
                new Bounds(new Vector3(44f, 0f, 10f), new Vector3(12f, 10f, 10f)), // x 38..50, in from the +X face
                new Bounds(new Vector3(-44f, 0f, -10f), new Vector3(12f, 10f, 10f)),
            };
            var pieces = BoxCarver.Carve(box, holes);
            Assert.That(Volume(pieces), Is.EqualTo(100f * 40f * 60f - 2f * 12f * 10f * 10f).Within(0.01f), "no piece counted twice");
            Assert.That(Inside(pieces, new Vector3(47f, 0f, 10f)), Is.False);
            Assert.That(Inside(pieces, new Vector3(-47f, 0f, -10f)), Is.False);
        }

        [Test]
        public void AHoleThatMissesTheBox_ChangesNothing()
        {
            var box = new Bounds(Vector3.zero, new Vector3(10f, 10f, 10f));
            var pieces = BoxCarver.Carve(box, new[] { new Bounds(new Vector3(50f, 0f, 0f), Vector3.one * 5f) });
            Assert.That(pieces, Is.EqualTo(new[] { box }));
        }
    }
}
