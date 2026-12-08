using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Segment tests against spheres and boxes, as fractions along the segment (infinity for a miss).</summary>
    internal static class HitGeometry
    {
        /// <summary>Where the segment from a to b first touches the sphere: 0 when it starts inside.</summary>
        public static float SegmentSphere(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            var d = b - a;
            var f = a - center;
            var c = Vector3.Dot(f, f) - radius * radius;
            if (c <= 0f)
            {
                return 0f; // starts inside
            }

            var dd = Vector3.Dot(d, d);
            var bb = Vector3.Dot(f, d);
            if (dd < 1e-12f || bb >= 0f)
            {
                return float.PositiveInfinity; // moving away
            }

            var disc = bb * bb - dd * c;
            if (disc < 0f)
            {
                return float.PositiveInfinity;
            }

            var t = (-bb - MathF.Sqrt(disc)) / dd;
            return t <= 1f ? t : float.PositiveInfinity;
        }

        /// <summary>Slab test of a segment from a to b against a box centred at the origin: 0 when it starts inside.</summary>
        public static float SegmentBox(Vector3 a, Vector3 b, Vector3 half)
        {
            var d = b - a;
            float enter = 0f, exit = 1f;
            for (var axis = 0; axis < 3; axis++)
            {
                var start = axis == 0 ? a.X : axis == 1 ? a.Y : a.Z;
                var delta = axis == 0 ? d.X : axis == 1 ? d.Y : d.Z;
                var h = axis == 0 ? half.X : axis == 1 ? half.Y : half.Z;
                if (MathF.Abs(delta) < 1e-9f)
                {
                    if (start < -h || start > h)
                    {
                        return float.PositiveInfinity;
                    }

                    continue;
                }

                var t1 = (-h - start) / delta;
                var t2 = (h - start) / delta;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                }

                enter = Math.Max(enter, t1);
                exit = Math.Min(exit, t2);
                if (enter > exit)
                {
                    return float.PositiveInfinity;
                }
            }

            return enter;
        }

        public static bool Inside(Vector3 p, Vector3 half) =>
            MathF.Abs(p.X) <= half.X && MathF.Abs(p.Y) <= half.Y && MathF.Abs(p.Z) <= half.Z;
    }

    /// <summary>The mothership's part boxes, taken again when the tree changes, with a bounding sphere for quick rejects.</summary>
    internal sealed class HullShape
    {
        private OrientedBox[] _boxes = Array.Empty<OrientedBox>();
        private int[] _nodes = Array.Empty<int>();
        private Vector3 _centre;
        private float _radius;

        public void Take(ShipTree tree)
        {
            var boxes = new List<OrientedBox>();
            var nodes = new List<int>();
            foreach (var node in tree.NodeIds)
            {
                foreach (var box in tree.WorldBoxes(node))
                {
                    boxes.Add(box);
                    nodes.Add(node);
                }
            }

            _boxes = boxes.ToArray();
            _nodes = nodes.ToArray();
            var min = new Vector3(float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity);
            foreach (var box in _boxes)
            {
                var reach = new Vector3(box.HalfExtents.Length());
                min = Vector3.Min(min, box.Center - reach);
                max = Vector3.Max(max, box.Center + reach);
            }

            _centre = _boxes.Length > 0 ? 0.5f * (min + max) : Vector3.Zero;
            _radius = _boxes.Length > 0 ? 0.5f * Vector3.Distance(min, max) : 0f;
        }

        /// <summary>Where the segment first enters a box (0 when it starts inside one), or infinity. With
        /// <paramref name="skipStartInside"/>, boxes that contain the start are ignored; the boxes of the part at
        /// <paramref name="skipNode"/> are always ignored (a turret's own base and barrel); -1 names no part.</summary>
        public float FirstHit(Vector3 from, Vector3 to, bool skipStartInside, int skipNode = -1)
        {
            if (_boxes.Length == 0)
            {
                return float.PositiveInfinity;
            }

            var reach = _radius + Vector3.Distance(from, to);
            if (Vector3.DistanceSquared(from, _centre) > reach * reach)
            {
                return float.PositiveInfinity; // far from the whole hull
            }

            var best = float.PositiveInfinity;
            for (var i = 0; i < _boxes.Length; i++)
            {
                if (_nodes[i] == skipNode)
                {
                    continue;
                }

                var box = _boxes[i];
                var inverse = Quaternion.Conjugate(box.Rotation);
                var a = Vector3.Transform(from - box.Center, inverse);
                if (skipStartInside && HitGeometry.Inside(a, box.HalfExtents))
                {
                    continue;
                }

                var b = Vector3.Transform(to - box.Center, inverse);
                best = Math.Min(best, HitGeometry.SegmentBox(a, b, box.HalfExtents));
            }

            return best;
        }

        /// <summary>The point of the hull nearest to <paramref name="p"/>.</summary>
        public Vector3 Closest(Vector3 p)
        {
            var best = _centre;
            var bestDistance = float.PositiveInfinity;
            foreach (var box in _boxes)
            {
                var inverse = Quaternion.Conjugate(box.Rotation);
                var local = Vector3.Clamp(Vector3.Transform(p - box.Center, inverse), -box.HalfExtents, box.HalfExtents);
                var world = box.Center + Vector3.Transform(local, box.Rotation);
                var d = Vector3.DistanceSquared(p, world);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = world;
                }
            }

            return best;
        }
    }
}
