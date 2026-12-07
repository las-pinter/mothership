using System.Collections.Generic;

namespace Mothership.Game.Command
{
    /// <summary>The selected player ships and the ten control groups. The order of the selection is the order the
    /// ships were picked in; the fleet uses the first ship's formation for a group move.</summary>
    public sealed class Selection
    {
        /// <summary>Two recalls of the same group within this time are a double tap.</summary>
        public const float DoubleTapSeconds = 0.35f;

        private readonly List<int> _ships = new List<int>();
        private readonly List<int>[] _groups = new List<int>[10];
        private int _lastRecall = -1;
        private float _lastRecallTime = float.NegativeInfinity;

        public IReadOnlyList<int> Ships => _ships;

        /// <summary>Raised after any change to the selection.</summary>
        public event System.Action Changed;

        public bool Contains(int ship) => _ships.Contains(ship);

        public void Clear()
        {
            _ships.Clear();
            Changed?.Invoke();
        }

        /// <summary>A click on a ship: it becomes the selection, or joins it with Shift.</summary>
        public void Click(int ship, bool additive)
        {
            if (!additive)
            {
                _ships.Clear();
            }

            if (!_ships.Contains(ship))
            {
                _ships.Add(ship);
            }

            Changed?.Invoke();
        }

        /// <summary>A box: the ships inside become the selection, or join it with Shift. An empty box without
        /// Shift clears the selection.</summary>
        public void Box(IEnumerable<int> ships, bool additive)
        {
            if (!additive)
            {
                _ships.Clear();
            }

            foreach (var ship in ships)
            {
                if (!_ships.Contains(ship))
                {
                    _ships.Add(ship);
                }
            }

            Changed?.Invoke();
        }

        /// <summary>A destroyed ship leaves the selection and every control group, so a later ship that takes its
        /// number is not selected or grouped by accident.</summary>
        public void Drop(int ship)
        {
            foreach (var group in _groups)
            {
                group?.Remove(ship);
            }

            if (_ships.Remove(ship))
            {
                Changed?.Invoke();
            }
        }

        public IReadOnlyList<int> Group(int digit) => _groups[digit] ?? (IReadOnlyList<int>)System.Array.Empty<int>();

        /// <summary>Stores the selection as control group 0-9.</summary>
        public void Save(int digit) => _groups[digit] = new List<int>(_ships);

        /// <summary>Selects control group 0-9. Returns true on a double tap (same group again within
        /// <see cref="DoubleTapSeconds"/>), which centres the camera on it. An empty group changes nothing.</summary>
        public bool Recall(int digit, float now)
        {
            if (Group(digit).Count == 0)
            {
                return false;
            }

            _ships.Clear();
            _ships.AddRange(Group(digit));
            Changed?.Invoke();
            var doubleTap = _lastRecall == digit && now - _lastRecallTime <= DoubleTapSeconds;
            _lastRecall = doubleTap ? -1 : digit;
            _lastRecallTime = now;
            return doubleTap;
        }
    }
}
