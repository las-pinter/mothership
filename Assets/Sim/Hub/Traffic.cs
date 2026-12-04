using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Background traffic with changing membership. A joining ship flies a polar trip; while the lanes hold
    /// less than their share of the traffic, the trip ends at a point on a lane and the ship merges there if
    /// the gaps on both sides are at least the minimum gap; otherwise it flies on. Lane ships keep the gap
    /// and never overtake, as in the M1 swarm. Ships are addressed by the caller's ids, 0..capacity-1.
    /// </summary>
    public sealed class Traffic
    {
        private const float GapMargin = 0.05f;
        private const byte None = 0;
        private const byte OnTrip = 1;
        private const byte OnLane = 2;

        private readonly TrafficConfig _config;
        private readonly SimRandom _random;
        private readonly List<Lane> _lanes;
        private readonly List<int>[] _laneOrder; // per lane: ship ids; each one's leader is the next entry
        private readonly float _totalLaneLength;

        private readonly byte[] _mode;
        private readonly float[] _speed;
        private readonly int[] _lane;
        private readonly float[] _distance;   // on a lane: distance along it; on a trip: the target distance
        private readonly Vector3[] _from;     // trip, polar
        private readonly Vector3[] _to;       // trip, polar
        private readonly float[] _elapsed;
        private readonly float[] _duration;
        private float[] _scratch = Array.Empty<float>();

        public Traffic(TrafficConfig config, int capacity, SimRandom random)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _lanes = LaneGenerator.Generate(config.LaneCount, config.LaneSegments, config.LaneMinRadius,
                config.LaneMaxRadius, config.LaneMaxHeight, random);
            _laneOrder = new List<int>[_lanes.Count];
            for (var i = 0; i < _lanes.Count; i++)
            {
                _laneOrder[i] = new List<int>();
                _totalLaneLength += _lanes[i].Length;
            }

            _mode = new byte[capacity];
            _speed = new float[capacity];
            _lane = new int[capacity];
            _distance = new float[capacity];
            _from = new Vector3[capacity];
            _to = new Vector3[capacity];
            _elapsed = new float[capacity];
            _duration = new float[capacity];
        }

        public IReadOnlyList<Lane> Lanes => _lanes;
        public int Count { get; private set; }
        public int LaneShipCount { get; private set; }

        public bool Contains(int ship) => _mode[ship] != None;

        public void Join(int ship, Vector3 position, float speed)
        {
            if (!(speed > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be positive.");
            }

            if (Contains(ship))
            {
                throw new InvalidOperationException($"Ship {ship} is already in traffic.");
            }

            _mode[ship] = OnTrip;
            _speed[ship] = speed;
            Count++;
            StartTrip(ship, Polar.FromWorld(position));
        }

        public void Leave(int ship)
        {
            if (_mode[ship] == OnLane)
            {
                _laneOrder[_lane[ship]].Remove(ship);
                LaneShipCount--;
            }

            if (_mode[ship] != None)
            {
                Count--;
            }

            _mode[ship] = None;
        }

        /// <summary>Moves every traffic ship one step and writes its position; other entries are left alone.</summary>
        public void Step(float dt, Vector3[] positions)
        {
            for (var lane = 0; lane < _lanes.Count; lane++)
            {
                StepLane(lane, dt, positions);
            }

            for (var ship = 0; ship < _mode.Length; ship++)
            {
                if (_mode[ship] == OnTrip)
                {
                    StepTrip(ship, dt, positions);
                }
            }
        }

        public float MinLaneGap()
        {
            var min = float.PositiveInfinity;
            for (var lane = 0; lane < _lanes.Count; lane++)
            {
                if (_laneOrder[lane].Count < 2)
                {
                    continue;
                }

                for (var k = 0; k < _laneOrder[lane].Count; k++)
                {
                    min = MathF.Min(min, GapToLeader(lane, k));
                }
            }

            return min;
        }

        private bool WantsLaneShips() => LaneShipCount + 1 <= _config.LaneShare * Count;

        private void StartTrip(int ship, Vector3 fromPolar)
        {
            Vector3 to;
            if (WantsLaneShips() && _lanes.Count > 0)
            {
                var pick = _random.Range(0f, _totalLaneLength);
                var lane = 0;
                while (lane < _lanes.Count - 1 && pick >= _lanes[lane].Length)
                {
                    pick -= _lanes[lane].Length;
                    lane++;
                }

                _lane[ship] = lane;
                _distance[ship] = _lanes[lane].Wrap(pick);
                to = Polar.FromWorld(_lanes[lane].PositionAt(_distance[ship]));
            }
            else
            {
                _lane[ship] = -1;
                var limit = 0.8f * _config.HeightBand;
                to = new Vector3(
                    _random.Range(0f, 2f * MathF.PI),
                    _random.Range(_config.TripMinRadius, _config.TripMaxRadius),
                    _random.Range(-limit, limit));
            }

            _from[ship] = fromPolar;
            _to[ship] = to;
            _elapsed[ship] = 0f;
            _duration[ship] = MathF.Max(1e-3f, Polar.PathLength(fromPolar, to) / _speed[ship]);
        }

        private void StepTrip(int ship, float dt, Vector3[] positions)
        {
            _elapsed[ship] += dt;
            if (_elapsed[ship] < _duration[ship])
            {
                positions[ship] = Polar.Lerp(_from[ship], _to[ship], _elapsed[ship] / _duration[ship]);
                return;
            }

            positions[ship] = Polar.ToWorld(_to[ship]);
            var lane = _lane[ship];
            if (lane >= 0 && WantsLaneShips() && TryInsert(lane, _distance[ship], ship))
            {
                _mode[ship] = OnLane;
                LaneShipCount++;
                positions[ship] = _lanes[lane].PositionAt(_distance[ship]);
                return;
            }

            StartTrip(ship, _to[ship]);
        }

        private bool TryInsert(int lane, float distance, int ship)
        {
            var order = _laneOrder[lane];
            var length = _lanes[lane].Length;
            var need = _config.MinGap + GapMargin;
            if (order.Count == 0)
            {
                order.Add(ship);
                return true;
            }

            for (var k = 0; k < order.Count; k++)
            {
                var behind = order[k];
                var leader = order[(k + 1) % order.Count];
                var span = order.Count == 1 ? length : _lanes[lane].Wrap(_distance[leader] - _distance[behind]);
                var back = _lanes[lane].Wrap(distance - _distance[behind]);
                if (back >= span)
                {
                    continue;
                }

                if (back < need || span - back < need)
                {
                    return false;
                }

                order.Insert(k + 1, ship);
                return true;
            }

            return false;
        }

        private float GapToLeader(int lane, int k)
        {
            var order = _laneOrder[lane];
            var self = order[k];
            var leader = order[(k + 1) % order.Count];
            return _lanes[lane].Wrap(_distance[leader] - _distance[self]);
        }

        private void StepLane(int lane, float dt, Vector3[] positions)
        {
            var order = _laneOrder[lane];
            if (order.Count == 0)
            {
                return;
            }

            if (_scratch.Length < order.Count)
            {
                _scratch = new float[order.Count * 2];
            }

            // Speeds come from the gaps before anyone moves, so the update order does not matter.
            for (var k = 0; k < order.Count; k++)
            {
                var speed = _speed[order[k]];
                if (order.Count > 1)
                {
                    var allowed = (GapToLeader(lane, k) - _config.MinGap - GapMargin) / dt;
                    speed = MathF.Min(speed, MathF.Max(0f, allowed));
                }

                _scratch[k] = speed * dt;
            }

            for (var k = 0; k < order.Count; k++)
            {
                var ship = order[k];
                _distance[ship] = _lanes[lane].Wrap(_distance[ship] + _scratch[k]);
                positions[ship] = _lanes[lane].PositionAt(_distance[ship]);
            }
        }
    }
}
