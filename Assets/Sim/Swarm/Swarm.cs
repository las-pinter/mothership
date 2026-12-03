using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The civilian swarm: lane ships that keep a gap to the ship ahead, and trip ships that fly
    /// point to point around the mothership. Data is held as arrays indexed by ship; ships
    /// 0..LaneShipCount-1 ride lanes, the rest fly trips. Step() advances one fixed tick.
    /// </summary>
    public sealed class Swarm
    {
        // Lane ships stop this far short of the minimum gap, so float rounding never takes them below it.
        private const float GapMargin = 0.05f;

        private readonly SwarmConfig _config;
        private readonly SimRandom _random;
        private readonly float _dt;

        // Lane ships.
        private readonly List<Lane> _lanes;
        private readonly int[][] _laneOrder;     // per lane: ship ids, each one's leader is the next entry
        private readonly int[] _laneOf;          // per ship: lane index, or -1 for a trip ship
        private readonly float[] _laneDistance;  // per ship: distance along its lane
        private readonly float[] _desiredSpeed;  // per ship
        private float[] _scratch = Array.Empty<float>();

        // Trip ships, in polar form around the mothership (angle, radius, height).
        private readonly Vector3[] _tripFrom;
        private readonly Vector3[] _tripTo;
        private readonly float[] _tripElapsed;
        private readonly float[] _tripDuration;

        public Swarm(SwarmConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            config.Validate();
            _random = new SimRandom(config.Seed);
            _dt = config.StepSeconds;

            Count = config.ShipCount;
            TripShipCount = (int)MathF.Round(config.ShipCount * config.TripShare);
            LaneShipCount = Count - TripShipCount;

            Positions = new Vector3[Count];
            PreviousPositions = new Vector3[Count];
            Sizes = new float[Count];
            Travelled = new float[Count];
            _laneOf = new int[Count];
            _laneDistance = new float[Count];
            _desiredSpeed = new float[Count];
            _tripFrom = new Vector3[Count];
            _tripTo = new Vector3[Count];
            _tripElapsed = new float[Count];
            _tripDuration = new float[Count];

            for (var ship = 0; ship < Count; ship++)
            {
                Sizes[ship] = _random.Range(config.MinShipSize, config.MaxShipSize);
                _desiredSpeed[ship] = _random.Range(config.MinSpeed, config.MaxSpeed);
                _laneOf[ship] = -1;
            }

            _lanes = LaneGenerator.Generate(config, _random);
            _laneOrder = PlaceLaneShips();
            PlaceTripShips();
            Array.Copy(Positions, PreviousPositions, Count);
        }

        public int Count { get; }
        public int LaneShipCount { get; }
        public int TripShipCount { get; }
        public long Tick { get; private set; }
        public IReadOnlyList<Lane> Lanes => _lanes;

        /// <summary>Positions after the last step. Read-only by convention.</summary>
        public Vector3[] Positions { get; }

        /// <summary>Positions before the last step, for interpolation.</summary>
        public Vector3[] PreviousPositions { get; }

        public float[] Sizes { get; }

        /// <summary>Total distance each ship has moved since the start.</summary>
        public float[] Travelled { get; }

        public bool IsTripShip(int ship) => _laneOf[ship] < 0;
        public float TripElapsed(int ship) => _tripElapsed[ship];
        public float TripExpected(int ship) => _tripDuration[ship];

        public void Step()
        {
            Array.Copy(Positions, PreviousPositions, Count);
            for (var lane = 0; lane < _lanes.Count; lane++)
            {
                StepLane(lane);
            }

            for (var ship = LaneShipCount; ship < Count; ship++)
            {
                StepTrip(ship);
            }

            for (var ship = 0; ship < Count; ship++)
            {
                Travelled[ship] += Vector3.Distance(PreviousPositions[ship], Positions[ship]);
            }

            Tick++;
        }

        /// <summary>The smallest distance between a lane ship and the ship ahead of it, over all lanes.</summary>
        public float MinLaneGap()
        {
            var min = float.PositiveInfinity;
            for (var lane = 0; lane < _lanes.Count; lane++)
            {
                var order = _laneOrder[lane];
                if (order.Length < 2)
                {
                    continue;
                }

                for (var k = 0; k < order.Length; k++)
                {
                    min = MathF.Min(min, GapToLeader(lane, k));
                }
            }

            return min;
        }

        private int[][] PlaceLaneShips()
        {
            var counts = SplitByLength(LaneShipCount);
            var order = new int[_lanes.Count][];
            var ship = 0;
            for (var lane = 0; lane < _lanes.Count; lane++)
            {
                var length = _lanes[lane].Length;
                if (counts[lane] * _config.MinGap > length)
                {
                    throw new ArgumentException(
                        $"Lane {lane} is {length:F0} m long and cannot hold {counts[lane]} ships {_config.MinGap} m apart.");
                }

                order[lane] = new int[counts[lane]];
                var spacing = counts[lane] > 0 ? length / counts[lane] : 0f;
                for (var k = 0; k < counts[lane]; k++, ship++)
                {
                    order[lane][k] = ship;
                    _laneOf[ship] = lane;
                    _laneDistance[ship] = k * spacing;
                    Positions[ship] = _lanes[lane].PositionAt(_laneDistance[ship]);
                }
            }

            return order;
        }

        /// <summary>Splits ships over lanes in proportion to lane length (largest remainder, stable order).</summary>
        private int[] SplitByLength(int ships)
        {
            var total = 0f;
            foreach (var lane in _lanes)
            {
                total += lane.Length;
            }

            var counts = new int[_lanes.Count];
            var remainders = new float[_lanes.Count];
            var assigned = 0;
            for (var i = 0; i < _lanes.Count; i++)
            {
                var exact = ships * _lanes[i].Length / total;
                counts[i] = (int)MathF.Floor(exact);
                remainders[i] = exact - counts[i];
                assigned += counts[i];
            }

            for (; assigned < ships; assigned++)
            {
                var best = 0;
                for (var i = 1; i < remainders.Length; i++)
                {
                    if (remainders[i] > remainders[best])
                    {
                        best = i;
                    }
                }

                counts[best]++;
                remainders[best] = -1f;
            }

            return counts;
        }

        private float GapToLeader(int lane, int k)
        {
            var order = _laneOrder[lane];
            var self = order[k];
            var leader = order[(k + 1) % order.Length];
            return _lanes[lane].Wrap(_laneDistance[leader] - _laneDistance[self]);
        }

        private void StepLane(int lane)
        {
            var order = _laneOrder[lane];
            if (order.Length == 0)
            {
                return;
            }

            if (_scratch.Length < order.Length)
            {
                _scratch = new float[order.Length];
            }

            // Speeds come from the gaps before anyone moves, so the update order does not matter.
            for (var k = 0; k < order.Length; k++)
            {
                var ship = order[k];
                var speed = _desiredSpeed[ship];
                if (order.Length > 1)
                {
                    var allowed = (GapToLeader(lane, k) - _config.MinGap - GapMargin) / _dt;
                    speed = MathF.Min(speed, MathF.Max(0f, allowed));
                }

                _scratch[k] = speed * _dt;
            }

            for (var k = 0; k < order.Length; k++)
            {
                var ship = order[k];
                _laneDistance[ship] = _lanes[lane].Wrap(_laneDistance[ship] + _scratch[k]);
                Positions[ship] = _lanes[lane].PositionAt(_laneDistance[ship]);
            }
        }

        private void PlaceTripShips()
        {
            for (var ship = LaneShipCount; ship < Count; ship++)
            {
                var start = RandomPolar();
                Positions[ship] = FromPolar(start);
                StartTrip(ship, start);
                // Spread the swarm: start each ship part way into its first trip.
                _tripElapsed[ship] = _random.Range(0f, _tripDuration[ship]);
                Positions[ship] = TripPosition(ship);
            }
        }

        private void StartTrip(int ship, Vector3 from)
        {
            var to = RandomPolar();
            _tripFrom[ship] = from;
            _tripTo[ship] = to;
            _tripElapsed[ship] = 0f;

            var deltaAngle = ShortestAngle(from.X, to.X);
            var meanRadius = 0.5f * (from.Y + to.Y);
            var arc = deltaAngle * meanRadius;
            var dr = to.Y - from.Y;
            var dh = to.Z - from.Z;
            var length = MathF.Sqrt(arc * arc + dr * dr + dh * dh);
            _tripDuration[ship] = MathF.Max(_dt, length / _desiredSpeed[ship]);
        }

        private void StepTrip(int ship)
        {
            _tripElapsed[ship] += _dt;
            if (_tripElapsed[ship] >= _tripDuration[ship])
            {
                Positions[ship] = FromPolar(_tripTo[ship]);
                StartTrip(ship, _tripTo[ship]);
                return;
            }

            Positions[ship] = TripPosition(ship);
        }

        private Vector3 TripPosition(int ship)
        {
            var t = _tripElapsed[ship] / _tripDuration[ship];
            var from = _tripFrom[ship];
            var to = _tripTo[ship];
            var angle = from.X + ShortestAngle(from.X, to.X) * t;
            var radius = from.Y + (to.Y - from.Y) * t;
            var height = from.Z + (to.Z - from.Z) * t;
            return FromPolar(new Vector3(angle, radius, height));
        }

        /// <summary>A random point in polar form: X = angle (radians), Y = radius, Z = height.</summary>
        private Vector3 RandomPolar()
        {
            var limit = 0.8f * _config.HeightBand;
            return new Vector3(
                _random.Range(0f, 2f * MathF.PI),
                _random.Range(_config.TripMinRadius, _config.TripMaxRadius),
                _random.Range(-limit, limit));
        }

        private static Vector3 FromPolar(Vector3 polar)
        {
            return new Vector3(MathF.Cos(polar.X) * polar.Y, polar.Z, MathF.Sin(polar.X) * polar.Y);
        }

        private static float ShortestAngle(float from, float to)
        {
            var delta = (to - from) % (2f * MathF.PI);
            if (delta > MathF.PI)
            {
                delta -= 2f * MathF.PI;
            }
            else if (delta < -MathF.PI)
            {
                delta += 2f * MathF.PI;
            }

            return delta;
        }
    }
}
