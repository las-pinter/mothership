using UnityEngine;

namespace Mothership.Game.Parts
{
    /// <summary>A hull definition: the base of a ship, with its own slots and boxes.</summary>
    [CreateAssetMenu(menuName = "Mothership/Hull", fileName = "Hull")]
    public sealed class HullAsset : ScriptableObject
    {
        public string id;
        public string displayName;
        public string faction;
        public string shipClass;
        public Color color = Color.gray;
        public SlotData[] slots = new SlotData[0];
        public BoxData[] boxes = new BoxData[0];
        public BayData[] bays = new BayData[0];
        public DoorData[] doors = new DoorData[0];
        [Tooltip("Construction drones that build this ship's construction sites.")]
        [Min(0)] public int constructionDrones;
    }
}
