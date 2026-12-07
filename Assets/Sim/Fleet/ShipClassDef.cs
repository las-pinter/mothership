using System;

namespace Mothership.Sim
{
    public enum ShipRole : byte
    {
        Fighter,
        Miner,
        Tanker,
        Frigate,
    }

    /// <summary>A player ship class as plain data: size, speed, fuel, cargo, crew and hull HP.</summary>
    public sealed class ShipClassDef
    {
        public ShipClassDef(string id, string name, ShipRole role, SizeClass size, float speed, float fuelSeconds,
            int cargo = 0, int fuelCargoTanks = 0, float pumpSecondsPerTank = 0f, int crew = 0, float buildSeconds = 10f, float hp = 100f,
            System.Collections.Generic.IReadOnlyList<Hardpoint> hardpoints = null)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A ship class needs an id.", nameof(id));
            if (!(speed > 0f)) throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be positive.");
            if (!(fuelSeconds > 0f)) throw new ArgumentOutOfRangeException(nameof(fuelSeconds), fuelSeconds, "The tank must hold some fuel.");
            if (cargo < 0 || fuelCargoTanks < 0 || pumpSecondsPerTank < 0f) throw new ArgumentException("Cargo and pump numbers must not be negative.");
            if (crew < 0) throw new ArgumentOutOfRangeException(nameof(crew), crew, "Crew must not be negative.");
            if (!(buildSeconds > 0f) || float.IsInfinity(buildSeconds)) throw new ArgumentOutOfRangeException(nameof(buildSeconds), buildSeconds, "Build time must be positive.");

            if (!(hp > 0f) || float.IsInfinity(hp)) throw new ArgumentOutOfRangeException(nameof(hp), hp, "HP must be positive.");

            Id = id;
            Name = name ?? id;
            Role = role;
            Size = size;
            Speed = speed;
            FuelSeconds = fuelSeconds;
            Cargo = cargo;
            FuelCargoTanks = fuelCargoTanks;
            PumpSecondsPerTank = pumpSecondsPerTank;
            Crew = crew;
            BuildSeconds = buildSeconds;
            Hp = hp;
            Hardpoints = hardpoints ?? Array.Empty<Hardpoint>();
            ShortestRange = float.PositiveInfinity;
            foreach (var hardpoint in Hardpoints)
            {
                ShortestRange = Math.Min(ShortestRange, hardpoint.Weapon.Range);
                LongestRange = Math.Max(LongestRange, hardpoint.Weapon.Range);
                AimsWithHull |= hardpoint.HalfAngleDegrees < Hardpoint.TurretHalfAngle;
            }

            if (Hardpoints.Count == 0)
            {
                ShortestRange = 0f;
            }
        }

        public string Id { get; }
        public string Name { get; }
        public ShipRole Role { get; }
        public SizeClass Size { get; }

        /// <summary>Metres per second.</summary>
        public float Speed { get; }

        /// <summary>Seconds of flight on a full tank.</summary>
        public float FuelSeconds { get; }

        /// <summary>Resource units a miner carries per trip.</summary>
        public int Cargo { get; }

        /// <summary>Full tanks of fuel a tanker carries to give away.</summary>
        public int FuelCargoTanks { get; }

        public float PumpSecondsPerTank { get; }

        /// <summary>Civilians the ship takes from the population when it is built.</summary>
        public int Crew { get; }

        /// <summary>Seconds a factory needs to build one ship of this class.</summary>
        public float BuildSeconds { get; }

        /// <summary>Hull HP: the ship is destroyed when it reaches zero.</summary>
        public float Hp { get; }

        /// <summary>The ship's weapons, in ship space (the bow is +X).</summary>
        public System.Collections.Generic.IReadOnlyList<Hardpoint> Hardpoints { get; }

        public bool Armed => Hardpoints.Count > 0;

        /// <summary>The ranges of its shortest- and longest-reaching weapons (0 when unarmed).</summary>
        public float ShortestRange { get; }
        public float LongestRange { get; }

        /// <summary>Whether a weapon aims less than a half-sphere (a forward gun), so the ship turns to face its target.</summary>
        public bool AimsWithHull { get; }
    }
}
