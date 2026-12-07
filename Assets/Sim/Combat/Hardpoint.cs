using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// A hardpoint: a spot on a ship that carries a weapon. It holds where the weapon sits in ship space, which way it
    /// points (the pose's local +Z), how far off that direction it can aim, and whether it holds fire when its own side
    /// or civilians are in the line. A fighter gun points along the bow (+X) and aims 5 degrees off it; a turret covers
    /// the half-sphere outward from its slot.
    /// </summary>
    public sealed class Hardpoint
    {
        public const float GunHalfAngle = 5f;
        public const float TurretHalfAngle = 90f;

        public Hardpoint(Pose local, WeaponDef weapon, float halfAngleDegrees, bool checksLine)
        {
            if (!(halfAngleDegrees > 0f && halfAngleDegrees <= 180f))
            {
                throw new ArgumentOutOfRangeException(nameof(halfAngleDegrees), halfAngleDegrees, "The arc must be in (0, 180] degrees.");
            }

            Local = local;
            Weapon = weapon ?? throw new ArgumentNullException(nameof(weapon));
            HalfAngleDegrees = halfAngleDegrees;
            ChecksLine = checksLine;
            CosHalfAngle = MathF.Cos(halfAngleDegrees * MathF.PI / 180f);
        }

        /// <summary>A forward gun at a point in ship space, pointing along the bow.</summary>
        public static Hardpoint Gun(Vector3 position, WeaponDef weapon) =>
            new Hardpoint(new Pose(position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f)), weapon, GunHalfAngle, false);

        /// <summary>A turret at a slot pose (pointing out of the slot).</summary>
        public static Hardpoint Turret(Pose local, WeaponDef weapon) => new Hardpoint(local, weapon, TurretHalfAngle, true);

        public Pose Local { get; }
        public WeaponDef Weapon { get; }
        public float HalfAngleDegrees { get; }
        public bool ChecksLine { get; }
        internal float CosHalfAngle { get; }
    }
}
