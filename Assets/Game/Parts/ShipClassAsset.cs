using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Parts
{
    /// <summary>A player ship class as data (no part tree): size, speed, fuel and cargo.</summary>
    [CreateAssetMenu(menuName = "Mothership/Ship Class", fileName = "ShipClass")]
    public sealed class ShipClassAsset : ScriptableObject
    {
        public string id = "ship";
        public string displayName = "Ship";
        public ShipRole role = ShipRole.Fighter;
        public SizeClass size = SizeClass.Small;

        [Tooltip("Metres per second.")]
        [Min(1f)] public float speed = 100f;

        [Tooltip("Seconds of flight on a full tank.")]
        [Min(1f)] public float fuelSeconds = 120f;

        [Tooltip("Resource units a miner carries per trip.")]
        [Min(0)] public int cargo;

        [Tooltip("Full tanks of fuel a tanker carries to give away.")]
        [Min(0)] public int fuelCargoTanks;

        [Tooltip("Seconds a tanker needs to pump one tank.")]
        [Min(0f)] public float pumpSecondsPerTank;
        [Tooltip("Civilians the ship takes from the population when it is built.")]
        [Min(0)] public int crew;
        [Tooltip("Seconds a factory needs to build one.")]
        [Min(0.1f)] public float buildSeconds = 10f;

        public ShipClassDef ToSim() =>
            new ShipClassDef(id, displayName, role, size, speed, fuelSeconds, cargo, fuelCargoTanks, pumpSecondsPerTank, crew, buildSeconds);
    }
}
