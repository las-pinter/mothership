using System.Collections.Generic;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Builder
{
    /// <summary>A bay's tunnel in world space, for drawing: the door's pose (+Z out of the ship), the opening and its
    /// depth (<see cref="BayDef.TunnelDepth"/>).</summary>
    public readonly struct BayTunnel
    {
        public BayTunnel(int node, Vector3 door, Quaternion rotation, Vector2 size, float depth)
        {
            Node = node;
            Door = door;
            Rotation = rotation;
            Size = size;
            Depth = depth;
        }

        /// <summary>The node whose part holds the bay: the tunnel is cut only into that part's boxes.</summary>
        public int Node { get; }

        public Vector3 Door { get; }
        public Quaternion Rotation { get; }
        public Vector2 Size { get; }
        public float Depth { get; }
        public Vector3 End => Door - Rotation * Vector3.forward * Depth;
    }

    public static class BayTunnels
    {
        /// <summary>Every bay's tunnel in the tree, and every civilian door's shallower one (M6b).</summary>
        public static List<BayTunnel> Of(ShipTree tree)
        {
            var tunnels = new List<BayTunnel>();
            foreach (var bay in tree.Bays())
            {
                tunnels.Add(new BayTunnel(bay.Node, PartConverter.ToUnity(bay.Launch.Position), PartConverter.ToUnity(bay.Launch.Rotation),
                    BayOpening.Size(bay.Def.Class), bay.Def.TunnelDepth));
            }

            foreach (var door in tree.Doors())
            {
                tunnels.Add(new BayTunnel(door.Node, PartConverter.ToUnity(door.Pose.Position), PartConverter.ToUnity(door.Pose.Rotation),
                    new Vector2(DoorDef.Width, DoorDef.Height), DoorDef.Depth));
            }

            return tunnels;
        }

        /// <summary>The tunnels of <paramref name="node"/>'s bays as holes in one of its boxes, in the box's own frame
        /// (each reaches 1 m out of the door, so it cuts the face cleanly). Other parts' boxes are never cut. Bays sit
        /// square to their part's boxes (a content test checks it), so the holes line up with the box's axes.</summary>
        public static List<Bounds> In(int node, Vector3 center, Quaternion rotation, IReadOnlyList<BayTunnel> tunnels)
        {
            var holes = new List<Bounds>();
            var inverse = Quaternion.Inverse(rotation);
            foreach (var tunnel in tunnels)
            {
                if (tunnel.Node != node)
                {
                    continue;
                }

                var hole = new Bounds(inverse * (tunnel.Door - center), Vector3.zero);
                for (var corner = 0; corner < 8; corner++)
                {
                    var c = new Vector3(
                        (corner & 1) == 0 ? -0.5f * tunnel.Size.x : 0.5f * tunnel.Size.x,
                        (corner & 2) == 0 ? -0.5f * tunnel.Size.y : 0.5f * tunnel.Size.y,
                        (corner & 4) == 0 ? -tunnel.Depth : 1f);
                    hole.Encapsulate(inverse * (tunnel.Door + tunnel.Rotation * c - center));
                }

                holes.Add(hole);
            }

            return holes;
        }
    }
}
