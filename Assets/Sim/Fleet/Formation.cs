using System;
using System.Numerics;

namespace Mothership.Sim
{
    public enum FormationKind : byte
    {
        Cluster,
        Line,
        Wedge,
        Wall,
    }

    /// <summary>Where the ships of a group stand around a goal. The group faces <c>forward</c> (on the plane);
    /// in a wedge, slot 0 is the point at the front.</summary>
    public static class Formation
    {
        private const float GoldenAngle = 2.39996323f;

        /// <summary>Placeholder ship length per size class, in metres.</summary>
        public static float ShipLength(SizeClass size) => size == SizeClass.Small ? 12f : size == SizeClass.Medium ? 20f : 32f;

        /// <summary>Distance between neighbouring slots for a group whose largest ship has this size.</summary>
        public static float Spacing(SizeClass largest) => 3f * ShipLength(largest);

        public const int KindCount = 4;

        public static FormationKind Next(FormationKind kind) => (FormationKind)(((int)kind + 1) % KindCount);

        /// <summary>The slots for <paramref name="count"/> ships. Wall rows stack in height, never beyond
        /// half of <paramref name="heightBand"/> from the goal's height.</summary>
        public static Vector3[] Slots(FormationKind kind, int count, Vector3 goal, Vector3 forward, float spacing, float heightBand)
        {
            var slots = new Vector3[count];
            forward = new Vector3(forward.X, 0f, forward.Z);
            forward = forward.LengthSquared() > 1e-6f ? Vector3.Normalize(forward) : Vector3.UnitX;
            var right = new Vector3(-forward.Z, 0f, forward.X);
            for (var i = 0; i < count; i++)
            {
                Vector3 offset;
                switch (kind)
                {
                    case FormationKind.Line:
                        offset = right * ((i - 0.5f * (count - 1)) * spacing);
                        break;

                    case FormationKind.Wedge:
                    {
                        // The leader in front; then pairs further back on both sides.
                        var rank = (i + 1) / 2;
                        var side = i % 2 == 1 ? 1f : -1f;
                        offset = (right * side - forward) * (rank * spacing);
                        break;
                    }

                    case FormationKind.Wall:
                    {
                        var columns = (int)MathF.Ceiling(MathF.Sqrt(count));
                        var rows = (count + columns - 1) / columns;
                        var rowSpacing = rows > 1 ? Math.Min(spacing, heightBand / (rows - 1)) : 0f;
                        var column = i % columns;
                        var row = i / columns;
                        offset = right * ((column - 0.5f * (columns - 1)) * spacing)
                            + Vector3.UnitY * ((row - 0.5f * (rows - 1)) * rowSpacing);
                        break;
                    }

                    default:
                    {
                        // A sunflower disc: even spread, no two slots closer than the spacing. One ship stands on the goal.
                        var radius = count == 1 ? 0f : spacing * 0.7f * MathF.Sqrt(i + 0.5f);
                        var angle = i * GoldenAngle;
                        offset = right * (MathF.Cos(angle) * radius) + forward * (MathF.Sin(angle) * radius);
                        break;
                    }
                }

                slots[i] = goal + offset;
            }

            return slots;
        }
    }
}
