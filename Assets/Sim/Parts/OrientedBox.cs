using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A box in world space, for overlap tests between parts.</summary>
    public readonly struct OrientedBox
    {
        /// <summary>Boxes must sink into each other deeper than this to count as overlapping; touching is fine.</summary>
        public const float Tolerance = 0.01f;

        public OrientedBox(Vector3 center, Vector3 halfExtents, Quaternion rotation)
        {
            Center = center;
            HalfExtents = halfExtents;
            Rotation = rotation;
        }

        public Vector3 Center { get; }
        public Vector3 HalfExtents { get; }
        public Quaternion Rotation { get; }

        public static OrientedBox From(BoxDef box, Pose owner)
        {
            var local = new Pose(box.Center, box.Rotation);
            var world = owner.Compose(local);
            return new OrientedBox(world.Position, box.HalfExtents, world.Rotation);
        }

        /// <summary>Separating-axis test over the 3 + 3 face axes and the 9 edge-edge axes.</summary>
        public static bool Overlap(in OrientedBox a, in OrientedBox b)
        {
            Span<Vector3> axesA = stackalloc Vector3[3];
            Span<Vector3> axesB = stackalloc Vector3[3];
            Axes(a.Rotation, axesA);
            Axes(b.Rotation, axesB);
            var offset = b.Center - a.Center;

            for (var i = 0; i < 3; i++)
            {
                if (Separates(axesA[i], a, axesA, b, axesB, offset) || Separates(axesB[i], a, axesA, b, axesB, offset))
                {
                    return false;
                }
            }

            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    var axis = Vector3.Cross(axesA[i], axesB[j]);
                    var length = axis.Length();
                    if (length < 1e-5f)
                    {
                        continue; // parallel edges: the face axes already cover this direction
                    }

                    if (Separates(axis / length, a, axesA, b, axesB, offset))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static void Axes(Quaternion rotation, Span<Vector3> axes)
        {
            axes[0] = Vector3.Transform(Vector3.UnitX, rotation);
            axes[1] = Vector3.Transform(Vector3.UnitY, rotation);
            axes[2] = Vector3.Transform(Vector3.UnitZ, rotation);
        }

        private static bool Separates(Vector3 axis, in OrientedBox a, Span<Vector3> axesA, in OrientedBox b, Span<Vector3> axesB, Vector3 offset)
        {
            var distance = MathF.Abs(Vector3.Dot(offset, axis));
            return distance > Radius(axis, a.HalfExtents, axesA) + Radius(axis, b.HalfExtents, axesB) - Tolerance;
        }

        private static float Radius(Vector3 axis, Vector3 half, Span<Vector3> axes)
        {
            return half.X * MathF.Abs(Vector3.Dot(axes[0], axis))
                + half.Y * MathF.Abs(Vector3.Dot(axes[1], axis))
                + half.Z * MathF.Abs(Vector3.Dot(axes[2], axis));
        }
    }
}
