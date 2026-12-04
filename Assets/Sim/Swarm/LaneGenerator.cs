using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Builds the civilian lanes: tilted, slightly elliptical loops around the mothership.</summary>
    public static class LaneGenerator
    {
        public static List<Lane> Generate(SwarmConfig config, SimRandom random)
        {
            return Generate(config.LaneCount, config.LaneSegments, config.LaneMinRadius, config.LaneMaxRadius, config.LaneMaxHeight, random);
        }

        public static List<Lane> Generate(int laneCount, int segments, float minRadius, float maxRadius, float maxHeight, SimRandom random)
        {
            var lanes = new List<Lane>(laneCount);
            for (var i = 0; i < laneCount; i++)
            {
                var share = laneCount > 1 ? (float)i / (laneCount - 1) : 0.5f;
                var radius = minRadius + share * (maxRadius - minRadius);
                var stretch = random.Range(0.85f, 1.15f);
                var baseHeight = random.Range(-maxHeight, maxHeight) * 0.5f;
                var tilt = maxHeight - Math.Abs(baseHeight);
                var phase = random.Range(0f, 2f * MathF.PI);

                var points = new Vector3[segments];
                for (var s = 0; s < segments; s++)
                {
                    var angle = 2f * MathF.PI * s / segments;
                    var x = MathF.Cos(angle) * radius * stretch;
                    var z = MathF.Sin(angle) * radius / stretch;
                    var y = baseHeight + MathF.Sin(angle + phase) * tilt * 0.5f;
                    points[s] = new Vector3(x, y, z);
                }

                lanes.Add(new Lane(points));
            }

            return lanes;
        }
    }
}
