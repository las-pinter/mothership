using System;

namespace Mothership.Sim
{
    /// <summary>A weapon as plain data: damage per shot, fire rate, range and the speed of its projectiles.</summary>
    public sealed class WeaponDef
    {
        public WeaponDef(float damage, float shotsPerSecond, float range, float shotSpeed)
        {
            Require(damage, nameof(damage));
            Require(shotsPerSecond, nameof(shotsPerSecond));
            Require(range, nameof(range));
            Require(shotSpeed, nameof(shotSpeed));
            Damage = damage;
            ShotsPerSecond = shotsPerSecond;
            Range = range;
            ShotSpeed = shotSpeed;
        }

        public float Damage { get; }
        public float ShotsPerSecond { get; }

        /// <summary>Metres a shot flies before it expires.</summary>
        public float Range { get; }

        /// <summary>Metres per second.</summary>
        public float ShotSpeed { get; }

        private static void Require(float value, string name)
        {
            if (!(value > 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name, value, "Weapon numbers must be positive.");
            }
        }
    }
}
