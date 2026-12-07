using System.Linq;
using Mothership.Sim;
using UnityEngine;
using SimPose = Mothership.Sim.Pose;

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
        [Tooltip("Hull HP; the ship is destroyed at zero.")]
        [Min(1f)] public float hp = 100f;
        [Tooltip("A forward gun at the nose (fighters); turrets come from the weapon parts on the model's hardpoints.")]
        public WeaponData gun;

        [Header("Model (optional): drawn instead of a plain marker")]
        public HullAsset modelHull;
        public ModelPart[] modelParts = new ModelPart[0];

        /// <summary>A part of the fixed model, attached to a hull slot by name.</summary>
        [System.Serializable]
        public struct ModelPart
        {
            public string slot;
            public PartAsset part;
        }

        /// <summary>The fixed model as a built part tree, or null when the class has none.</summary>
        public ShipTree BuildModel()
        {
            if (modelHull == null)
            {
                return null;
            }

            var hull = PartConverter.ToSim(modelHull);
            var tree = new ShipTree(hull);
            foreach (var placed in modelParts)
            {
                var slot = System.Array.FindIndex(hull.Slots.ToArray(), s => s.Name == placed.slot);
                if (slot < 0 || placed.part == null
                    || tree.Attach(ShipTree.HullNode, slot, PartConverter.ToSim(placed.part), out _) != AttachResult.Ok)
                {
                    throw new System.InvalidOperationException($"{name}: model part on slot '{placed.slot}' does not fit.");
                }
            }

            return tree;
        }

        public ShipClassDef ToSim() =>
            new ShipClassDef(id, displayName, role, size, speed, fuelSeconds, cargo, fuelCargoTanks, pumpSecondsPerTank, crew, buildSeconds, hp, Hardpoints());

        /// <summary>The model is drawn with its bow along +Z; the sim's ship space has the bow along +X.</summary>
        private static readonly System.Numerics.Quaternion ModelToShip =
            System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, Mathf.PI / 2f);

        /// <summary>The nose gun, then one turret per weapon part of the model, in ship space.</summary>
        private Hardpoint[] Hardpoints()
        {
            var hardpoints = new System.Collections.Generic.List<Hardpoint>();
            var gunDef = PartConverter.ToSim(gun);
            if (gunDef != null)
            {
                hardpoints.Add(Hardpoint.Gun(new System.Numerics.Vector3(0.5f * Formation.ShipLength(size), 0f, 0f), gunDef));
            }

            var model = BuildModel();
            if (model != null)
            {
                foreach (var node in model.NodeIds)
                {
                    var weapon = node == ShipTree.HullNode ? null : model.PartOf(node)?.Weapon;
                    if (weapon != null)
                    {
                        var pose = model.WorldPose(node);
                        hardpoints.Add(Hardpoint.Turret(new SimPose(System.Numerics.Vector3.Transform(pose.Position, ModelToShip),
                            System.Numerics.Quaternion.Concatenate(pose.Rotation, ModelToShip)), weapon));
                    }
                }
            }

            return hardpoints.ToArray();
        }
    }
}
