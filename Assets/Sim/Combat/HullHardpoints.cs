using System.Collections.Generic;

namespace Mothership.Sim
{
    /// <summary>The mothership's built weapon parts as turrets, in node order, each with its own firing state. A part
    /// keeps its state while it stays; the list is taken again only after the tree changed.</summary>
    internal sealed class HullHardpoints<TState> where TState : class, new()
    {
        private readonly List<Entry> _hardpoints = new List<Entry>();
        private readonly Dictionary<int, TState> _state = new Dictionary<int, TState>();

        public bool OutOfDate { get; set; } = true;

        public IReadOnlyList<Entry> Hardpoints => _hardpoints;

        public void Update(ShipTree tree)
        {
            if (!OutOfDate)
            {
                return;
            }

            OutOfDate = false;
            _hardpoints.Clear();
            var kept = new Dictionary<int, TState>();
            foreach (var node in tree.NodeIds)
            {
                var weapon = node == ShipTree.HullNode ? null : tree.PartOf(node)?.Weapon;
                if (weapon == null || !tree.IsBuilt(node))
                {
                    continue;
                }

                if (!_state.TryGetValue(node, out var state))
                {
                    state = new TState();
                }

                kept[node] = state;
                var pose = tree.WorldPose(node);
                _hardpoints.Add(new Entry(node, pose, Hardpoint.Turret(pose, weapon), state));
            }

            _state.Clear();
            foreach (var pair in kept)
            {
                _state[pair.Key] = pair.Value;
            }
        }

        public readonly struct Entry
        {
            public Entry(int node, Pose pose, Hardpoint hardpoint, TState state)
            {
                Node = node;
                Pose = pose;
                Hardpoint = hardpoint;
                State = state;
            }

            /// <summary>The weapon part's node in the ship tree.</summary>
            public int Node { get; }

            public Pose Pose { get; }
            public Hardpoint Hardpoint { get; }
            public TState State { get; }
        }
    }
}
