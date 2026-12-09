using System;

namespace Mothership.Sim
{
    /// <summary>Plain-data settings for the living hub. Facility and bay numbers live on the parts.</summary>
    public sealed class HubConfig
    {
        public ulong Seed = 1;
        public int TickRate = 30;

        public int StartCivilians = 100;
        public int MaxCivilians = 2000;
        public float MinSpeed = 40f;
        public float MaxSpeed = 80f;

        /// <summary>Share of Small and Medium civilians; the rest are Large.</summary>
        public float SmallShare = 0.6f;
        public float MediumShare = 0.3f;

        /// <summary>Jobless civilians rest docked this long between visits.</summary>
        public float RestMinSeconds = 30f;
        public float RestMaxSeconds = 120f;

        /// <summary>Newcomers arrive from this distance.</summary>
        public float ArrivalRadius = 6000f;

        public float HeightBand = 500f;

        public int AsteroidFields = 4;
        public int AsteroidsPerField = 30;
        public float FieldMinRadius = 2000f;
        public float FieldMaxRadius = 4000f;
        public float FieldSpread = 300f;

        /// <summary>Seconds a player miner spends at a rock.</summary>
        public float MiningSeconds = 10f;

        /// <summary>Seconds of flight on a full tank.</summary>
        public float FuelSeconds = 240f;

        /// <summary>Below this share of a full tank a job ship goes to refuel; it also refuels first when the
        /// next leg would take it below this share.</summary>
        public float RefuelThreshold = 0.3f;

        /// <summary>Routes stay this far outside the ship's extent until the final straight approach.</summary>
        public float ClearanceMargin = 100f;

        /// <summary>How far outside the mothership's boxes player ships skirt it, in metres.</summary>
        public float SkirtMargin = 40f;

        /// <summary>Civilian lanes (M6b): the inner lane stays this far from the hull's outline, and the lane the
        /// other way runs this far further out.</summary>
        public float LaneDistance = 40f;
        public float LaneSpacing = 20f;

        /// <summary>A civilian keeps this many of its own lengths behind the ship ahead in its lane.</summary>
        public float LaneGapLengths = 3f;

        /// <summary>Door stops (M6b): a jobless outing passes this many doors (seeded, inclusive) and stops inside
        /// each for a seeded time in this range, in seconds.</summary>
        public int DoorStopsMin = 1;
        public int DoorStopsMax = 3;
        public float DoorStopMinSeconds = 5f;
        public float DoorStopMaxSeconds = 20f;

        /// <summary>Waiting lines start this far in front of a berth or bay and space ships this far apart.</summary>
        public float ApproachDistance = 80f;
        public float LineSpacing = 40f;

        /// <summary>Speed of short moves: along a line, into a berth, into a bay.</summary>
        public float GlideSpeed = 30f;

        public float BerthSpacing = 20f;
        public float MaintenanceSpeed = 90f;
        public float DroneSpeed = 120f;
        /// <summary>Work units one drone adds to a construction site per second.</summary>
        public float DroneWorkRate = 1f;
        public int MaxDronesPerSite = 3;
        public int MaxMaintenanceShips = 256;

        /// <summary>The parade (<see cref="ParadeLayout"/>): its blocks start this far outside the outline; fighter
        /// and utility blocks are this many ships wide; slot spacing per block.</summary>
        public float ParadeGap = 150f;
        public int ParadeColumns = 5;
        public float FighterParadeSpacing = 40f;
        public float FrigateParadeSpacing = 120f;
        public float UtilityParadeSpacing = 60f;

        /// <summary>Hull HP (M6): civilians by size, and the mothership.</summary>
        public float CivilianHpSmall = 40f;
        public float CivilianHpMedium = 80f;
        public float CivilianHpLarge = 200f;
        public float MothershipHp = 20000f;

        /// <summary>Stances (M6): an Aggressive ship sees enemies this far; a Defensive one chases no further than this
        /// from where its fight began. An engaging ship closes to this share of its shortest weapon range. Ships and
        /// enemies look for a new target this often.</summary>
        public float AggressiveSight = 2000f;
        public float DefensiveChase = 500f;
        public float StandoffShare = 0.6f;
        public float RetargetSeconds = 0.5f;

        /// <summary>Attack runs (M6): a fighting ship with a forward gun breaks away this close to its target, turns back
        /// this far from it, and turns this many degrees a second. Further out than <see cref="AttackRunDistance"/>
        /// (by half again) it closes in like any ship.</summary>
        public float AttackBreakDistance = 100f;
        public float AttackRunDistance = 500f;
        public float AttackTurnDegrees = 120f;

        internal AttackRunSettings AttackRun => new AttackRunSettings(AttackBreakDistance, AttackRunDistance, AttackTurnDegrees);

        /// <summary>Threat and repair (M6): a civilian outside flees home with an enemy this close; docked civilians
        /// stay in while an enemy is this close to the hull and for this long after; a docked ship (a civilian or
        /// player ship in the Docked state, or a player ship berthed at a Dock or Platform) regains this share of its
        /// full HP per second.</summary>
        public float FleeRange = 1500f;
        public float ShelterSeconds = 10f;
        public float RepairShare = 0.02f;

        /// <summary>Wrecks (M6): their HP as a share of the ship's, the drone-seconds to clear one by size, how near the
        /// hull drones clear them, and how many exist at most.</summary>
        public float WreckHpShare = 0.25f;
        public float WreckClearSmall = 10f;
        public float WreckClearMedium = 30f;
        public float WreckClearLarge = 60f;
        public float WreckClearRange = 300f;
        public int MaxWrecks = 200;

        /// <summary>Escape pods (M6): the chance each crew member escapes, a pod's HP, speed and how far its fuel
        /// reaches, and how many fly at most.</summary>
        public float EscapeChance = 0.5f;
        public float PodHp = 20f;
        public float PodSpeed = 60f;
        public float PodRange = 2000f;
        public int MaxPods = 300;

        /// <summary>Enemy ships at most (the spawn tool stops here).</summary>
        public int MaxEnemies = 100;

        /// <summary>Player ships at most, docked and outside.</summary>
        public int MaxPlayerShips = 100;

        /// <summary>Free points for shuttles with only one dock: this band of radii around the ship.</summary>
        public float PointMinRadius = 1200f;
        public float PointMaxRadius = 2500f;

        public float StepSeconds => 1f / TickRate;

        public void Validate()
        {
            Require(TickRate > 0, "TickRate must be positive.");
            Require(SkirtMargin >= 0f, "SkirtMargin must not be negative.");
            Require(LaneDistance > 0f && LaneSpacing > 0f, "LaneDistance and LaneSpacing must be positive.");
            Require(LaneGapLengths >= 0f, "LaneGapLengths must not be negative.");
            Require(DoorStopsMin >= 1 && DoorStopsMin <= DoorStopsMax && DoorStopsMax <= 255, "Door stops must be 1 <= min <= max <= 255.");
            Require(DoorStopMinSeconds >= 0f && DoorStopMinSeconds <= DoorStopMaxSeconds, "Door stop times must be 0 <= min <= max.");
            Require(StartCivilians >= 0 && StartCivilians <= MaxCivilians, "StartCivilians must be within 0..MaxCivilians.");
            Require(MinSpeed > 0f && MinSpeed <= MaxSpeed, "Speeds must be positive, with MinSpeed <= MaxSpeed.");
            Require(SmallShare >= 0f && MediumShare >= 0f && SmallShare + MediumShare <= 1f, "Size shares must lie in 0..1.");
            Require(RestMinSeconds >= 0f && RestMinSeconds <= RestMaxSeconds, "Rest times must be ordered.");
            Require(AsteroidFields > 0 && AsteroidsPerField > 0, "There must be asteroids.");
            Require(FieldMinRadius > 0f && FieldMinRadius <= FieldMaxRadius, "Field radii must be ordered.");
            Require(MiningSeconds >= 0f, "MiningSeconds must not be negative.");
            Require(FuelSeconds > 0f && RefuelThreshold >= 0f && RefuelThreshold < 1f, "Fuel settings are out of range.");
            Require(MaintenanceSpeed > 0f && GlideSpeed > 0f, "Speeds must be positive.");
            Require(DroneSpeed > 0f && DroneWorkRate > 0f && MaxDronesPerSite > 0, "Drone settings must be positive.");
            Require(MaxMaintenanceShips > 0, "MaxMaintenanceShips must be positive.");
            Require(MaxEnemies >= 0, "MaxEnemies must not be negative.");
            Require(MaxPlayerShips >= 0, "MaxPlayerShips must not be negative.");
            Require(ParadeGap >= 0f && ParadeColumns > 0, "The parade gap must not be negative and its blocks need columns.");
            Require(FighterParadeSpacing > 0f && FrigateParadeSpacing > 0f && UtilityParadeSpacing > 0f, "Parade spacings must be positive.");
            Require(CivilianHpSmall > 0f && CivilianHpMedium > 0f && CivilianHpLarge > 0f && MothershipHp > 0f, "HP must be positive.");
            Require(AggressiveSight > 0f && DefensiveChase >= 0f && StandoffShare > 0f && StandoffShare <= 1f && RetargetSeconds > 0f,
                "Stance settings are out of range.");
            Require(AttackBreakDistance > 0f && AttackRunDistance > AttackBreakDistance && AttackTurnDegrees > 0f,
                "Attack run settings are out of range.");
            Require(FleeRange >= 0f && ShelterSeconds >= 0f && RepairShare >= 0f, "Threat and repair settings must not be negative.");
            Require(WreckHpShare > 0f && WreckClearSmall > 0f && WreckClearMedium > 0f && WreckClearLarge > 0f
                && WreckClearRange >= 0f && MaxWrecks >= 0, "Wreck settings are out of range.");
            Require(EscapeChance >= 0f && EscapeChance <= 1f && PodHp > 0f && PodSpeed > 0f && PodRange > 0f && MaxPods >= 0,
                "Pod settings are out of range.");
            Require(PointMinRadius > 0f && PointMinRadius <= PointMaxRadius, "Point radii must be ordered.");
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
