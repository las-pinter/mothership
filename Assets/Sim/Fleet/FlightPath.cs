using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// A player ship's flight: straight lines at constant speed through a list of points. Planned straight from
    /// A to B, or around the mothership's outline (<see cref="Footprint"/>) when the straight line would cut
    /// through it. Height changes evenly over the whole way. Player ships do not use the civilian lanes.
    /// </summary>
    public struct FlightPath
    {
        private Vector3[] _points;
        private int _leg;
        private float _t;
        private float _speed;

        public bool Done => _points == null || _leg >= _points.Length - 1;

        public Vector3 Destination => _points == null ? Vector3.Zero : _points[_points.Length - 1];

        /// <summary>Total length in metres.</summary>
        public float Length { get; private set; }

        public static FlightPath Straight(Vector3 from, Vector3 to, float speed) => Through(new[] { from, to }, speed);

        /// <summary>Plans around the outline. <paramref name="approach"/> is the direction to reach a goal inside the
        /// outline from (a bay's outward direction); without it, straight in towards the ship's centre.</summary>
        public static FlightPath Plan(Vector3 from, Vector3 to, Vector2[] outline, float speed, Vector3? approach = null)
        {
            var way = Footprint.WayAround(outline, new Vector2(from.X, from.Z), new Vector2(to.X, to.Z),
                approach.HasValue ? new Vector2(approach.Value.X, approach.Value.Z) : (Vector2?)null);
            var points = new Vector3[way.Count + 2];
            points[0] = from;
            points[points.Length - 1] = to;
            var total = Vector2.Distance(new Vector2(from.X, from.Z), way.Count > 0 ? way[0] : new Vector2(to.X, to.Z));
            for (var i = 0; i < way.Count; i++)
            {
                total += Vector2.Distance(way[i], i + 1 < way.Count ? way[i + 1] : new Vector2(to.X, to.Z));
            }

            var covered = 0f;
            var previous = new Vector2(from.X, from.Z);
            for (var i = 0; i < way.Count; i++)
            {
                covered += Vector2.Distance(previous, way[i]);
                previous = way[i];
                var height = from.Y + (to.Y - from.Y) * (total > 0f ? covered / total : 0f);
                points[i + 1] = new Vector3(way[i].X, height, way[i].Y);
            }

            return Through(points, speed);
        }

        private static FlightPath Through(Vector3[] points, float speed)
        {
            var path = new FlightPath { _points = points, _speed = speed };
            for (var i = 0; i < points.Length - 1; i++)
            {
                path.Length += Vector3.Distance(points[i], points[i + 1]);
            }

            return path;
        }

        /// <summary>Moves along the path at its speed and returns the new position.</summary>
        public Vector3 Advance(float dt)
        {
            var remaining = dt * _speed;
            while (!Done)
            {
                var a = _points[_leg];
                var b = _points[_leg + 1];
                var length = Vector3.Distance(a, b);
                var left = (1f - _t) * length;
                if (remaining < left)
                {
                    _t += remaining / length;
                    return Vector3.Lerp(a, b, _t);
                }

                remaining -= left;
                _leg++;
                _t = 0f;
            }

            return Destination;
        }
    }
}
