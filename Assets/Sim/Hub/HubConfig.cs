using System;

namespace Mothership.Sim
{
    /// <summary>Plain-data settings for the living hub. Facility numbers live on the parts.</summary>
    public sealed class HubConfig
    {
        public ulong Seed = 1;
        public int TickRate = 30;

        public int StartCivilians = 100;
        public int MaxCivilians = 2000;
        public float MinSpeed = 40f;
        public float MaxSpeed = 80f;

        public TrafficConfig Traffic = new TrafficConfig();

        public int AsteroidFields = 4;
        public int AsteroidsPerField = 30;
        public float FieldMinRadius = 2000f;
        public float FieldMaxRadius = 4000f;
        public float FieldSpread = 300f;

        public float MiningSeconds = 10f;
        public int CargoPerTrip = 10;

        /// <summary>Seconds of flight on a full tank.</summary>
        public float FuelSeconds = 240f;

        /// <summary>Below this share of a full tank a job ship goes to refuel; it also refuels first when the
        /// next leg would take it below this share.</summary>
        public float RefuelThreshold = 0.3f;

        /// <summary>Routes stay this far outside the ship's extent until the final straight approach.</summary>
        public float ClearanceMargin = 100f;

        public float HoldingRadius = 60f;
        public float HoldingSpeed = 15f;
        public float BerthSpacing = 20f;
        public float MaintenanceSpeed = 90f;

        public float StepSeconds => 1f / TickRate;

        public void Validate()
        {
            Require(TickRate > 0, "TickRate must be positive.");
            Require(StartCivilians >= 0 && StartCivilians <= MaxCivilians, "StartCivilians must be within 0..MaxCivilians.");
            Require(MinSpeed > 0f && MinSpeed <= MaxSpeed, "Speeds must be positive, with MinSpeed <= MaxSpeed.");
            Require(AsteroidFields > 0 && AsteroidsPerField > 0, "There must be asteroids.");
            Require(FieldMinRadius > 0f && FieldMinRadius <= FieldMaxRadius, "Field radii must be ordered.");
            Require(MiningSeconds >= 0f && CargoPerTrip > 0, "Mining needs a time >= 0 and a cargo > 0.");
            Require(FuelSeconds > 0f && RefuelThreshold >= 0f && RefuelThreshold < 1f, "Fuel settings are out of range.");
            Require(MaintenanceSpeed > 0f && HoldingSpeed > 0f, "Speeds must be positive.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new ArgumentException(message);
            }
        }
    }
}
