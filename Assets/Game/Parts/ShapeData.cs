using System;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Parts
{
    /// <summary>A snap point as edited in the Inspector. The slot's forward (+Z) points away from its owner.</summary>
    [Serializable]
    public struct SlotData
    {
        public string name;
        public Vector3 position;
        public Vector3 eulerAngles;
        public SlotKind kind;
        public SizeClass size;
    }

    /// <summary>A collision box as edited in the Inspector; also the placeholder visual.</summary>
    [Serializable]
    public struct BoxData
    {
        public Vector3 center;
        public Vector3 size;
        public Vector3 eulerAngles;
    }

    /// <summary>The facility a part provides, as edited in the Inspector. Off unless <c>enabled</c>.</summary>
    [Serializable]
    public struct FacilityData
    {
        public bool enabled;
        public FacilityType type;
        public int berths;
        public float serviceSeconds;
        public int jobRoom;
        public int maintenanceShips;
        public Vector3 berthPosition;
        public Vector3 berthEulerAngles;
    }

    /// <summary>A factory on a part: the ship roles it builds and the exit for ships too big for a bay.</summary>
    [Serializable]
    public struct FactoryData
    {
        public bool enabled;
        public ShipRole[] builds;
        public Vector3 exitPosition;
        public Vector3 exitEulerAngles;
    }

    /// <summary>A weapon: damage per shot, shots per second, range in metres and shot speed in metres per second.</summary>
    [Serializable]
    public struct WeaponData
    {
        public bool enabled;
        public float damage;
        public float shotsPerSecond;
        public float range;
        public float shotSpeed;
    }

    /// <summary>A launch bay as edited in the Inspector. Its forward (+Z) points out of the ship.</summary>
    [Serializable]
    public struct BayData
    {
        public BayClass bayClass;
        public SizeClass[] slots;
        public Vector3 position;
        public Vector3 eulerAngles;
    }

    /// <summary>A civilian door (M6b) as edited in the Inspector. Its forward (+Z) points out of the ship.</summary>
    [Serializable]
    public struct DoorData
    {
        public Vector3 position;
        public Vector3 eulerAngles;
    }
}
