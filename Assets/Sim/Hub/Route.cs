using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// A flight from A to B that never cuts through the ship: a straight climb out to the clearance radius when
    /// A is inside it, then the middle part, and a straight approach when B is inside it. Civilians and
    /// maintenance ships (<see cref="Plan"/>) fly the middle as a polar sweep around the ship, their traffic
    /// lane; player ships (<see cref="PlanDirect"/>) fly it straight, or by tangents and a short arc along the
    /// clearance circle when the straight line would cut through the ship.
    /// </summary>
    public struct Route
    {
        private Vector3 _p0, _p1, _p2, _p3, _p4, _p5;
        private int _points;
        private int _polarLeg;
        private int _arcLeg;
        private float _arcStart;
        private float _arcSweep;
        private float _arcRadius;
        private int _leg;
        private float _speed;
        private float _t;

        public bool Done => _leg >= _points - 1;

        public Vector3 Destination => Point(_points - 1);

        /// <summary>Total length of the route in metres.</summary>
        public float Length { get; private set; }

        public static Route Plan(Vector3 from, Vector3 to, float clearance, float speed)
        {
            var route = new Route { _speed = speed, _polarLeg = -1, _arcLeg = -1 };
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

        /// <summary>A player ship's flight: straight where the line between the two ends (taken at the clearance
        /// radius when inside it) misses the clearance circle; otherwise along a tangent, the shorter arc of the
        /// circle and a tangent. Never inside the clearance except on the radial legs to an end inside it.</summary>
        public static Route PlanDirect(Vector3 from, Vector3 to, float clearance, float speed)
        {
            var route = new Route { _speed = speed, _polarLeg = -1, _arcLeg = -1 };
            route.Add(from);
            var a = Radius(from) < clearance ? AtRadius(from, clearance) : from;
            var b = Radius(to) < clearance ? AtRadius(to, clearance) : to;
            route.Add(a);
            if (clearance > 0f && PlaneDistanceToSegment(a, b) < clearance - 1e-3f)
            {
                route.AddArc(a, b, clearance);
            }

            route.Add(b);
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
            if (leg == _arcLeg)
            {
                return LegRate(leg, 0f);
            }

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
            if (leg == _arcLeg)
            {
                var arc = _arcRadius * _arcSweep;
                var dh = b.Y - a.Y;
                return MathF.Sqrt(arc * arc + dh * dh);
            }

            return leg == _polarLeg ? Polar.Rate(Polar.FromWorld(a), Polar.FromWorld(b), t) : Vector3.Distance(a, b);
        }

        private Vector3 PositionOnLeg(float t)
        {
            var a = Point(_leg);
            var b = Point(_leg + 1);
            if (_leg == _arcLeg)
            {
                var angle = _arcStart + _arcSweep * t;
                return new Vector3(MathF.Cos(angle) * _arcRadius, a.Y + (b.Y - a.Y) * t, MathF.Sin(angle) * _arcRadius);
            }

            return _leg == _polarLeg ? Polar.Lerp(Polar.FromWorld(a), Polar.FromWorld(b), t) : Vector3.Lerp(a, b, t);
        }

        private void Add(Vector3 p)
        {
            switch (_points)
            {
                case 0: _p0 = p; break;
                case 1: _p1 = p; break;
                case 2: _p2 = p; break;
                case 3: _p3 = p; break;
                case 4: _p4 = p; break;
                default: _p5 = p; break;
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
                case 3: return _p3;
                case 4: return _p4;
                default: return _p5;
            }
        }

        /// <summary>Adds the way around the clearance circle from <paramref name="a"/> to <paramref name="b"/> (both
        /// on or outside it): the tangent point from a, the arc, the tangent point towards b. Of the two ways round
        /// it takes the shorter one; heights change evenly over the whole way.</summary>
        private void AddArc(Vector3 a, Vector3 b, float radius)
        {
            var angleA = MathF.Atan2(a.Z, a.X);
            var angleB = MathF.Atan2(b.Z, b.X);
            var offA = MathF.Acos(Math.Min(1f, radius / Math.Max(radius, Radius(a))));
            var offB = MathF.Acos(Math.Min(1f, radius / Math.Max(radius, Radius(b))));
            var tangentA = Tangent(a, radius);
            var tangentB = Tangent(b, radius);

            // Counter-clockwise: leave a at its tangent ahead, reach b's tangent behind it; clockwise the other way.
            var ccwStart = angleA + offA;
            var ccwSweep = Wrap(angleB - offB - ccwStart);
            var cwStart = angleA - offA;
            var cwSweep = -Wrap(cwStart - (angleB + offB));
            var ccw = ccwSweep <= -cwSweep;
            var start = ccw ? ccwStart : cwStart;
            var sweep = ccw ? ccwSweep : cwSweep;

            var total = tangentA + radius * MathF.Abs(sweep) + tangentB;
            var h1 = a.Y + (b.Y - a.Y) * (total > 0f ? tangentA / total : 0f);
            var h2 = a.Y + (b.Y - a.Y) * (total > 0f ? (tangentA + radius * MathF.Abs(sweep)) / total : 1f);
            var end = start + sweep;
            Add(new Vector3(MathF.Cos(start) * radius, h1, MathF.Sin(start) * radius));
            _arcLeg = _points - 1;
            _arcStart = start;
            _arcSweep = sweep;
            _arcRadius = radius;
            Add(new Vector3(MathF.Cos(end) * radius, h2, MathF.Sin(end) * radius));
        }

        /// <summary>Length of the tangent from a point to the circle (0 on or inside it).</summary>
        private static float Tangent(Vector3 p, float radius)
        {
            var r = Radius(p);
            return r > radius ? MathF.Sqrt(r * r - radius * radius) : 0f;
        }

        /// <summary>An angle in [0, 2π).</summary>
        private static float Wrap(float angle)
        {
            var twoPi = 2f * MathF.PI;
            angle %= twoPi;
            return angle < 0f ? angle + twoPi : angle;
        }

        /// <summary>Distance on the plane from the ship's centre to the segment a-b.</summary>
        private static float PlaneDistanceToSegment(Vector3 a, Vector3 b)
        {
            var ax = a.X;
            var az = a.Z;
            var dx = b.X - ax;
            var dz = b.Z - az;
            var lengthSquared = dx * dx + dz * dz;
            var t = lengthSquared > 1e-6f ? Math.Clamp(-(ax * dx + az * dz) / lengthSquared, 0f, 1f) : 0f;
            var px = ax + dx * t;
            var pz = az + dz * t;
            return MathF.Sqrt(px * px + pz * pz);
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
