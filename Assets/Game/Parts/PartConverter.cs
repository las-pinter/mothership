using System.Linq;
using Mothership.Sim;
using UnityEngine;
using SimPose = Mothership.Sim.Pose;
using SimQuaternion = System.Numerics.Quaternion;
using SimVector3 = System.Numerics.Vector3;

namespace Mothership.Game.Parts
{
    /// <summary>Turns Inspector data into plain sim definitions, and sim math back into Unity types.</summary>
    public static class PartConverter
    {
        public static PartDef ToSim(PartAsset asset)
        {
            return new PartDef(asset.id, asset.displayName, asset.kind, asset.size,
                asset.slots.Select(ToSim).ToArray(), asset.boxes.Select(ToSim).ToArray(), ToSim(asset.facility), Bays(asset.bays),
                asset.workAmount, ToSim(asset.factory), ToSim(asset.weapon), Doors(asset.doors));
        }

        public static HullDef ToSim(HullAsset asset)
        {
            return new HullDef(asset.id, asset.displayName, asset.faction, asset.shipClass,
                asset.slots.Select(ToSim).ToArray(), asset.boxes.Select(ToSim).ToArray(), Bays(asset.bays),
                asset.constructionDrones, Doors(asset.doors));
        }

        private static DoorDef[] Doors(DoorData[] doors) => (doors ?? System.Array.Empty<DoorData>())
            .Select(d => new DoorDef(new SimPose(ToSim(d.position), ToSim(Quaternion.Euler(d.eulerAngles))))).ToArray();

        public static BayDef ToSim(BayData bay)
        {
            return new BayDef(bay.bayClass, bay.slots ?? new SizeClass[0],
                new SimPose(ToSim(bay.position), ToSim(Quaternion.Euler(bay.eulerAngles))));
        }

        private static BayDef[] Bays(BayData[] bays) => (bays ?? new BayData[0]).Select(ToSim).ToArray();

        public static SlotDef ToSim(SlotData slot)
        {
            return new SlotDef(slot.name, new SimPose(ToSim(slot.position), ToSim(Quaternion.Euler(slot.eulerAngles))), slot.kind, slot.size);
        }

        public static FacilityDef ToSim(FacilityData facility)
        {
            if (!facility.enabled)
            {
                return null;
            }

            var berth = new SimPose(ToSim(facility.berthPosition), ToSim(Quaternion.Euler(facility.berthEulerAngles)));
            return new FacilityDef(facility.type, facility.berths, facility.serviceSeconds, facility.jobRoom, facility.maintenanceShips, berth);
        }

        public static WeaponDef ToSim(WeaponData weapon) =>
            weapon.enabled ? new WeaponDef(weapon.damage, weapon.shotsPerSecond, weapon.range, weapon.shotSpeed) : null;

        public static FactoryDef ToSim(FactoryData factory)
        {
            if (!factory.enabled)
            {
                return null;
            }

            var exit = new SimPose(ToSim(factory.exitPosition), ToSim(Quaternion.Euler(factory.exitEulerAngles)));
            return new FactoryDef(factory.builds ?? new ShipRole[0], exit);
        }

        public static BoxDef ToSim(BoxData box)
        {
            return new BoxDef(ToSim(box.center), ToSim(box.size * 0.5f), ToSim(Quaternion.Euler(box.eulerAngles)));
        }

        public static SimVector3 ToSim(Vector3 v) => new SimVector3(v.x, v.y, v.z);

        public static SimQuaternion ToSim(Quaternion q) => new SimQuaternion(q.x, q.y, q.z, q.w);

        public static Vector3 ToUnity(SimVector3 v) => new Vector3(v.X, v.Y, v.Z);

        public static Quaternion ToUnity(SimQuaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);
    }
}
