using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A civilian's flight along a path planned on the lane net (M6b), at a steady speed. The path list is
    /// kept and reused for the ship's next flight.</summary>
    public sealed class LaneFlight
    {
        private readonly List<LaneWaypoint> _path = new List<LaneWaypoint>();
        private int _next;
        private float _speed;
        private Vector3 _at;

        /// <summary>The planned waypoints, the start first.</summary>
        public IReadOnlyList<LaneWaypoint> Path => _path;

        public bool Done => _next >= _path.Count;

        public Vector3 Destination => _path[_path.Count - 1].Position;

        /// <summary>The lane of the leg flown now, or -1 off the net or when done.</summary>
        public int Lane => Done ? -1 : _path[_next].Lane;

        /// <summary>Total length in metres.</summary>
        public float Length { get; private set; }

        public void Plan(LaneNet net, Vector3 from, Vector3 to, float speed, SimRandom random)
        {
            net.Plan(from, to, random, _path);
            Start(from, speed);
        }

        /// <summary>Starts the flight at <paramref name="start"/> instead, with a straight leg to the old start (out
        /// of a door to its approach point), at <paramref name="speed"/>: a held flight gets moving to its hold point.</summary>
        public void StartFrom(Vector3 start, float speed)
        {
            _path.Insert(0, new LaneWaypoint(start, -1));
            Start(start, speed);
        }

        /// <summary>Ends the flight with a straight leg on to <paramref name="end"/> (from a door's approach point
        /// into the door).</summary>
        public void EndAt(Vector3 end)
        {
            _path.Add(new LaneWaypoint(end, -1));
            Start(_path[0].Position, _speed);
        }

        /// <summary>A flight that ends where it starts: the ship holds there.</summary>
        public void Hold(Vector3 at)
        {
            _path.Clear();
            _path.Add(new LaneWaypoint(at, -1));
            Start(at, 0f);
        }

        /// <summary>The ship's point on its path (without any steering offset).</summary>
        public Vector3 At => _at;

        /// <summary>Moves along the path, at most <paramref name="maxDistance"/> metres (the lane gap), and returns the
        /// new point on it.</summary>
        public Vector3 Advance(float dt, float maxDistance = float.PositiveInfinity)
        {
            var remaining = System.Math.Min(_speed * dt, maxDistance);
            while (!Done && remaining > 0f)
            {
                var target = _path[_next].Position;
                var distance = Vector3.Distance(_at, target);
                if (distance <= remaining)
                {
                    _at = target;
                    remaining -= distance;
                    _next++;
                    continue;
                }

                _at += (target - _at) * (remaining / distance);
                remaining = 0f;
            }

            return _at;
        }

        private void Start(Vector3 from, float speed)
        {
            _at = from;
            _speed = speed;
            _next = 1;
            Length = 0f;
            for (var i = 1; i < _path.Count; i++)
            {
                Length += Vector3.Distance(_path[i - 1].Position, _path[i].Position);
            }
        }
    }
}
