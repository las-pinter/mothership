using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>One lane of the civilian net (M6b): a straight one-way segment. Ring lanes run along an edge of a
    /// ring; vertical lanes run up or down at a corner between two rings.</summary>
    public readonly struct TrafficLane
    {
        public TrafficLane(int key, bool vertical, int ring, int edge, bool forward, Vector3 from, Vector3 to)
        {
            Key = key;
            Vertical = vertical;
            Ring = ring;
            Edge = edge;
            Forward = forward;
            From = from;
            To = to;
        }

        public int Key { get; }
        public bool Vertical { get; }

        /// <summary>The ring (0 top, 1 middle, 2 bottom), or for a vertical lane the gap below ring <c>Ring</c>.</summary>
        public int Ring { get; }

        /// <summary>The edge (from corner <c>Edge</c> to the next), or for a vertical lane its corner.</summary>
        public int Edge { get; }

        /// <summary>Counter-clockwise seen from above (x/z), or up for a vertical lane.</summary>
        public bool Forward { get; }

        public Vector3 From { get; }
        public Vector3 To { get; }
    }

    /// <summary>A point of a planned path, with the lane of the leg that ends here, or -1 for a leg off the net
    /// (joining, leaving, or changing lanes at a corner).</summary>
    public readonly struct LaneWaypoint
    {
        public LaneWaypoint(Vector3 position, int lane)
        {
            Position = position;
            Lane = lane;
        }

        public Vector3 Position { get; }
        public int Lane { get; }
    }

    /// <summary>
    /// The civilian lane net (M6b): three rings around the hull's convex outline on the plane, at the height of the
    /// hull's top, middle and bottom, joined by vertical lanes at every corner. Each edge carries one lane each way;
    /// a ship keeps right, so counter-clockwise traffic flies the outer lane and clockwise traffic the inner one.
    /// The inner lane stays <c>distance</c> metres from the outline, the outer one <c>spacing</c> further out.
    /// Only finished parts count.
    /// </summary>
    public sealed class LaneNet
    {
        private const int RingCount = 3;

        private readonly Vector2[] _centre;
        private readonly Vector2[] _outer;
        private readonly Vector2[] _inner;
        private readonly Vector2[] _tangent;
        private readonly float[] _arc; // centre ring length up to each corner
        private readonly float _perimeter;
        private readonly float _spacing;
        private readonly TrafficLane[] _lanes;

        private LaneNet(Vector2[] outline, float minY, float maxY, float distance, float spacing)
        {
            if (outline.Length < 3)
            {
                throw new ArgumentException("A lane net needs a hull outline with at least three corners.", nameof(outline));
            }

            Corners = outline.Length;
            _spacing = spacing;
            Heights = new[] { maxY, 0.5f * (minY + maxY), minY };
            _centre = Offset(outline, distance + 0.5f * spacing);
            _outer = Offset(outline, distance + spacing);
            _inner = Offset(outline, distance);
            _tangent = new Vector2[Corners];
            _arc = new float[Corners + 1];
            for (var c = 0; c < Corners; c++)
            {
                var into = Vector2.Normalize(_centre[c] - _centre[Prev(c)]);
                var outOf = Vector2.Normalize(_centre[Next(c)] - _centre[c]);
                _tangent[c] = Vector2.Normalize(into + outOf);
                _arc[c + 1] = _arc[c] + Vector2.Distance(_centre[c], _centre[Next(c)]);
            }

            _perimeter = _arc[Corners];
            _lanes = new TrafficLane[(2 * RingCount + 2 * (RingCount - 1)) * Corners];
            for (var ring = 0; ring < RingCount; ring++)
            {
                for (var edge = 0; edge < Corners; edge++)
                {
                    var key = RingKey(ring, edge, true);
                    _lanes[key] = new TrafficLane(key, false, ring, edge, true, At(_outer[edge], ring), At(_outer[Next(edge)], ring));
                    key = RingKey(ring, edge, false);
                    _lanes[key] = new TrafficLane(key, false, ring, edge, false, At(_inner[Next(edge)], ring), At(_inner[edge], ring));
                }
            }

            for (var gap = 0; gap < RingCount - 1; gap++)
            {
                for (var corner = 0; corner < Corners; corner++)
                {
                    var key = VerticalKey(gap, corner, true);
                    var up = UpLane(corner);
                    _lanes[key] = new TrafficLane(key, true, gap, corner, true, new Vector3(up.X, Heights[gap + 1], up.Y),
                        new Vector3(up.X, Heights[gap], up.Y));
                    key = VerticalKey(gap, corner, false);
                    var down = DownLane(corner);
                    _lanes[key] = new TrafficLane(key, true, gap, corner, false, new Vector3(down.X, Heights[gap], down.Y),
                        new Vector3(down.X, Heights[gap + 1], down.Y));
                }
            }
        }

        /// <summary>Corners of each ring.</summary>
        public int Corners { get; }

        /// <summary>Ring heights: top, middle, bottom.</summary>
        public float[] Heights { get; }

        /// <summary>Every lane, indexed by its key.</summary>
        public IReadOnlyList<TrafficLane> Lanes => _lanes;

        public TrafficLane Lane(int key) => _lanes[key];

        /// <summary>The side a ship on this lane keeps to: for a ring lane its right, for a vertical lane the ring's
        /// counter-clockwise direction going up and the other way going down.</summary>
        public Vector3 Right(TrafficLane lane)
        {
            if (!lane.Vertical)
            {
                return Vector3.Cross(Vector3.UnitY, Vector3.Normalize(lane.To - lane.From));
            }

            var t = _tangent[lane.Edge];
            return lane.Forward ? new Vector3(t.X, 0f, t.Y) : new Vector3(-t.X, 0f, -t.Y);
        }

        /// <summary>The net of the finished hull and parts.</summary>
        public static LaneNet Build(ShipTree tree, float distance, float spacing)
        {
            var points = new List<Vector2>();
            var minY = float.MaxValue;
            var maxY = float.MinValue;
            foreach (var node in tree.NodeIds)
            {
                if (!tree.IsBuilt(node))
                {
                    continue;
                }

                foreach (var box in tree.WorldBoxes(node))
                {
                    for (var corner = 0; corner < 8; corner++)
                    {
                        var local = new Vector3(
                            (corner & 1) == 0 ? -box.HalfExtents.X : box.HalfExtents.X,
                            (corner & 2) == 0 ? -box.HalfExtents.Y : box.HalfExtents.Y,
                            (corner & 4) == 0 ? -box.HalfExtents.Z : box.HalfExtents.Z);
                        var p = box.Center + Vector3.Transform(local, box.Rotation);
                        points.Add(new Vector2(p.X, p.Z));
                        minY = Math.Min(minY, p.Y);
                        maxY = Math.Max(maxY, p.Y);
                    }
                }
            }

            return new LaneNet(Footprint.ConvexHull(points), minY, maxY, distance, spacing);
        }

        /// <summary>True when the other net has the same rings, so ships need no new paths.</summary>
        public bool SameAs(LaneNet other)
        {
            if (other == null || other.Corners != Corners || other._spacing != _spacing)
            {
                return false;
            }

            for (var i = 0; i < RingCount; i++)
            {
                if (Math.Abs(other.Heights[i] - Heights[i]) > 1e-3f)
                {
                    return false;
                }
            }

            for (var c = 0; c < Corners; c++)
            {
                if (Vector2.DistanceSquared(other._centre[c], _centre[c]) > 1e-6f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Plans a flight from one point to another into <paramref name="path"/>: straight to the nearest point of the
        /// ring nearest the start's height, round the shorter way, at the first corner over to a random ring, at the
        /// last corner over to the ring nearest the end's height, then off the net straight to the end. A trip past
        /// one corner or none uses no random ring.
        /// </summary>
        public void Plan(Vector3 from, Vector3 to, SimRandom random, List<LaneWaypoint> path)
        {
            path.Clear();
            var travel = Math.Min(RingCount - 1, (int)(random.NextFloat() * RingCount));
            var ring = NearestRing(from.Y);
            var exitRing = NearestRing(to.Y);
            var start = Project(_centre, new Vector2(from.X, from.Z), out var startEdge);
            var end = Project(_centre, new Vector2(to.X, to.Z), out var endEdge);
            var ahead = Mod(end - start, _perimeter);
            var forward = ahead <= 0.5f * _perimeter;
            var lanes = forward ? _outer : _inner;

            path.Add(new LaneWaypoint(from, -1));
            path.Add(new LaneWaypoint(At(Closest(lanes, startEdge, new Vector2(from.X, from.Z)), ring), -1));

            // The corners passed on the way: forward the end corners of the edges, backward their start corners.
            var corners = forward ? Mod(endEdge - startEdge, Corners) : Mod(startEdge - endEdge, Corners);
            var corner = forward ? Next(startEdge) : startEdge;
            for (var k = 0; k < corners; k++)
            {
                var arriving = forward ? Prev(corner) : corner;
                path.Add(new LaneWaypoint(At(lanes[corner], ring), RingKey(ring, arriving, forward)));
                var target = k == corners - 1 ? exitRing : k == 0 ? travel : ring;
                if (target != ring)
                {
                    Climb(corner, ring, target, path);
                    ring = target;
                    path.Add(new LaneWaypoint(At(lanes[corner], ring), -1));
                }

                corner = forward ? Next(corner) : Prev(corner);
            }

            var leave = Closest(lanes, endEdge, new Vector2(to.X, to.Z));
            path.Add(new LaneWaypoint(At(leave, ring), RingKey(ring, endEdge, forward)));
            if (ring != exitRing)
            {
                // No corner on the way (start and end beside one edge): straight up or down at the leave point,
                // still the lane's distance from the hull.
                path.Add(new LaneWaypoint(At(leave, exitRing), -1));
            }

            path.Add(new LaneWaypoint(to, -1));
        }

        /// <summary>Up or down the vertical lanes at a corner, one gap at a time.</summary>
        private void Climb(int corner, int ring, int target, List<LaneWaypoint> path)
        {
            while (ring != target)
            {
                var up = target < ring;
                var gap = up ? ring - 1 : ring;
                var lane = _lanes[VerticalKey(gap, corner, up)];
                path.Add(new LaneWaypoint(lane.From, -1));
                path.Add(new LaneWaypoint(lane.To, lane.Key));
                ring = up ? ring - 1 : ring + 1;
            }
        }

        private int RingKey(int ring, int edge, bool forward) => (ring * Corners + edge) * 2 + (forward ? 0 : 1);

        private int VerticalKey(int gap, int corner, bool up) => 2 * RingCount * Corners + (gap * Corners + corner) * 2 + (up ? 0 : 1);

        private Vector2 UpLane(int corner) => _centre[corner] + 0.5f * _spacing * _tangent[corner];

        private Vector2 DownLane(int corner) => _centre[corner] - 0.5f * _spacing * _tangent[corner];

        private int NearestRing(float y)
        {
            var best = 0;
            for (var i = 1; i < RingCount; i++)
            {
                if (Math.Abs(Heights[i] - y) < Math.Abs(Heights[best] - y))
                {
                    best = i;
                }
            }

            return best;
        }

        private Vector3 At(Vector2 p, int ring) => new Vector3(p.X, Heights[ring], p.Y);

        private int Next(int corner) => corner + 1 == Corners ? 0 : corner + 1;

        private int Prev(int corner) => corner == 0 ? Corners - 1 : corner - 1;

        private static int Mod(int a, int n) => ((a % n) + n) % n;

        private static float Mod(float a, float n) => ((a % n) + n) % n;

        /// <summary>The point on an edge of a ring nearest to <paramref name="p"/>.</summary>
        private Vector2 Closest(Vector2[] ring, int edge, Vector2 p)
        {
            var a = ring[edge];
            var b = ring[Next(edge)];
            var ab = b - a;
            var t = Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
            return a + t * ab;
        }

        /// <summary>The arc length along the centre ring of the point nearest to <paramref name="p"/>.</summary>
        private float Project(Vector2[] ring, Vector2 p, out int edge)
        {
            edge = 0;
            var best = float.MaxValue;
            var arc = 0f;
            for (var e = 0; e < Corners; e++)
            {
                var q = Closest(ring, e, p);
                var d = Vector2.DistanceSquared(q, p);
                if (d < best)
                {
                    best = d;
                    edge = e;
                    arc = _arc[e] + Vector2.Distance(ring[e], q);
                }
            }

            return arc;
        }

        /// <summary>A convex counter-clockwise polygon pushed out by <paramref name="d"/>: every edge moves out
        /// along its normal, so the new edges stay exactly <paramref name="d"/> from the old ones.</summary>
        private static Vector2[] Offset(Vector2[] outline, float d)
        {
            var n = outline.Length;
            var result = new Vector2[n];
            for (var i = 0; i < n; i++)
            {
                var into = Outward(outline[(i + n - 1) % n], outline[i]);
                var outOf = Outward(outline[i], outline[(i + 1) % n]);
                result[i] = outline[i] + d * (into + outOf) / (1f + Vector2.Dot(into, outOf));
            }

            return result;
        }

        private static Vector2 Outward(Vector2 a, Vector2 b)
        {
            var e = Vector2.Normalize(b - a);
            return new Vector2(e.Y, -e.X);
        }
    }
}
