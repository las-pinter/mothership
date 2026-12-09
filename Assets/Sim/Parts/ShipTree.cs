using System;
using System.Collections.Generic;

namespace Mothership.Sim
{
    public enum AttachResult
    {
        Ok,
        NoSuchNode,
        NoSuchSlot,
        SlotTaken,
        Incompatible,
        Overlap,

        /// <summary>A built part cannot hang from a construction site.</summary>
        ParentNotBuilt,
    }

    /// <summary>
    /// A ship: the hull (node 0) plus parts attached at slots, each part a node with its own slots.
    /// Node ids grow in creation order and are never reused. World poses are fixed at attach time,
    /// because the hull does not move in ship space and detaching removes whole subtrees.
    /// </summary>
    public sealed partial class ShipTree
    {
        public const int HullNode = 0;

        private readonly List<Node> _nodes = new List<Node>(); // index = id; null once removed
        private readonly List<int> _ids = new List<int>();
        private readonly List<int> _sites = new List<int>(); // construction sites, ascending = placement order

        public ShipTree(HullDef hull)
        {
            Hull = hull ?? throw new ArgumentNullException(nameof(hull));
            _nodes.Add(new Node(null, -1, -1, Pose.Identity, hull.Slots, hull.Boxes));
            _ids.Add(HullNode);
        }

        public HullDef Hull { get; }

        /// <summary>Changes whenever a part is attached or detached; readers re-scan when it differs.</summary>
        public int Version { get; private set; }

        /// <summary>Ids of the nodes in the tree, ascending. A snapshot: safe to keep while the tree changes.</summary>
        public IReadOnlyList<int> NodeIds => _ids.ToArray();

        public bool Contains(int node) => node >= 0 && node < _nodes.Count && _nodes[node] != null;

        /// <summary>The part at a node, or null for the hull.</summary>
        public PartDef PartOf(int node) => Get(node).Part;

        public int ParentOf(int node) => Get(node).Parent;

        public int SlotIndexOf(int node) => Get(node).ParentSlot;

        public Pose WorldPose(int node) => Get(node).World;

        public IReadOnlyList<SlotDef> SlotsOf(int node) => Get(node).Slots;

        public Pose SlotWorldPose(int node, int slot) => Get(node).World.Compose(Get(node).Slots[slot].Pose);

        /// <summary>The node attached at a slot, or -1 when the slot is free.</summary>
        public int OccupantOf(int node, int slot) => Get(node).Occupants[slot];

        /// <summary>The node's collision boxes in ship space.</summary>
        public OrientedBox[] WorldBoxes(int node)
        {
            var n = Get(node);
            var boxes = new OrientedBox[n.Boxes.Count];
            for (var i = 0; i < boxes.Length; i++)
            {
                boxes[i] = OrientedBox.From(n.Boxes[i], n.World);
            }

            return boxes;
        }

        /// <summary>Every free slot as (node, slot index), in node id then slot order. A snapshot.</summary>
        public IReadOnlyList<(int Node, int Slot)> FreeSlots()
        {
            var free = new List<(int Node, int Slot)>();
            foreach (var id in _ids)
            {
                var occupants = _nodes[id].Occupants;
                for (var slot = 0; slot < occupants.Length; slot++)
                {
                    if (occupants[slot] < 0)
                    {
                        free.Add((id, slot));
                    }
                }
            }

            return free;
        }

        /// <summary>The facilities of all built parts, in node id order, with berths in ship space.</summary>
        public IReadOnlyList<InstalledFacility> Facilities()
        {
            var list = new List<InstalledFacility>();
            foreach (var id in _ids)
            {
                var facility = _nodes[id].Part?.Facility;
                if (facility != null && _nodes[id].IsBuilt)
                {
                    list.Add(new InstalledFacility(id, facility, _nodes[id].World.Compose(facility.BerthPoint)));
                }
            }

            return list;
        }

        /// <summary>All bays of the hull and built parts, in node id then bay order, with launch poses in ship space.</summary>
        public IReadOnlyList<InstalledBay> Bays()
        {
            var list = new List<InstalledBay>();
            foreach (var id in _ids)
            {
                if (!_nodes[id].IsBuilt)
                {
                    continue;
                }

                var bays = id == HullNode ? Hull.Bays : _nodes[id].Part.Bays;
                for (var i = 0; i < bays.Count; i++)
                {
                    list.Add(new InstalledBay(id, i, bays[i], _nodes[id].World.Compose(bays[i].Launch)));
                }
            }

            return list;
        }

        /// <summary>All civilian doors of the hull and built parts, in node id then door order, with poses in ship space.</summary>
        public IReadOnlyList<InstalledDoor> Doors()
        {
            var list = new List<InstalledDoor>();
            foreach (var id in _ids)
            {
                if (!_nodes[id].IsBuilt)
                {
                    continue;
                }

                var doors = id == HullNode ? Hull.Doors : _nodes[id].Part.Doors;
                for (var i = 0; i < doors.Count; i++)
                {
                    list.Add(new InstalledDoor(id, i, _nodes[id].World.Compose(doors[i].Pose)));
                }
            }

            return list;
        }

        /// <summary>The largest distance on the XZ plane from the origin to any box corner of the ship.</summary>
        public float Extent()
        {
            var max = 0f;
            foreach (var id in _ids)
            {
                foreach (var box in WorldBoxes(id))
                {
                    for (var corner = 0; corner < 8; corner++)
                    {
                        var local = new System.Numerics.Vector3(
                            (corner & 1) == 0 ? -box.HalfExtents.X : box.HalfExtents.X,
                            (corner & 2) == 0 ? -box.HalfExtents.Y : box.HalfExtents.Y,
                            (corner & 4) == 0 ? -box.HalfExtents.Z : box.HalfExtents.Z);
                        var p = box.Center + System.Numerics.Vector3.Transform(local, box.Rotation);
                        max = MathF.Max(max, MathF.Sqrt(p.X * p.X + p.Z * p.Z));
                    }
                }
            }

            return max;
        }

        public AttachResult CanAttach(int node, int slot, PartDef part, bool asSite = false)
        {
            if (part == null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            if (!Contains(node))
            {
                return AttachResult.NoSuchNode;
            }

            var parent = _nodes[node];
            if (slot < 0 || slot >= parent.Slots.Count)
            {
                return AttachResult.NoSuchSlot;
            }

            if (parent.Occupants[slot] >= 0)
            {
                return AttachResult.SlotTaken;
            }

            if (!SlotRules.Fits(part, parent.Slots[slot]))
            {
                return AttachResult.Incompatible;
            }

            if (!asSite && !parent.IsBuilt)
            {
                return AttachResult.ParentNotBuilt;
            }

            var pose = parent.World.Compose(parent.Slots[slot].Pose);
            return HitsAnything(part, pose, node) ? AttachResult.Overlap : AttachResult.Ok;
        }

        /// <summary>Attaches a part at a free, compatible slot: built at once, or as a construction site that drones
        /// build (<see cref="AddWork"/>). On refusal nothing changes and <paramref name="newNode"/> is -1.</summary>
        public AttachResult Attach(int node, int slot, PartDef part, out int newNode, bool asSite = false)
        {
            newNode = -1;
            var result = CanAttach(node, slot, part, asSite);
            if (result != AttachResult.Ok)
            {
                return result;
            }

            var parent = _nodes[node];
            var pose = parent.World.Compose(parent.Slots[slot].Pose);
            newNode = _nodes.Count;
            _nodes.Add(new Node(part, node, slot, pose, part.Slots, part.Boxes) { IsBuilt = !asSite });
            _ids.Add(newNode);
            if (asSite)
            {
                _sites.Add(newNode);
            }

            parent.Occupants[slot] = newNode;
            Version++;
            return AttachResult.Ok;
        }

        /// <summary>Removes a part and everything attached below it. Returns the number of nodes removed;
        /// 0 for the hull or an unknown node.</summary>
        public int Detach(int node)
        {
            if (node == HullNode || !Contains(node))
            {
                return 0;
            }

            var target = _nodes[node];
            _nodes[target.Parent].Occupants[target.ParentSlot] = -1;

            var removed = 0;
            var stack = new Stack<int>();
            stack.Push(node);
            while (stack.Count > 0)
            {
                var id = stack.Pop();
                foreach (var child in _nodes[id].Occupants)
                {
                    if (child >= 0)
                    {
                        stack.Push(child);
                    }
                }

                _nodes[id] = null;
                removed++;
            }

            _ids.RemoveAll(id => _nodes[id] == null);
            _sites.RemoveAll(id => _nodes[id] == null);
            Version++;
            return removed;
        }

        private bool HitsAnything(PartDef part, Pose pose, int parent)
        {
            var candidate = new OrientedBox[part.Boxes.Count];
            for (var i = 0; i < candidate.Length; i++)
            {
                candidate[i] = OrientedBox.From(part.Boxes[i], pose);
            }

            foreach (var id in _ids)
            {
                if (id == parent)
                {
                    continue;
                }

                foreach (var existing in WorldBoxes(id))
                {
                    foreach (var box in candidate)
                    {
                        if (OrientedBox.Overlap(box, existing))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private Node Get(int node)
        {
            if (!Contains(node))
            {
                throw new ArgumentOutOfRangeException(nameof(node), node, "No such node in the ship tree.");
            }

            return _nodes[node];
        }

        private sealed class Node
        {
            public Node(PartDef part, int parent, int parentSlot, Pose world, IReadOnlyList<SlotDef> slots, IReadOnlyList<BoxDef> boxes)
            {
                Part = part;
                Parent = parent;
                ParentSlot = parentSlot;
                World = world;
                Slots = slots;
                Boxes = boxes;
                Occupants = new int[slots.Count];
                for (var i = 0; i < Occupants.Length; i++)
                {
                    Occupants[i] = -1;
                }
            }

            public PartDef Part { get; }
            public int Parent { get; }
            public int ParentSlot { get; }
            public Pose World { get; }
            public IReadOnlyList<SlotDef> Slots { get; }
            public IReadOnlyList<BoxDef> Boxes { get; }
            public int[] Occupants { get; }
            public bool IsBuilt { get; set; } = true;
            public float Work { get; set; }
        }
    }
}
