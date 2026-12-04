using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Polar coordinates around the mothership: X = angle (radians), Y = radius on the plane, Z = height.
    /// Interpolating in polar form sweeps around the ship instead of cutting through it: the route never
    /// comes closer to the centre than the smaller of its two end radii.
    /// </summary>
    public static class Polar
    {
        public static Vector3 FromWorld(Vector3 world)
        {
            return new Vector3(MathF.Atan2(world.Z, world.X), MathF.Sqrt(world.X * world.X + world.Z * world.Z), world.Y);
        }

        public static Vector3 ToWorld(Vector3 polar)
        {
            return new Vector3(MathF.Cos(polar.X) * polar.Y, polar.Z, MathF.Sin(polar.X) * polar.Y);
        }

        /// <summary>The point a fraction <paramref name="t"/> of the way along the route, in world space.</summary>
        public static Vector3 Lerp(Vector3 from, Vector3 to, float t)
        {
            var angle = from.X + ShortestAngle(from.X, to.X) * t;
            var radius = from.Y + (to.Y - from.Y) * t;
            var height = from.Z + (to.Z - from.Z) * t;
            return ToWorld(new Vector3(angle, radius, height));
        }

        /// <summary>Approximate route length: the arc at the mean radius combined with the radius and height change.</summary>
        public static float PathLength(Vector3 from, Vector3 to)
        {
            var arc = ShortestAngle(from.X, to.X) * 0.5f * (from.Y + to.Y);
            var dr = to.Y - from.Y;
            var dh = to.Z - from.Z;
            return MathF.Sqrt(arc * arc + dr * dr + dh * dh);
        }

        /// <summary>Path length per unit of <see cref="Lerp"/> progress at <paramref name="t"/>.</summary>
        public static float Rate(Vector3 from, Vector3 to, float t)
        {
            var radius = from.Y + (to.Y - from.Y) * t;
            var arc = ShortestAngle(from.X, to.X) * radius;
            var dr = to.Y - from.Y;
            var dh = to.Z - from.Z;
            return MathF.Sqrt(arc * arc + dr * dr + dh * dh);
        }

        public static float ShortestAngle(float from, float to)
        {
            var delta = (to - from) % (2f * MathF.PI);
            if (delta > MathF.PI)
            {
                delta -= 2f * MathF.PI;
            }
            else if (delta < -MathF.PI)
            {
                delta += 2f * MathF.PI;
            }

            return delta;
        }
    }
}
