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
}
