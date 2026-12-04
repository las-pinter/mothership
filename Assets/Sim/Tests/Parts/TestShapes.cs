using System;
using System.Numerics;

namespace Mothership.Sim.Tests.Parts
{
    /// <summary>Hull and part definitions built in code for the part tests.</summary>
    internal static class TestShapes
    {
        public static Quaternion Facing(Vector3 direction)
        {
            if (direction == Vector3.UnitZ) return Quaternion.Identity;
            if (direction == -Vector3.UnitZ) return Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
            if (direction == Vector3.UnitX) return Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            if (direction == -Vector3.UnitX) return Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f);
            if (direction == Vector3.UnitY) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
            if (direction == -Vector3.UnitY) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
            throw new ArgumentException("axis directions only", nameof(direction));
        }

        public static SlotDef Slot(Vector3 position, Vector3 facing, SlotKind kind, SizeClass size)
        {
            return new SlotDef(kind.ToString(), new Pose(position, Facing(facing)), kind, size);
        }

        /// <summary>A 1000 x 150 x 250 block hull. Slots: 0 = part M on +X, 1 = part M on -X,
        /// 2 and 3 = hybrid L on top 20 m apart, 4 = utility S on +Z.</summary>
        public static HullDef Hull()
        {
            return new HullDef(
                "hull", "Test Hull", "test", "mothership",
                new[]
                {
                    Slot(new Vector3(500f, 0f, 0f), Vector3.UnitX, SlotKind.Part, SizeClass.Medium),
                    Slot(new Vector3(-500f, 0f, 0f), -Vector3.UnitX, SlotKind.Part, SizeClass.Medium),
                    Slot(new Vector3(-10f, 75f, 0f), Vector3.UnitY, SlotKind.Hybrid, SizeClass.Large),
                    Slot(new Vector3(10f, 75f, 0f), Vector3.UnitY, SlotKind.Hybrid, SizeClass.Large),
                    Slot(new Vector3(0f, 0f, 125f), Vector3.UnitZ, SlotKind.Utility, SizeClass.Small),
                },
                new[] { new BoxDef(Vector3.Zero, new Vector3(500f, 75f, 125f), Quaternion.Identity) });
        }

        /// <summary>A block 40 wide and 100 long that grows out along +Z from its mount point,
        /// with one part slot of the given size at its far end.</summary>
        public static PartDef Block(string id, SizeClass size, SizeClass endSlot, float startZ = 0f)
        {
            return new PartDef(
                id, id, PartKind.Part, size,
                new[] { Slot(new Vector3(0f, 0f, 100f), Vector3.UnitZ, SlotKind.Part, endSlot) },
                new[] { new BoxDef(new Vector3(0f, 0f, 50f + startZ / 2f), new Vector3(20f, 20f, 50f - startZ / 2f), Quaternion.Identity) });
        }

        public static PartDef Weapon(SizeClass size)
        {
            return new PartDef(
                "weapon-" + size, "Weapon", PartKind.Weapon, size,
                Array.Empty<SlotDef>(),
                new[] { new BoxDef(new Vector3(0f, 0f, 5f), new Vector3(5f, 5f, 5f), Quaternion.Identity) });
        }
    }
}
