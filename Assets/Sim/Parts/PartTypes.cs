namespace Mothership.Sim
{
    /// <summary>What a slot accepts. Hybrid takes a part, or a Large weapon.</summary>
    public enum SlotKind
    {
        Part,
        Hardpoint,
        Utility,
        Hybrid,
    }

    /// <summary>What a part is, for slot compatibility.</summary>
    public enum PartKind
    {
        Part,
        Weapon,
        Utility,
    }

    /// <summary>Size class of a slot or part; a part fits a slot of its own size or bigger.</summary>
    public enum SizeClass
    {
        Small = 0,
        Medium = 1,
        Large = 2,
    }

    public static class SlotRules
    {
        public static bool Fits(PartDef part, SlotDef slot)
        {
            return Fits(part.Kind, part.Size, slot.Kind, slot.Size);
        }

        public static bool Fits(PartKind partKind, SizeClass partSize, SlotKind slotKind, SizeClass slotSize)
        {
            if (partSize > slotSize)
            {
                return false;
            }

            switch (slotKind)
            {
                case SlotKind.Part: return partKind == PartKind.Part;
                case SlotKind.Hardpoint: return partKind == PartKind.Weapon;
                case SlotKind.Utility: return partKind == PartKind.Utility;
                case SlotKind.Hybrid:
                    return partKind == PartKind.Part || (partKind == PartKind.Weapon && partSize == SizeClass.Large);
                default: return false;
            }
        }
    }
}
