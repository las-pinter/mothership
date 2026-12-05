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
        private float _t;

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

            return route;
        }

        /// <summary>Moves along the route at its speed and returns the new position. On the polar sweep the
        /// progress rate follows the local path rate, so the speed stays constant at every radius.</summary>
        public Vector3 Advance(float dt)
        {
            var remaining = dt;
            while (!Done && remaining > 0f)
            {
                var rate = LegRate(_leg, _t); // metres per unit of leg progress
                if (rate < 1e-4f)
                {
                    NextLeg();
                    continue;
                }

                var step = remaining * _speed / rate;
                if (_t + step < 1f)
                {
                    // Midpoint correction: the rate halfway through the step.
                    var t = _t + remaining * _speed / LegRate(_leg, _t + 0.5f * step);
                    if (t < 1f)
                    {
                        _t = t;
                        return PositionOnLeg(_t);
                    }
                }

                remaining -= (1f - _t) * rate / _speed;
                NextLeg();
            }

            return Done ? Destination : PositionOnLeg(_t);
        }

        private void NextLeg()
        {
            _leg++;
            _t = 0f;
        }

        private float LegLength(int leg)
        {
            if (leg != _polarLeg)
            {
                return Vector3.Distance(Point(leg), Point(leg + 1));
            }

            // Midpoint rule over the sweep.
            const int samples = 8;
            var length = 0f;
            for (var i = 0; i < samples; i++)
            {
                length += LegRate(leg, (i + 0.5f) / samples);
            }

            return length / samples;
        }

        /// <summary>Path length per unit of progress at <paramref name="t"/> along a leg.</summary>
        private float LegRate(int leg, float t)
        {
            var a = Point(leg);
            var b = Point(leg + 1);
            return leg == _polarLeg ? Polar.Rate(Polar.FromWorld(a), Polar.FromWorld(b), t) : Vector3.Distance(a, b);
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
