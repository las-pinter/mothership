using System.Collections.Generic;

namespace Mothership.Sim
{
    /// <summary>The mothership's built weapon parts as turrets, in node order, each with its own firing state. A part
    /// keeps its state while it stays; the list is taken again only after the tree changed.</summary>
    internal sealed class HullMounts<TState> where TState : class, new()
    {
        private readonly List<Entry> _mounts = new List<Entry>();
        private readonly Dictionary<int, TState> _state = new Dictionary<int, TState>();

        public bool OutOfDate { get; set; } = true;

        public IReadOnlyList<Entry> Mounts => _mounts;

        public void Update(ShipTree tree)
        {
            if (!OutOfDate)
            {
                return;
            }

            OutOfDate = false;
            _mounts.Clear();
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
                _mounts.Add(new Entry(pose, WeaponMount.Turret(pose, weapon), state));
            }

            _state.Clear();
            foreach (var pair in kept)
            {
                _state[pair.Key] = pair.Value;
            }
        }

        public readonly struct Entry
        {
            public Entry(Pose pose, WeaponMount mount, TState state)
            {
                Pose = pose;
                Mount = mount;
                State = state;
            }

            public Pose Pose { get; }
            public WeaponMount Mount { get; }
            public TState State { get; }
        }
    }
}
