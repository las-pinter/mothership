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
            var lanes = new List<Lane>(config.LaneCount);
            for (var i = 0; i < config.LaneCount; i++)
            {
                var share = config.LaneCount > 1 ? (float)i / (config.LaneCount - 1) : 0.5f;
                var radius = config.LaneMinRadius + share * (config.LaneMaxRadius - config.LaneMinRadius);
                var stretch = random.Range(0.85f, 1.15f);
                var baseHeight = random.Range(-config.LaneMaxHeight, config.LaneMaxHeight) * 0.5f;
                var tilt = config.LaneMaxHeight - Math.Abs(baseHeight);
                var phase = random.Range(0f, 2f * MathF.PI);

                var points = new Vector3[config.LaneSegments];
                for (var s = 0; s < config.LaneSegments; s++)
                {
                    var angle = 2f * MathF.PI * s / config.LaneSegments;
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
