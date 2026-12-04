using UnityEngine;

namespace Mothership.Game.Parts
{
    /// <summary>The hull and parts the builder offers.</summary>
    [CreateAssetMenu(menuName = "Mothership/Part Catalog", fileName = "PartCatalog")]
    public sealed class PartCatalog : ScriptableObject
    {
        [SerializeField] private HullAsset hull;
        [SerializeField] private PartAsset[] parts = new PartAsset[0];

        public HullAsset Hull => hull;
        public PartAsset[] Parts => parts;

        public void Set(HullAsset newHull, PartAsset[] newParts)
        {
            hull = newHull;
            parts = newParts;
        }
    }
}
