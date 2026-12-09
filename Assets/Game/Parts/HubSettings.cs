using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Parts
{
    /// <summary>Hub numbers that do not belong to a part: population, sizes, rest, speeds, asteroids, mining, fuel, the
    /// parade, hull HP and stances.</summary>
    [CreateAssetMenu(menuName = "Mothership/Hub Settings", fileName = "HubSettings")]
    public sealed class HubSettings : ScriptableObject
    {
        [Min(0)] public int seed = 1;
        public int startCivilians = 100;
        public int maxCivilians = 2000;
        public float minSpeed = 40f;
        public float maxSpeed = 80f;

        [Header("Civilians")]
        [Tooltip("Share of Small civilians; Medium below; the rest are Large.")]
        [Range(0f, 1f)] public float smallShare = 0.6f;
        [Range(0f, 1f)] public float mediumShare = 0.3f;
        [Tooltip("Jobless civilians rest docked between visits for a random time in this range.")]
        public float restMinSeconds = 30f;
        public float restMaxSeconds = 120f;

        [Header("Asteroids")]
        public int asteroidFields = 4;
        public int asteroidsPerField = 30;
        public float fieldMinRadius = 2000f;
        public float fieldMaxRadius = 4000f;
        public float fieldSpread = 300f;

        [Header("Mining")]
        public float miningSeconds = 10f;

        [Header("Fuel")]
        [Tooltip("Seconds of flight on a full tank.")]
        public float fuelSeconds = 240f;
        [Range(0f, 0.95f)] public float refuelThreshold = 0.3f;

        [Header("Flight")]
        public float clearanceMargin = 100f;
        [Tooltip("How far outside the mothership's boxes player ships skirt it, in metres.")]
        [Min(0f)] public float skirtMargin = 40f;
        public float maintenanceSpeed = 90f;
        [Min(1f)] public float droneSpeed = 120f;
        [Min(0.01f)] public float droneWorkRate = 1f;
        [Min(1)] public int maxDronesPerSite = 3;

        [Header("Civilian lanes")]
        [Tooltip("The inner civilian lane stays this far from the hull's outline, in metres.")]
        [Min(1f)] public float laneDistance = 40f;
        [Tooltip("The lane the other way runs this far further out, in metres.")]
        [Min(1f)] public float laneSpacing = 20f;
        [Tooltip("A civilian keeps this many of its own lengths behind the ship ahead in its lane.")]
        [Min(0f)] public float laneGapLengths = 3f;
        [Tooltip("A jobless outing passes this many civilian doors (random, inclusive).")]
        [Min(1)] public int doorStopsMin = 1;
        [Min(1)] public int doorStopsMax = 3;
        [Tooltip("Seconds a civilian stops inside a door (random in this range).")]
        [Min(0f)] public float doorStopMinSeconds = 5f;
        [Min(0f)] public float doorStopMaxSeconds = 20f;

        [Header("Parade")]
        [Tooltip("The parade's blocks start this far outside the hull outline (with the skirt margin), in metres.")]
        [Min(0f)] public float paradeGap = 150f;
        [Tooltip("Ships per row in the fighter and utility blocks.")]
        [Min(1)] public int paradeColumns = 5;
        [Min(1f)] public float fighterParadeSpacing = 40f;
        [Min(1f)] public float frigateParadeSpacing = 120f;
        [Min(1f)] public float utilityParadeSpacing = 60f;

        [Header("Hull HP")]
        [Min(1f)] public float civilianHpSmall = 40f;
        [Min(1f)] public float civilianHpMedium = 80f;
        [Min(1f)] public float civilianHpLarge = 200f;
        [Min(1f)] public float mothershipHp = 20000f;

        [Header("Stances")]
        [Tooltip("An Aggressive ship goes for enemies this close, in metres.")]
        [Min(1f)] public float aggressiveSight = 2000f;
        [Tooltip("A Defensive ship chases no further than this from where its fight began, in metres.")]
        [Min(0f)] public float defensiveChase = 500f;
        [Tooltip("A fighting ship closes to this share of its shortest weapon range.")]
        [Range(0.05f, 1f)] public float standoffShare = 0.6f;
        [Tooltip("Ships and enemies look for a new target this often, in seconds.")]
        [Min(0.05f)] public float retargetSeconds = 0.5f;

        [Header("Attack runs")]
        [Tooltip("A fighting ship with a forward gun breaks away this close to its target, in metres.")]
        [Min(1f)] public float attackBreakDistance = 100f;
        [Tooltip("It turns back for the next run this far from its target, in metres.")]
        [Min(2f)] public float attackRunDistance = 500f;
        [Tooltip("How fast it turns, in degrees per second.")]
        [Min(1f)] public float attackTurnDegrees = 120f;

        [Header("Threat and repair")]
        [Tooltip("A civilian outside flees home with an enemy this close, in metres.")]
        [Min(0f)] public float fleeRange = 1500f;
        [Tooltip("Docked civilians stay in until no enemy has been this close to the hull for this long, in seconds.")]
        [Min(0f)] public float shelterSeconds = 10f;
        [Tooltip("A docked ship regains this share of its full HP per second.")]
        [Range(0f, 1f)] public float repairShare = 0.02f;

        public HubConfig ToSim()
        {
            return new HubConfig
            {
                Seed = (ulong)seed,
                StartCivilians = startCivilians,
                MaxCivilians = maxCivilians,
                MinSpeed = minSpeed,
                MaxSpeed = maxSpeed,
                SmallShare = smallShare,
                MediumShare = mediumShare,
                RestMinSeconds = restMinSeconds,
                RestMaxSeconds = restMaxSeconds,
                AsteroidFields = asteroidFields,
                AsteroidsPerField = asteroidsPerField,
                FieldMinRadius = fieldMinRadius,
                FieldMaxRadius = fieldMaxRadius,
                FieldSpread = fieldSpread,
                MiningSeconds = miningSeconds,
                FuelSeconds = fuelSeconds,
                RefuelThreshold = refuelThreshold,
                ClearanceMargin = clearanceMargin,
                SkirtMargin = skirtMargin,
                LaneDistance = laneDistance,
                LaneSpacing = laneSpacing,
                LaneGapLengths = laneGapLengths,
                DoorStopsMin = doorStopsMin,
                DoorStopsMax = doorStopsMax,
                DoorStopMinSeconds = doorStopMinSeconds,
                DoorStopMaxSeconds = doorStopMaxSeconds,
                MaintenanceSpeed = maintenanceSpeed,
                DroneSpeed = droneSpeed,
                DroneWorkRate = droneWorkRate,
                MaxDronesPerSite = maxDronesPerSite,
                ParadeGap = paradeGap,
                ParadeColumns = paradeColumns,
                FighterParadeSpacing = fighterParadeSpacing,
                FrigateParadeSpacing = frigateParadeSpacing,
                UtilityParadeSpacing = utilityParadeSpacing,
                CivilianHpSmall = civilianHpSmall,
                CivilianHpMedium = civilianHpMedium,
                CivilianHpLarge = civilianHpLarge,
                MothershipHp = mothershipHp,
                AggressiveSight = aggressiveSight,
                DefensiveChase = defensiveChase,
                StandoffShare = standoffShare,
                RetargetSeconds = retargetSeconds,
                AttackBreakDistance = attackBreakDistance,
                AttackRunDistance = attackRunDistance,
                AttackTurnDegrees = attackTurnDegrees,
                FleeRange = fleeRange,
                ShelterSeconds = shelterSeconds,
                RepairShare = repairShare,
            };
        }
    }
}
