using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Launch bays and the ships passing through them. Inside, ships wait in a launch queue; outside, landing
    /// ships line up on the approach. A slot handles one ship at a time, of its size or smaller, for
    /// 0.3 s (Small), 0.6 s (Medium) or 3 s (Large), so small ships stream through an open door; a landing ship holds
    /// its slot while it glides in, and its time starts when it reaches the door (<see cref="ReachDoor"/>). Landings take free
    /// slots before launches; each queue is first come, first served. A bay's door is open while ships are in its
    /// slots, its launch queue or its landing line, and closes <see cref="DoorCloseSeconds"/> after the last one.
    /// Ships are addressed by the caller's ids, 0..capacity-1.
    /// </summary>
    public sealed class BayRegistry
    {
        private const byte Free = 0;
        private const byte LaunchQueued = 1;
        private const byte Launching = 2;
        private const byte Inbound = 3;
        private const byte Lined = 4;
        private const byte Landing = 5;

        private readonly List<Bay> _bays = new List<Bay>();
        private readonly Dictionary<int, Bay> _byId = new Dictionary<int, Bay>();
        private readonly int[] _at;
        private readonly byte[] _phase;
        private readonly SizeClass[] _size;
        private readonly float[] _left;
        private readonly bool[] _atDoor;
        private int _treeVersion = -1;

        public BayRegistry(int capacity)
        {
            _at = new int[capacity];
            _phase = new byte[capacity];
            _size = new SizeClass[capacity];
            _left = new float[capacity];
            _atDoor = new bool[capacity];
            for (var i = 0; i < capacity; i++)
            {
                _at[i] = -1;
            }
        }

        /// <summary>A bay door stays open this long after its last ship.</summary>
        public const float DoorCloseSeconds = 1f;

        public static float SlotSeconds(SizeClass size) => size switch
        {
            SizeClass.Small => 0.3f,
            SizeClass.Medium => 0.6f,
            _ => 3f,
        };

        /// <summary>The installed bays in id order; rebuilt only when the tree changes.</summary>
        public IReadOnlyList<InstalledBay> Bays { get; private set; } = Array.Empty<InstalledBay>();

        public bool Exists(int bay) => _byId.ContainsKey(bay);

        public InstalledBay Get(int bay) => _byId[bay].Info;

        /// <summary>Adopts the tree's bays when it changed. Ships of removed bays become free: those inside
        /// (queued or launching) go to <paramref name="releasedInside"/>, those outside to
        /// <paramref name="releasedOutside"/>.</summary>
        public void Sync(ShipTree tree, List<int> releasedOutside, List<int> releasedInside)
        {
            if (tree.Version == _treeVersion)
            {
                return;
            }

            _treeVersion = tree.Version;
            var installedBays = tree.Bays();
            var current = new HashSet<int>();
            foreach (var bay in installedBays)
            {
                current.Add(bay.Id);
            }

            for (var i = _bays.Count - 1; i >= 0; i--)
            {
                var bay = _bays[i];
                if (current.Contains(bay.Info.Id))
                {
                    continue;
                }

                _bays.RemoveAt(i);
                _byId.Remove(bay.Info.Id);
                foreach (var ship in bay.LaunchQueue) { Release(ship, releasedInside); }
                foreach (var ship in bay.InSlot) { Release(ship, _phase[ship] == Launching ? releasedInside : releasedOutside); }
                foreach (var ship in bay.Line) { Release(ship, releasedOutside); }
                foreach (var ship in bay.Inbound) { Release(ship, releasedOutside); }
            }

            foreach (var installed in installedBays)
            {
                if (!_byId.ContainsKey(installed.Id))
                {
                    var bay = new Bay(installed);
                    _byId[installed.Id] = bay;
                    _bays.Add(bay);
                }
            }

            _bays.Sort((a, b) => a.Info.Id.CompareTo(b.Info.Id));
            var list = new InstalledBay[_bays.Count];
            for (var i = 0; i < list.Length; i++)
            {
                list[i] = _bays[i].Info;
            }

            Bays = list;
        }

        /// <summary>Whether any bay can take a ship of this size and kind.</summary>
        public bool Any(SizeClass size, bool utility) => ChooseLaunch(size, utility) >= 0;

        /// <summary>The usable bay with the shortest launch wait, or -1.</summary>
        public int ChooseLaunch(SizeClass size, bool utility, int exclude = -1)
        {
            var best = -1;
            var bestWait = float.PositiveInfinity;
            foreach (var bay in _bays)
            {
                if (!Usable(bay, size, utility) || bay.Info.Id == exclude)
                {
                    continue;
                }

                var wait = Wait(bay, size, bay.LaunchQueue.Count + bay.Line.Count + bay.Inbound.Count);
                if (wait < bestWait)
                {
                    bestWait = wait;
                    best = bay.Info.Id;
                }
            }

            return best;
        }

        /// <summary>The usable bay with the shortest expected landing: travel time plus the wait in line. -1 if none.</summary>
        public int ChooseLanding(Vector3 from, float speed, SizeClass size, bool utility, int exclude = -1)
        {
            if (!(speed > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be positive.");
            }

            var best = -1;
            var bestWait = float.PositiveInfinity;
            foreach (var bay in _bays)
            {
                if (!Usable(bay, size, utility) || bay.Info.Id == exclude)
                {
                    continue;
                }

                var wait = Wait(bay, size, bay.Line.Count + bay.Inbound.Count)
                    + Vector3.Distance(from, bay.Info.Launch.Position) / speed;
                if (wait < bestWait)
                {
                    bestWait = wait;
                    best = bay.Info.Id;
                }
            }

            return best;
        }

        public void RequestLaunch(int bay, int ship, SizeClass size)
        {
            var b = Take(bay, ship, size);
            b.LaunchQueue.Add(ship);
            _phase[ship] = LaunchQueued;
        }

        public void ReserveLanding(int bay, int ship, SizeClass size)
        {
            var b = Take(bay, ship, size);
            b.Inbound.Add(ship);
            _phase[ship] = Inbound;
        }

        /// <summary>The ship reached the bay's approach and joins the landing line.</summary>
        public void ArriveLanding(int ship)
        {
            if (_phase[ship] != Inbound)
            {
                throw new InvalidOperationException($"Ship {ship} has no landing reservation.");
            }

            var b = _byId[_at[ship]];
            b.Inbound.Remove(ship);
            b.Line.Add(ship);
            _phase[ship] = Lined;
        }

        public void Cancel(int ship)
        {
            if (_phase[ship] == Free)
            {
                return;
            }

            var b = _byId[_at[ship]];
            b.LaunchQueue.Remove(ship);
            b.Inbound.Remove(ship);
            b.Line.Remove(ship);
            b.InSlot.Remove(ship);
            b.SlotOf.Remove(ship);
            _at[ship] = -1;
            _phase[ship] = Free;
        }

        /// <summary>Advances slots. Finished launches and landings are appended with their bay; those ships
        /// become free. Free slots then take the landing line first, then the launch queue.</summary>
        public void Step(float dt, List<(int Ship, int Bay)> launched, List<(int Ship, int Bay)> landed)
        {
            foreach (var bay in _bays)
            {
                for (var i = 0; i < bay.InSlot.Count;)
                {
                    var ship = bay.InSlot[i];
                    if (_phase[ship] == Landing && !_atDoor[ship])
                    {
                        i++;
                        continue; // still gliding in: the slot time starts at the door
                    }

                    _left[ship] -= dt;
                    if (_left[ship] > 0f)
                    {
                        i++;
                        continue;
                    }

                    bay.InSlot.RemoveAt(i);
                    bay.SlotOf.Remove(ship);
                    (_phase[ship] == Launching ? launched : landed).Add((ship, bay.Info.Id));
                    _at[ship] = -1;
                    _phase[ship] = Free;
                }

                Fill(bay, bay.Line, Landing);
                Fill(bay, bay.LaunchQueue, Launching);
                bay.DoorTimer = IsBusy(bay) ? DoorCloseSeconds : MathF.Max(0f, bay.DoorTimer - dt);
            }
        }

        /// <summary>Whether a bay's door is open: traffic now, or within the close delay after it. False for a removed bay.</summary>
        public bool IsDoorOpen(int bay) => _byId.TryGetValue(bay, out var b) && (IsBusy(b) || b.DoorTimer > 0f);

        private static bool IsBusy(Bay bay) => bay.InSlot.Count > 0 || bay.LaunchQueue.Count > 0 || bay.Line.Count > 0;

        /// <summary>Ships launching or landing in a bay's slots right now; 0 for a removed bay.</summary>
        public int SlotsInUse(int bay) => _byId.TryGetValue(bay, out var b) ? b.InSlot.Count : 0;

        public int BayOf(int ship) => _at[ship];

        public bool IsLaunching(int ship) => _phase[ship] == Launching;

        public bool IsWaitingToLaunch(int ship) => _phase[ship] == LaunchQueued;

        public bool IsLanding(int ship) => _phase[ship] == Landing;

        /// <summary>A landing ship that reached its door (its slot time runs).</summary>
        public bool IsAtDoor(int ship) => _phase[ship] == Landing && _atDoor[ship];

        /// <summary>The size the ship booked its place at a bay with.</summary>
        public SizeClass SizeOf(int ship) => _size[ship];

        /// <summary>A landing ship reached its bay's door: its slot time starts now. <paramref name="spareSeconds"/>
        /// is the part of the step left after the door, which already counts as slot time. Only the first call
        /// counts; other ships are ignored.</summary>
        public void ReachDoor(int ship, float spareSeconds = 0f)
        {
            if (_phase[ship] == Landing && !_atDoor[ship])
            {
                _atDoor[ship] = true;
                _left[ship] = MathF.Max(0f, _left[ship] - spareSeconds);
            }
        }

        /// <summary>Seconds left in the ship's slot (launching or landing), else 0.</summary>
        public float SlotTimeLeft(int ship) => _phase[ship] == Launching || _phase[ship] == Landing ? _left[ship] : 0f;

        /// <summary>Place in the landing line (0 = next), or -1.</summary>
        public int LineIndex(int ship) => _phase[ship] == Lined ? _byId[_at[ship]].Line.IndexOf(ship) : -1;

        public int LineLength(int bay) => _byId[bay].Line.Count;

        private static bool Usable(Bay bay, SizeClass size, bool utility)
        {
            return BayDef.Allows(bay.Info.Def.Class, utility) && FittingSlots(bay, size) > 0;
        }

        private static int FittingSlots(Bay bay, SizeClass size)
        {
            var n = 0;
            foreach (var slot in bay.Info.Def.Slots)
            {
                if (slot >= size)
                {
                    n++;
                }
            }

            return n;
        }

        private static float Wait(Bay bay, SizeClass size, int ahead)
        {
            return (ahead + bay.InSlot.Count) * SlotSeconds(size) / FittingSlots(bay, size);
        }

        private Bay Take(int bay, int ship, SizeClass size)
        {
            if (_phase[ship] != Free)
            {
                throw new InvalidOperationException($"Ship {ship} is already at bay {_at[ship]}.");
            }

            var b = _byId[bay];
            if (FittingSlots(b, size) == 0)
            {
                throw new InvalidOperationException($"Bay {bay} has no slot for a {size} ship.");
            }

            _at[ship] = bay;
            _size[ship] = size;
            return b;
        }

        /// <summary>Moves queue heads into free slots that fit them, first come first served: a head that fits
        /// no free slot blocks the ones behind it.</summary>
        private void Fill(Bay bay, List<int> queue, byte phase)
        {
            while (queue.Count > 0)
            {
                var ship = queue[0];
                var slot = FreeSlotFor(bay, _size[ship]);
                if (slot < 0)
                {
                    return;
                }

                queue.RemoveAt(0);
                bay.InSlot.Add(ship);
                bay.SlotOf[ship] = slot;
                _phase[ship] = phase;
                _left[ship] = SlotSeconds(_size[ship]);
                _atDoor[ship] = false;
            }
        }

        /// <summary>The smallest free slot that fits, so small ships leave the big slots to big ships.</summary>
        private static int FreeSlotFor(Bay bay, SizeClass size)
        {
            var best = -1;
            var slots = bay.Info.Def.Slots;
            for (var i = 0; i < slots.Count; i++)
            {
                if (slots[i] < size || bay.SlotOf.ContainsValue(i))
                {
                    continue;
                }

                if (best < 0 || slots[i] < slots[best])
                {
                    best = i;
                }
            }

            return best;
        }

        private void Release(int ship, List<int> released)
        {
            _at[ship] = -1;
            _phase[ship] = Free;
            released.Add(ship);
        }

        private sealed class Bay
        {
            public Bay(InstalledBay info) => Info = info;

            public InstalledBay Info { get; }
            public List<int> LaunchQueue { get; } = new List<int>();
            public List<int> Inbound { get; } = new List<int>();
            public List<int> Line { get; } = new List<int>();
            public List<int> InSlot { get; } = new List<int>();
            public Dictionary<int, int> SlotOf { get; } = new Dictionary<int, int>();
            public float DoorTimer { get; set; }
        }
    }
}
