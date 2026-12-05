using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The mothership's outline on the plane: the convex hull (counter-clockwise, x/z) of all its part boxes, each
    /// grown by a margin. Player ships fly straight and skirt this outline, corner to corner, when it is in the way.
    /// </summary>
    public static class Footprint
    {
        /// <summary>The outline of the ship's boxes grown by <paramref name="margin"/> metres.</summary>
        public static Vector2[] Of(ShipTree tree, float margin)
        {
            var corners = new List<Vector2>();
            foreach (var node in tree.NodeIds)
            {
                foreach (var box in tree.WorldBoxes(node))
                {
                    var half = box.HalfExtents + new Vector3(margin);
                    for (var corner = 0; corner < 8; corner++)
                    {
                        var local = new Vector3(
                            (corner & 1) == 0 ? -half.X : half.X,
                            (corner & 2) == 0 ? -half.Y : half.Y,
                            (corner & 4) == 0 ? -half.Z : half.Z);
                        var p = box.Center + Vector3.Transform(local, box.Rotation);
                        corners.Add(new Vector2(p.X, p.Z));
                    }
                }
            }

            return ConvexHull(corners);
        }

        /// <summary>The convex hull, counter-clockwise, without collinear points (Andrew's monotone chain).</summary>
        public static Vector2[] ConvexHull(List<Vector2> points)
        {
            points.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            if (points.Count < 3)
            {
                return points.ToArray();
            }

            var hull = new Vector2[2 * points.Count];
            var k = 0;
            for (var i = 0; i < points.Count; i++)
            {
                while (k >= 2 && Cross(hull[k - 2], hull[k - 1], points[i]) <= 0f) k--;
                hull[k++] = points[i];
            }

            for (int i = points.Count - 2, lower = k + 1; i >= 0; i--)
            {
                while (k >= lower && Cross(hull[k - 2], hull[k - 1], points[i]) <= 0f) k--;
                hull[k++] = points[i];
            }

            var result = new Vector2[k - 1];
            Array.Copy(hull, result, k - 1);
            return result;
        }

        public static bool Contains(Vector2[] outline, Vector2 p)
        {
            if (outline.Length < 3)
            {
                return false;
            }

            for (var i = 0; i < outline.Length; i++)
            {
                if (Cross(outline[i], outline[(i + 1) % outline.Length], p) < 0f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>How much of the segment a-b runs inside the outline, in metres (0 when it only touches it).</summary>
        public static float LengthInside(Vector2[] outline, Vector2 a, Vector2 b)
        {
            if (outline.Length < 3)
            {
                return 0f;
            }

            var d = b - a;
            var tMin = 0f;
            var tMax = 1f;
            for (var i = 0; i < outline.Length; i++)
            {
                var p = outline[i];
                var q = outline[(i + 1) % outline.Length];
                var normal = new Vector2(q.Y - p.Y, p.X - q.X); // outward for a counter-clockwise outline
                var num = Vector2.Dot(normal, p - a);
                var den = Vector2.Dot(normal, d);
                if (MathF.Abs(den) < 1e-9f)
                {
                    if (num < 0f)
                    {
                        return 0f; // parallel and outside this edge
                    }

                    continue;
                }

                var t = num / den;
                if (den > 0f) tMax = MathF.Min(tMax, t);
                else tMin = MathF.Max(tMin, t);
                if (tMin >= tMax)
                {
                    return 0f;
                }
            }

            return (tMax - tMin) * d.Length();
        }

        /// <summary>Where a ray from a point inside the outline leaves it, 1 m further out. The direction is the
        /// given one, or straight out from the ship's centre.</summary>
        public static Vector2 Exit(Vector2[] outline, Vector2 p, Vector2? direction = null)
        {
            var d = direction ?? p;
            d = d.LengthSquared() > 1e-9f ? Vector2.Normalize(d) : Vector2.UnitX;
            const float far = 1e6f;
            var tMax = 1f;
            for (var i = 0; i < outline.Length; i++)
            {
                var q0 = outline[i];
                var q1 = outline[(i + 1) % outline.Length];
                var normal = new Vector2(q1.Y - q0.Y, q0.X - q1.X);
                var den = Vector2.Dot(normal, d * far);
                if (den > 0f)
                {
                    tMax = MathF.Min(tMax, Vector2.Dot(normal, q0 - p) / den);
                }
            }

            return p + d * (Math.Max(0f, tMax) * far + 1f);
        }

        /// <summary>The shortest way on the plane from a to b that does not cut through the outline: the corners
        /// to fly through, without a and b (empty when the straight line is clear). An end inside the outline is
        /// left or reached along <paramref name="approach"/> for b (a bay's outward direction), otherwise straight
        /// out from the ship's centre, so a ship never enters through the far side of a pocket.</summary>
        public static List<Vector2> WayAround(Vector2[] outline, Vector2 a, Vector2 b, Vector2? approach = null)
        {
            var way = new List<Vector2>();
            if (outline.Length < 3)
            {
                return way;
            }

            var start = Contains(outline, a) ? Exit(outline, a) : a;
            var end = Contains(outline, b) ? Exit(outline, b, approach) : b;
            if (start != a) way.Add(start);
            if (LengthInside(outline, start, end) > 1e-3f)
            {
                way.AddRange(Corners(outline, start, end));
            }

            if (end != b) way.Add(end);
            return way;
        }

        /// <summary>Dijkstra over start, end and the outline's corners; corners connect to their neighbours, the
        /// ends to every corner they can see.</summary>
        private static List<Vector2> Corners(Vector2[] outline, Vector2 start, Vector2 end)
        {
            var n = outline.Length;
            var count = n + 2; // corners, then start, then end
            Vector2 At(int i) => i < n ? outline[i] : i == n ? start : end;
            var distance = new float[count];
            var previous = new int[count];
            var done = new bool[count];
            for (var i = 0; i < count; i++)
            {
                distance[i] = float.PositiveInfinity;
                previous[i] = -1;
            }

            distance[n] = 0f;
            for (var round = 0; round < count; round++)
            {
                var current = -1;
                for (var i = 0; i < count; i++)
                {
                    if (!done[i] && (current < 0 || distance[i] < distance[current])) current = i;
                }

                if (current < 0 || float.IsInfinity(distance[current]) || current == n + 1)
                {
                    break;
                }

                done[current] = true;
                for (var next = 0; next < count; next++)
                {
                    if (done[next] || !Connected(current, next, n, outline, start, end))
                    {
                        continue;
                    }

                    var d = distance[current] + Vector2.Distance(At(current), At(next));
                    if (d < distance[next])
                    {
                        distance[next] = d;
                        previous[next] = current;
                    }
                }
            }

            var corners = new List<Vector2>();
            for (var i = previous[n + 1]; i >= 0 && i != n; i = previous[i])
            {
                corners.Add(outline[i]);
            }

            corners.Reverse();
            return corners;
        }

        private static bool Connected(int i, int j, int n, Vector2[] outline, Vector2 start, Vector2 end)
        {
            if (i < n && j < n)
            {
                return (i + 1) % n == j || (j + 1) % n == i; // along an edge
            }

            var a = i < n ? outline[i] : i == n ? start : end;
            var b = j < n ? outline[j] : j == n ? start : end;
            return LengthInside(outline, a, b) <= 1e-3f;
        }

        private static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    }
}
