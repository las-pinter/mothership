using System;
using System.Collections.Generic;

namespace Mothership.Sim
{
    public enum ProductionStatus
    {
        Idle,
        Building,

        /// <summary>The next ship waits for enough free civilians.</summary>
        NoCrew,

        /// <summary>A finished ship waits for a place: no bay fits it, or the fleet is full.</summary>
        Blocked,
    }

    /// <summary>
    /// The build queues of the factory parts. Each factory builds one ship at a time from its own queue: the crew is
    /// taken from the population when a build starts (the build waits while too few are free), and the finished ship
    /// joins the fleet docked in the mothership, or outside at the factory's exit when it is too big for a bay.
    /// Factories are stepped in node id order; a removed factory drops its queue, and crew already taken for its
    /// current build stays taken.
    /// </summary>
    public sealed class Production
    {
        private readonly World _world;
        private readonly List<int> _nodes = new List<int>(); // built factories, ascending
        private readonly Dictionary<int, Factory> _byNode = new Dictionary<int, Factory>();
        private int _treeVersion = -1;
        private int _crewToReturn; // handed back to the hub at a fixed point of the step, never from a read

        internal Production(World world)
        {
            _world = world;
        }

        /// <summary>Built factory nodes in node id order. A snapshot.</summary>
        public IReadOnlyList<int> Factories
        {
            get
            {
                Sync();
                return _nodes.ToArray();
            }
        }

        public bool IsFactory(int node)
        {
            Sync();
            return _byNode.ContainsKey(node);
        }

        public FactoryDef DefOf(int node) => Get(node).Def;

        /// <summary>The queue of a factory; entry 0 is the ship being built once a build has started. A snapshot.</summary>
        public IReadOnlyList<ShipClassDef> QueueOf(int node) => Get(node).Queue.ToArray();

        public ProductionStatus StatusOf(int node) => Get(node).Status;

        /// <summary>Seconds since the factory last released a finished ship; infinity when it never has.</summary>
        public float SecondsSinceRelease(int node) => Get(node).SinceRelease;

        /// <summary>Share of the current build done, 0 to 1; 0 when nothing is being built.</summary>
        public float ProgressOf(int node)
        {
            var f = Get(node);
            return f.Building ? f.Elapsed / f.Queue[0].BuildSeconds : 0f;
        }

        /// <summary>Adds ships to a factory's queue. False (nothing added) when the factory cannot build the class.</summary>
        public bool Enqueue(int node, ShipClassDef def, int count = 1)
        {
            if (def == null)
            {
                throw new ArgumentNullException(nameof(def));
            }

            if (count < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "Queue at least one ship.");
            }

            var f = Get(node);
            if (!f.Def.CanBuild(def.Role))
            {
                return false;
            }

            for (var i = 0; i < count; i++)
            {
                f.Queue.Add(def);
            }

            return true;
        }

        /// <summary>Removes a queue entry. Cancelling the ship being built stops it; cancelling a finished ship that waits
        /// for a bay (<see cref="ProductionStatus.Blocked"/>) discards it. Their crew rejoins the population.</summary>
        public void Cancel(int node, int index)
        {
            var f = Get(node);
            if (index < 0 || index >= f.Queue.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "No such queue entry.");
            }

            if (index == 0 && f.Building)
            {
                f.Building = false;
                f.Elapsed = 0f;
                _crewToReturn += f.Queue[0].Crew;
            }

            f.Queue.RemoveAt(index);
            f.Status = f.Building ? f.Status : ProductionStatus.Idle;
        }

        internal void Step(float dt)
        {
            Sync();
            if (_crewToReturn > 0)
            {
                _world.Hub.ReturnCrew(_crewToReturn); // past the civilian cap the rest is lost; newcomers took the room
                _crewToReturn = 0;
            }

            foreach (var node in _nodes)
            {
                StepFactory(_byNode[node], dt);
            }
        }

        private void StepFactory(Factory f, float dt)
        {
            f.SinceRelease += dt;
            if (f.Queue.Count == 0)
            {
                f.Status = ProductionStatus.Idle;
                return;
            }

            var def = f.Queue[0];
            if (!f.Building)
            {
                if (!_world.Hub.TakeCrew(def.Crew))
                {
                    f.Status = ProductionStatus.NoCrew;
                    return;
                }

                f.Building = true;
                f.Elapsed = 0f;
            }

            f.Elapsed = MathF.Min(def.BuildSeconds, f.Elapsed + dt);
            if (f.Elapsed < def.BuildSeconds)
            {
                f.Status = ProductionStatus.Building;
                return;
            }

            var spawned = Fleet.IsCapital(def) ? _world.Fleet.SpawnOutside(def, f.Exit) : _world.Fleet.SpawnBuilt(def);
            if (spawned < 0)
            {
                f.Status = ProductionStatus.Blocked; // finished, waiting for a bay or room in the fleet
                return;
            }

            f.Queue.RemoveAt(0);
            f.Building = false;
            f.Elapsed = 0f;
            f.SinceRelease = 0f;
            f.Status = f.Queue.Count > 0 ? ProductionStatus.Building : ProductionStatus.Idle;
        }

        private void Sync()
        {
            var tree = _world.Tree;
            if (tree.Version == _treeVersion)
            {
                return;
            }

            _treeVersion = tree.Version;
            var installed = tree.Factories(); // node ids are never reused, so a kept id is the same factory
            var keep = new HashSet<int>();
            foreach (var factory in installed)
            {
                keep.Add(factory.Node);
                if (!_byNode.ContainsKey(factory.Node))
                {
                    _byNode[factory.Node] = new Factory(factory.Def, factory.Exit);
                }
            }

            var gone = new List<int>();
            foreach (var node in _byNode.Keys)
            {
                if (!keep.Contains(node))
                {
                    gone.Add(node);
                }
            }

            foreach (var node in gone)
            {
                var removed = _byNode[node];
                if (removed.Building)
                {
                    _crewToReturn += removed.Queue[0].Crew; // the ship in the works (or finished and waiting) is lost, its crew is not
                }

                _byNode.Remove(node);
            }

            _nodes.Clear();
            foreach (var factory in installed)
            {
                _nodes.Add(factory.Node);
            }
        }

        private Factory Get(int node)
        {
            Sync();
            if (!_byNode.TryGetValue(node, out var f))
            {
                throw new ArgumentOutOfRangeException(nameof(node), node, "No built factory at this node.");
            }

            return f;
        }

        private sealed class Factory
        {
            public Factory(FactoryDef def, Pose exit)
            {
                Def = def;
                Exit = exit;
            }

            public FactoryDef Def { get; }

            /// <summary>Where ships too big for a bay leave, in ship space.</summary>
            public Pose Exit { get; }

            public List<ShipClassDef> Queue { get; } = new List<ShipClassDef>();
            public bool Building { get; set; }
            public float Elapsed { get; set; }
            public ProductionStatus Status { get; set; }
            public float SinceRelease { get; set; } = float.PositiveInfinity;
        }
    }
}
