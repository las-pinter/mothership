using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// A flight from A to B that never cuts through the ship: a straight climb out to the clearance radius when
    /// A is inside it, a polar sweep around the ship, and a straight approach when B is inside it.
    /// </summary>
    public struct Route
    {
        private Vector3 _p0, _p1, _p2, _p3;
        private int _points;
        private int _polarLeg;
        private int _leg;
        private float _speed;
        private float _elapsed;
        private float _duration;

        public bool Done => _leg >= _points - 1;

        public Vector3 Destination => Point(_points - 1);

        /// <summary>Total length of the route in metres.</summary>
        public float Length { get; private set; }

        public static Route Plan(Vector3 from, Vector3 to, float clearance, float speed)
        {
            var route = new Route { _speed = speed, _polarLeg = -1 };
            route.Add(from);
            if (Radius(from) < clearance)
            {
                route.Add(AtRadius(from, clearance));
            }

            route._polarLeg = route._points - 1;
            if (Radius(to) < clearance)
            {
                route.Add(AtRadius(to, clearance));
            }

            route.Add(to);
            for (var leg = 0; leg < route._points - 1; leg++)
            {
                route.Length += route.LegLength(leg);
            }

            route.StartLeg();
            return route;
        }

        /// <summary>Moves along the route and returns the new position.</summary>
        public Vector3 Advance(float dt)
        {
            var remaining = dt;
            while (!Done)
            {
                if (_elapsed + remaining < _duration)
                {
                    _elapsed += remaining;
                    return PositionOnLeg(_elapsed / _duration);
                }

                remaining -= _duration - _elapsed;
                _leg++;
                StartLeg();
            }

            return Destination;
        }

        private void StartLeg()
        {
            _elapsed = 0f;
            if (Done)
            {
                _duration = 0f;
                return;
            }

            _duration = MathF.Max(1e-4f, LegLength(_leg) / _speed);
        }

        private float LegLength(int leg)
        {
            var a = Point(leg);
            var b = Point(leg + 1);
            return leg == _polarLeg ? Polar.PathLength(Polar.FromWorld(a), Polar.FromWorld(b)) : Vector3.Distance(a, b);
        }

        private Vector3 PositionOnLeg(float t)
        {
            var a = Point(_leg);
            var b = Point(_leg + 1);
            return _leg == _polarLeg ? Polar.Lerp(Polar.FromWorld(a), Polar.FromWorld(b), t) : Vector3.Lerp(a, b, t);
        }

        private void Add(Vector3 p)
        {
            switch (_points)
            {
                case 0: _p0 = p; break;
                case 1: _p1 = p; break;
                case 2: _p2 = p; break;
                default: _p3 = p; break;
            }

            _points++;
        }

        private Vector3 Point(int i)
        {
            switch (i)
            {
                case 0: return _p0;
                case 1: return _p1;
                case 2: return _p2;
                default: return _p3;
            }
        }

        private static float Radius(Vector3 p) => MathF.Sqrt(p.X * p.X + p.Z * p.Z);

        private static Vector3 AtRadius(Vector3 p, float radius)
        {
            var r = Radius(p);
            if (r < 1e-3f)
            {
                return new Vector3(radius, p.Y, 0f);
            }

            return new Vector3(p.X / r * radius, p.Y, p.Z / r * radius);
        }
    }
}
