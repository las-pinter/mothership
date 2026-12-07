using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Whose crew a pod carries.</summary>
    public enum PodSide : byte
    {
        Player,
        Enemy,

        /// <summary>A destroyed civilian's pod: decoration only.</summary>
        Civilian,
    }

    public enum PodState : byte
    {
        /// <summary>Landed, destroyed or never used; its number is reused.</summary>
        Gone,
        Flying,

        /// <summary>Out of fuel: a player pod waits for a maintenance ship, an enemy pod for capture.</summary>
        Stranded,
    }

    /// <summary>
    /// Escape pods. A destroyed player or enemy ship's crew escape one by one with a seeded chance; with anyone out, one
    /// pod launches where it died. Player pods fly to the nearest bay and their crew rejoin the population; dry ones
    /// wait for a maintenance ship. Enemy pods fly away from the mothership until dry. A destroyed civilian always
    /// launches a civilian pod: decoration that flies home, never runs dry and cannot be hit. Player and enemy pods
    /// can be shot down, losing their crew. A tanker collects a dry player or enemy pod: a player pod's crew rejoin
    /// the population, an enemy pod's crew become captured crew. Pods use no bay slots. Numbers: <see cref="HubConfig"/>.
    /// </summary>
    public sealed class Pods
    {
        /// <summary>A pod's hit sphere radius, in metres.</summary>
        public const float Radius = 4f;

        private readonly World _world;
        private readonly HubConfig _config;
        private readonly SimRandom _random;
        private readonly float _dt;
        private readonly PodSide[] _side;
        private readonly PodState[] _state;
        private readonly int[] _crew;
        private readonly float[] _hp;
        private readonly float[] _fuel;
        private readonly int[] _rescuer;
        private readonly int[] _collector;
        private readonly FlightPath[] _route;
        private readonly Vector3[] _steer;
        private int _gone;

        internal Pods(World world, HubConfig config)
        {
            _world = world;
            _config = config;
            _random = new SimRandom(config.Seed ^ 0x5EED0F0D5UL);
            _dt = config.StepSeconds;
            var capacity = config.MaxPods;
            Positions = new Vector3[capacity];
            PreviousPositions = new Vector3[capacity];
            _side = new PodSide[capacity];
            _state = new PodState[capacity];
            _crew = new int[capacity];
            _hp = new float[capacity];
            _fuel = new float[capacity];
            _rescuer = new int[capacity];
            _collector = new int[capacity];
            _route = new FlightPath[capacity];
            _steer = new Vector3[capacity];
        }

        /// <summary>Pod numbers in use, gone ones included: 0..Count-1.</summary>
        public int Count { get; private set; }

        /// <summary>Pods out in space (flying or stranded).</summary>
        public int Alive => Count - _gone;

        public Vector3[] Positions { get; }
        public Vector3[] PreviousPositions { get; }

        public PodSide SideOf(int pod) => _side[pod];
        public PodState StateOf(int pod) => _state[pod];
        public int CrewOf(int pod) => _crew[pod];
        public float HpOf(int pod) => _hp[pod];

        /// <summary>Fuel left, 0..1 (civilian pods stay full).</summary>
        public float FuelOf(int pod) => _fuel[pod];

        public bool IsVisible(int pod) => _state[pod] != PodState.Gone;

        /// <summary>Crew of dry enemy pods collected by tankers.</summary>
        public int CapturedCrew { get; private set; }

        /// <summary>The maintenance ship id on its way to this stranded pod, or -1.</summary>
        public int RescuerOf(int pod) => _rescuer[pod];

        /// <summary>The tanker (fleet ship number) on its way to collect this pod, or -1.</summary>
        public int CollectorOf(int pod) => _collector[pod];

        /// <summary>The pod's id as a maintenance target (from the world's pod base up).</summary>
        internal int TargetId(int pod) => _world.PodBase + pod;

        /// <summary>A ship of this class was destroyed here: its escaped crew launch a pod.</summary>
        internal void Escape(PodSide side, int crew, Vector3 at)
        {
            var escaped = 0;
            for (var i = 0; i < crew; i++)
            {
                if (_random.NextFloat() < _config.EscapeChance)
                {
                    escaped++;
                }
            }

            if (escaped > 0)
            {
                Launch(side, escaped, at);
            }
        }

        /// <summary>A destroyed civilian's decorative pod.</summary>
        internal void CivilianEscape(Vector3 at) => Launch(PodSide.Civilian, 1, at);

        private void Launch(PodSide side, int crew, Vector3 at)
        {
            if (Alive >= _config.MaxPods && (side == PodSide.Civilian || !MakeRoom(side)))
            {
                return;
            }

            int pod;
            if (_gone > 0)
            {
                pod = Array.IndexOf(_state, PodState.Gone, 0, Count); // the lowest free number, for determinism
                _gone--;
            }
            else
            {
                pod = Count++;
            }

            _side[pod] = side;
            _crew[pod] = crew;
            _hp[pod] = _config.PodHp;
            _fuel[pod] = 1f;
            _rescuer[pod] = -1;
            _collector[pod] = -1;
            _state[pod] = PodState.Flying;
            Positions[pod] = PreviousPositions[pod] = at;
            PlanFlight(pod);
        }

        /// <summary>The cap is reached and a crewed pod must launch: the lowest-numbered civilian pod goes first (it is
        /// decoration), then, for a player pod, the lowest-numbered stranded enemy pod (its crew is lost). False when
        /// neither exists.</summary>
        private bool MakeRoom(PodSide side)
        {
            var drop = First(pod => _side[pod] == PodSide.Civilian);
            if (drop < 0 && side == PodSide.Player)
            {
                drop = First(pod => _side[pod] == PodSide.Enemy && _state[pod] == PodState.Stranded);
            }

            if (drop < 0)
            {
                return false;
            }

            Remove(drop);
            return true;
        }

        /// <summary>The lowest-numbered pod out in space that matches, or -1.</summary>
        private int First(Func<int, bool> match)
        {
            for (var pod = 0; pod < Count; pod++)
            {
                if (_state[pod] != PodState.Gone && match(pod))
                {
                    return pod;
                }
            }

            return -1;
        }

        /// <summary>Removes every pod of the side at once (the sandbox's Clear enemies takes the enemy pods along). A
        /// tanker or maintenance ship on its way to one turns back.</summary>
        public void ClearSide(PodSide side)
        {
            for (var pod = 0; pod < Count; pod++)
            {
                if (_state[pod] != PodState.Gone && _side[pod] == side)
                {
                    Remove(pod);
                }
            }
        }

        /// <summary>Damages a player or enemy pod. Returns true when this hit destroys it (its crew is lost).</summary>
        public bool Damage(int pod, float amount)
        {
            World.RequireDamage(amount);
            if (pod < 0 || pod >= Count) throw new ArgumentOutOfRangeException(nameof(pod), pod, "No such pod.");
            if (!IsVisible(pod) || _side[pod] == PodSide.Civilian)
            {
                return false;
            }

            _hp[pod] = Math.Max(0f, _hp[pod] - amount);
            if (_hp[pod] > 0f)
            {
                return false;
            }

            var at = Positions[pod];
            Remove(pod);
            _world.ReportDestroyed(new Destruction(BodyKind.Pod, pod, at));
            return true;
        }

        internal void BeginStep() => Array.Copy(Positions, PreviousPositions, Count);

        internal void Step()
        {
            for (var pod = 0; pod < Count; pod++)
            {
                if (_state[pod] != PodState.Flying)
                {
                    continue;
                }

                Positions[pod] = _world.Wrecks.Steer(Positions[pod], _route[pod].Advance(_dt), Radius, _config.PodSpeed, _dt, ref _steer[pod]);
                if (_route[pod].Done && _side[pod] != PodSide.Enemy)
                {
                    Arrive(pod); // home, even if this last step emptied the tank
                    continue;
                }

                if (_side[pod] != PodSide.Civilian)
                {
                    _fuel[pod] -= _dt * _config.PodSpeed / _config.PodRange;
                    if (_fuel[pod] <= 0f)
                    {
                        _fuel[pod] = 0f;
                        _state[pod] = PodState.Stranded;
                    }
                }
            }
        }

        /// <summary>A stranded player pod that no maintenance ship or tanker serves yet.</summary>
        internal bool NeedsRescue(int pod) =>
            _state[pod] == PodState.Stranded && _side[pod] == PodSide.Player && _rescuer[pod] < 0 && _collector[pod] < 0;

        /// <summary>A dry player or enemy pod that no tanker collects yet. A tanker on an order may also take one a
        /// maintenance ship is on its way to (that ship then turns back); an idle one leaves it.</summary>
        internal bool CanCollect(int pod, bool ordered) =>
            pod >= 0 && pod < Count && _state[pod] == PodState.Stranded && _side[pod] != PodSide.Civilian
            && _collector[pod] < 0 && (ordered || _rescuer[pod] < 0);

        /// <summary>Any pod an idle tanker could collect.</summary>
        internal bool AnyToCollect()
        {
            for (var pod = 0; pod < Count; pod++)
            {
                if (CanCollect(pod, ordered: false))
                {
                    return true;
                }
            }

            return false;
        }

        internal void SetCollector(int pod, int tanker) => _collector[pod] = tanker;

        internal void ClearCollector(int pod, int tanker)
        {
            if (pod >= 0 && pod < Count && _collector[pod] == tanker)
            {
                _collector[pod] = -1;
            }
        }

        /// <summary>The tanker reached its dry pod and takes the crew aboard: a player pod's crew rejoin the population,
        /// an enemy pod's crew are captured. False when the pod is no longer this tanker's to collect.</summary>
        internal bool Collected(int pod, int tanker)
        {
            if (pod < 0 || pod >= Count || _collector[pod] != tanker || _state[pod] != PodState.Stranded)
            {
                return false;
            }

            if (_side[pod] == PodSide.Player)
            {
                _world.Hub.ReturnCrew(_crew[pod]);
            }
            else
            {
                CapturedCrew += _crew[pod];
            }

            Remove(pod);
            return true;
        }

        internal void SetRescuer(int pod, int maintenanceId) => _rescuer[pod] = maintenanceId;

        internal void ClearRescuer(int pod, int maintenanceId)
        {
            if (_rescuer[pod] == maintenanceId)
            {
                _rescuer[pod] = -1;
            }
        }

        /// <summary>The maintenance ship refuelled the pod: it flies home again.</summary>
        internal void Rescued(int pod, int maintenanceId)
        {
            if (_rescuer[pod] != maintenanceId || _state[pod] != PodState.Stranded)
            {
                return;
            }

            _rescuer[pod] = -1;
            _fuel[pod] = 1f;
            _state[pod] = PodState.Flying;
            PlanFlight(pod);
        }

        /// <summary>Player and civilian pods to the nearest bay's approach (or hold until there is one); enemy pods
        /// straight out from the mothership, further than their fuel reaches.</summary>
        private void PlanFlight(int pod)
        {
            var at = Positions[pod];
            _steer[pod] = Vector3.Zero; // the route starts where the pod is, offset included
            if (_side[pod] == PodSide.Enemy)
            {
                var away = new Vector3(at.X, 0f, at.Z);
                away = away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : Vector3.UnitX;
                _route[pod] = FlightPath.Plan(at, at + away * (2f * _config.PodRange), Array.Empty<Vector2>(), _config.PodSpeed);
                return;
            }

            var best = -1;
            var bestDistance = float.PositiveInfinity;
            var bays = _world.Bays.Bays;
            for (var i = 0; i < bays.Count; i++)
            {
                var d = Vector3.DistanceSquared(at, _world.BayLineSpot(bays[i].Id, 0));
                if (d < bestDistance)
                {
                    best = bays[i].Id;
                    bestDistance = d;
                }
            }

            var goal = best >= 0 ? _world.BayLineSpot(best, 0) : at;
            _route[pod] = FlightPath.Plan(at, goal, _world.Footprint, _config.PodSpeed);
        }

        /// <summary>At the bay's approach: taken in. A player pod's crew rejoin the population; with no bay yet, it
        /// looks again.</summary>
        private void Arrive(int pod)
        {
            if (_world.Bays.Bays.Count == 0)
            {
                PlanFlight(pod);
                return;
            }

            if (_side[pod] == PodSide.Player)
            {
                _world.Hub.ReturnCrew(_crew[pod]);
            }

            Remove(pod);
        }

        private void Remove(int pod)
        {
            _state[pod] = PodState.Gone;
            _gone++;
            _collector[pod] = -1; // its tanker sees this and gives up
            if (_rescuer[pod] >= 0)
            {
                _rescuer[pod] = -1;
                _world.Hub.TargetLost(TargetId(pod)); // its maintenance ship turns back
            }
        }
    }
}
