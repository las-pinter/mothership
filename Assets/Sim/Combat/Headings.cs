using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A ship's heading on the plane follows where it last moved; a ship that did not move keeps its heading.</summary>
    internal static class Headings
    {
        public static void Follow(ref Vector3 heading, Vector3 from, Vector3 to)
        {
            var moved = to - from;
            moved.Y = 0f;
            if (moved.LengthSquared() > 1e-4f)
            {
                heading = Vector3.Normalize(moved);
            }
        }

        /// <summary>The rotation that turns ship space (bow +X) to face the heading.</summary>
        public static Quaternion Yaw(Vector3 heading) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, System.MathF.Atan2(-heading.Z, heading.X));
    }
}
