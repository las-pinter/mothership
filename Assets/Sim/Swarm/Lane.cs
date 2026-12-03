using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A closed loop of straight segments; positions are addressed by distance along it.</summary>
    public sealed class Lane
    {
        private readonly Vector3[] _points;
        private readonly float[] _startDistance;

        public Lane(IReadOnlyList<Vector3> points)
        {
            if (points == null || points.Count < 3)
            {
                throw new ArgumentException("A lane needs at least 3 points.", nameof(points));
            }

            _points = new Vector3[points.Count];
            _startDistance = new float[points.Count];
            var total = 0f;
            for (var i = 0; i < points.Count; i++)
            {
                _points[i] = points[i];
                _startDistance[i] = total;
                total += Vector3.Distance(points[i], points[(i + 1) % points.Count]);
            }

            Length = total;
        }

        public float Length { get; }

        /// <summary>Maps any distance onto [0, Length).</summary>
        public float Wrap(float distance)
        {
            var wrapped = distance % Length;
            if (wrapped < 0f)
            {
                wrapped += Length;
            }

            return wrapped >= Length ? 0f : wrapped;
        }

        public Vector3 PositionAt(float distance)
        {
            var d = Wrap(distance);
            var segment = Array.BinarySearch(_startDistance, d);
            if (segment < 0)
            {
                segment = ~segment - 1;
            }

            var from = _points[segment];
            var to = _points[(segment + 1) % _points.Length];
            var segmentLength = Vector3.Distance(from, to);
            var t = segmentLength > 0f ? (d - _startDistance[segment]) / segmentLength : 0f;
            return Vector3.Lerp(from, to, t);
        }
    }
}
