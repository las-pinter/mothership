using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The facilities installed on the ship and the ships tied to each: inbound (reserved), queued, or berthed.
    /// Berths are served first come, first served. <see cref="Sync"/> follows changes in the ship tree and
    /// releases the ships of removed facilities. Ships are addressed by the caller's ids, 0..capacity-1.
    /// </summary>
    public sealed class FacilityRegistry
    {
        private const byte Free = 0;
        private const byte Inbound = 1;
        private const byte Queued = 2;
        private const byte Berthed = 3;

        private readonly List<Facility> _facilities = new List<Facility>();
        private readonly Dictionary<int, Facility> _byNode = new Dictionary<int, Facility>();
        private readonly int[] _at;       // per ship: facility node, or -1
        private readonly byte[] _phase;   // per ship
        private readonly float[] _left;   // per ship: service time left while berthed
        private int _treeVersion = -1;

        public FacilityRegistry(int capacity)
        {
            _at = new int[capacity];
            _phase = new byte[capacity];
            _left = new float[capacity];
            for (var i = 0; i < capacity; i++)
            {
                _at[i] = -1;
            }
        }

        public IReadOnlyList<InstalledFacility> Facilities
        {
            get
            {
                var list = new InstalledFacility[_facilities.Count];
                for (var i = 0; i < list.Length; i++)
                {
                    list[i] = _facilities[i].Info;
                }

                return list;
            }
        }

        /// <summary>Adopts the tree's facilities when it changed. Ships of removed facilities are appended
        /// to <paramref name="released"/> (berthed, then queued, then inbound) and become free.</summary>
        public void Sync(ShipTree tree, List<int> released)
        {
            if (tree.Version == _treeVersion)
            {
                return;
            }

            _treeVersion = tree.Version;
            var current = new Dictionary<int, InstalledFacility>();
            foreach (var installed in tree.Facilities())
            {
                current[installed.Node] = installed;
            }

            for (var i = _facilities.Count - 1; i >= 0; i--)
            {
                if (!current.ContainsKey(_facilities[i].Info.Node))
                {
                    var gone = _facilities[i];
                    _facilities.RemoveAt(i);
                    _byNode.Remove(gone.Info.Node);
                    foreach (var ship in gone.Berthed) { Release(ship, released); }
                    foreach (var ship in gone.Queue) { Release(ship, released); }
                    foreach (var ship in gone.Inbound) { Release(ship, released); }
                }
            }

            foreach (var installed in tree.Facilities())
            {
                if (!_byNode.ContainsKey(installed.Node))
                {
                    var facility = new Facility(installed);
                    _byNode[installed.Node] = facility;
                    _facilities.Add(facility);
                }
            }

            _facilities.Sort((a, b) => a.Info.Node.CompareTo(b.Info.Node));
        }

        public bool Exists(int node) => _byNode.ContainsKey(node);

        public InstalledFacility Get(int node) => _byNode[node].Info;

        /// <summary>Total job room of all facilities of a type.</summary>
        public int JobRoom(FacilityType type)
        {
            var room = 0;
            foreach (var f in _facilities)
            {
                if (f.Info.Def.Type == type)
                {
                    room += f.Info.Def.JobRoom;
                }
            }

            return room;
        }

        public bool Any(FacilityType type)
        {
            foreach (var f in _facilities)
            {
                if (f.Info.Def.Type == type)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The facility of a type with the shortest expected wait from a position: travel time plus
        /// the time until a berth frees up for one more ship. -1 when none exists (other than <paramref name="exclude"/>).</summary>
        public int Choose(FacilityType type, Vector3 from, float speed, int exclude = -1)
        {
            if (!(speed > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be positive.");
            }

            var best = -1;
            var bestWait = float.PositiveInfinity;
            foreach (var f in _facilities)
            {
                if (f.Info.Def.Type != type || f.Info.Node == exclude)
                {
                    continue;
                }

                var def = f.Info.Def;
                var ahead = f.Berthed.Count + f.Queue.Count + f.Inbound.Count;
                var queueWait = ahead >= def.Berths ? (ahead - def.Berths + 1) * def.ServiceSeconds / def.Berths : 0f;
                var wait = queueWait + Vector3.Distance(from, f.Info.Berth.Position) / speed;
                if (wait < bestWait)
                {
                    bestWait = wait;
                    best = f.Info.Node;
                }
            }

            return best;
        }

        /// <summary>Ties a free ship to a facility while it flies there.</summary>
        public void Reserve(int node, int ship)
        {
            if (_phase[ship] != Free)
            {
                throw new InvalidOperationException($"Ship {ship} is already tied to facility {_at[ship]}.");
            }

            _byNode[node].Inbound.Add(ship);
            _at[ship] = node;
            _phase[ship] = Inbound;
        }

        /// <summary>The ship reached its reserved facility: it takes a free berth or joins the queue.</summary>
        public void Arrive(int ship)
        {
            if (_phase[ship] != Inbound)
            {
                throw new InvalidOperationException($"Ship {ship} has no reservation.");
            }

            var f = _byNode[_at[ship]];
            f.Inbound.Remove(ship);
            if (f.Berthed.Count < f.Info.Def.Berths && f.Queue.Count == 0)
            {
                Berth(f, ship);
            }
            else
            {
                f.Queue.Add(ship);
                _phase[ship] = Queued;
            }
        }

        /// <summary>Unties a ship from its facility, wherever it is in the process.</summary>
        public void Cancel(int ship)
        {
            if (_phase[ship] == Free)
            {
                return;
            }

            var f = _byNode[_at[ship]];
            f.Inbound.Remove(ship);
            f.Queue.Remove(ship);
            f.Berthed.Remove(ship);
            _at[ship] = -1;
            _phase[ship] = Free;
        }

        /// <summary>Advances service timers. Ships whose service ends are appended to
        /// <paramref name="finished"/> with their facility and become free; queue heads take the freed berths.</summary>
        public void Step(float dt, List<(int Ship, int Node)> finished)
        {
            foreach (var f in _facilities)
            {
                for (var i = 0; i < f.Berthed.Count;)
                {
                    var ship = f.Berthed[i];
                    _left[ship] -= dt;
                    if (_left[ship] > 0f)
                    {
                        i++;
                        continue;
                    }

                    f.Berthed.RemoveAt(i);
                    _at[ship] = -1;
                    _phase[ship] = Free;
                    finished.Add((ship, f.Info.Node));
                }

                while (f.Berthed.Count < f.Info.Def.Berths && f.Queue.Count > 0)
                {
                    var next = f.Queue[0];
                    f.Queue.RemoveAt(0);
                    Berth(f, next);
                }

                f.DoorTimer = IsBusy(f) ? BayRegistry.DoorCloseSeconds : MathF.Max(0f, f.DoorTimer - dt);
            }
        }

        /// <summary>Whether a facility's door or clamp is open: ships berthed or waiting now, or within the close
        /// delay after the last one left. False for a removed facility.</summary>
        public bool IsDoorOpen(int node) => _byNode.TryGetValue(node, out var f) && (IsBusy(f) || f.DoorTimer > 0f);

        private static bool IsBusy(Facility f) => f.Berthed.Count > 0 || f.Queue.Count > 0;

        public int FacilityOf(int ship) => _at[ship];

        public bool IsBerthed(int ship) => _phase[ship] == Berthed;

        public bool IsQueued(int ship) => _phase[ship] == Queued;

        /// <summary>The berth index (0..berths-1) a berthed ship holds, for spreading ships at the berth point.</summary>
        public int BerthIndex(int ship) => _phase[ship] == Berthed ? _byNode[_at[ship]].Berthed.IndexOf(ship) : -1;

        /// <summary>Place in the queue (0 = next), or -1 when not queued.</summary>
        public int QueueIndex(int ship) => _phase[ship] == Queued ? _byNode[_at[ship]].Queue.IndexOf(ship) : -1;

        public int BerthedCount(int node) => _byNode[node].Berthed.Count;

        private void Berth(Facility f, int ship)
        {
            f.Berthed.Add(ship);
            _phase[ship] = Berthed;
            _left[ship] = f.Info.Def.ServiceSeconds;
        }

        private void Release(int ship, List<int> released)
        {
            _at[ship] = -1;
            _phase[ship] = Free;
            released.Add(ship);
        }

        private sealed class Facility
        {
            public Facility(InstalledFacility info) => Info = info;

            public InstalledFacility Info { get; }
            public List<int> Inbound { get; } = new List<int>();
            public List<int> Queue { get; } = new List<int>();
            public List<int> Berthed { get; } = new List<int>();
            public float DoorTimer { get; set; }
        }
    }
}
