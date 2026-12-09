using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Parts
{
    /// <summary>A part definition. Its local origin is the mount point; it grows along +Z.</summary>
    [CreateAssetMenu(menuName = "Mothership/Part", fileName = "Part")]
    public sealed class PartAsset : ScriptableObject
    {
        public string id;
        public string displayName;
        public PartKind kind;
        public SizeClass size;
        public Color color = Color.gray;
        public SlotData[] slots = new SlotData[0];
        public BoxData[] boxes = new BoxData[0];
        public FacilityData facility;
        public BayData[] bays = new BayData[0];
        public DoorData[] doors = new DoorData[0];
        public FactoryData factory;
        [Tooltip("A turret or cannon: it fires from the part's mount point, outward (+Z).")]
        public WeaponData weapon;
        [Tooltip("Drone-seconds to build; 0 = by size (S 10, M 30, L 60).")]
        [Min(0f)] public float workAmount;

        /// <summary>The colour it is drawn in on a ship whose hull has <paramref name="hull"/>: weapons take the
        /// hull's colour, other parts keep their own.</summary>
        public Color ColorOn(Color hull) => kind == PartKind.Weapon ? hull : color;
    }
}
