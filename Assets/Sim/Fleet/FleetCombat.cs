using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Stances and the Attack order. An armed ship outside fights one enemy at a time
    /// (<see cref="PlayerShipState.Engaging"/>): it closes to <see cref="HubConfig.StandoffShare"/> of its shortest weapon
    /// range, at the enemy's height, and a ship with a forward gun turns to face it. A ship that holds position (in its
    /// parade slot or anywhere), patrols, guards or escorts starts a fight by its stance: Aggressive with the nearest
    /// enemy within <see cref="HubConfig.AggressiveSight"/>, Defensive with the nearest in weapon range, Passive never. A
    /// ship on a move (to a point or to its parade slot), docking or at a job does not stop to fight. A Defensive fight stays within
    /// <see cref="HubConfig.DefensiveChase"/> of where it began and ends when the enemy gets out of reach from there; an
    /// Aggressive one ends when the enemy leaves its sight. An Attack order works in every stance and chases with no limit.
    /// After a kill the stance picks the next enemy; with none, the ship goes back to its parade slot, its mission, or the
    /// point where the fight began (a plain move's destination). Any order but a stance or formation change ends a fight.
    /// A destroyed enemy's number can be taken by a new enemy before the ship notices; the ship then fights that one.
    /// </summary>
    public sealed partial class Fleet
    {
        private readonly Stance[] _stance;
        private readonly int[] _engaged;
        private readonly bool[] _ordered;
        private readonly Vector3[] _anchor;
        private readonly RunPhase[] _run;

        public Stance StanceOf(int ship) => _stance[ship];

        /// <summary>The enemy the ship fights, or -1.</summary>
        public int EngagedOf(int ship) => _engaged[ship];

        /// <summary>A Passive ship fires only at the target of an Attack order.</summary>
        internal bool HoldsFire(int ship) => _stance[ship] == Stance.Passive && !_ordered[ship];

        /// <summary>Queues a stance change. Passive ends a fight that was not ordered.</summary>
        public void SetStance(IReadOnlyList<int> ships, Stance stance)
        {
            Queue(new PendingOrder { Kind = OrderKind.Stance, Stance = stance }, ships);
        }

        /// <summary>Queues an attack on an enemy. Armed ships outside take it (docking ones turn back); ships inside,
        /// landing, berthed or unarmed ignore it.</summary>
        public void Attack(IReadOnlyList<int> ships, int enemy)
        {
            if (enemy < 0 || enemy >= _world.Enemies.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(enemy), enemy, "No such enemy.");
            }

            Queue(new PendingOrder { Kind = OrderKind.Attack, Target = enemy }, ships);
        }

        private void ApplyStance(int ship, Stance stance)
        {
            _stance[ship] = stance;
            if (stance == Stance.Passive && _state[ship] == PlayerShipState.Engaging && !_ordered[ship])
            {
                EndFight(ship);
            }
        }

        private void ApplyAttack(int ship, int enemy)
        {
            if (!CanTakeOrders(ship) || !_class[ship].Armed || !_world.Enemies.IsVisible(enemy))
            {
                return;
            }

            switch (_state[ship])
            {
                case PlayerShipState.Idle:
                case PlayerShipState.Moving:
                case PlayerShipState.Following:
                case PlayerShipState.Engaging:
                case PlayerShipState.Inbound:
                case PlayerShipState.LandingLine:
                case PlayerShipState.Queued:
                    break;
                default:
                    return; // inside, landing, berthed or at a job
            }

            var id = RegistryId(ship);
            _world.Bays.Cancel(id);
            if (_trip[ship] == TripFacility)
            {
                _world.Facilities.Cancel(id);
                _trip[ship] = TripNone;
            }

            _wantsDock[ship] = false;
            _hasGoal[ship] = false;
            StartFight(ship, enemy, ordered: true);
        }

        /// <summary>Armed ships free to fight look for an enemy by their stance, each about every
        /// <see cref="HubConfig.RetargetSeconds"/>, staggered by number.</summary>
        private void LookForEnemies()
        {
            if (_world.Enemies.Alive == 0)
            {
                return;
            }

            var period = Math.Max(1, (int)MathF.Round(_config.RetargetSeconds / _dt));
            for (var ship = 0; ship < Count; ship++)
            {
                if ((_world.Tick + ship) % period != 0 || !FreeToFight(ship))
                {
                    continue;
                }

                var enemy = Nearest(ship, Positions[ship]);
                if (enemy >= 0)
                {
                    StartFight(ship, enemy, ordered: false);
                }
            }
        }

        private bool FreeToFight(int ship)
        {
            if (!_class[ship].Armed || _stance[ship] == Stance.Passive || _wantsDock[ship] || _trip[ship] != TripNone)
            {
                return false;
            }

            switch (_state[ship])
            {
                case PlayerShipState.Idle:
                    return true;
                case PlayerShipState.Moving:
                case PlayerShipState.Following:
                    return _mission[ship] == ShipMission.Patrol || _mission[ship] == ShipMission.Guard
                        || _mission[ship] == ShipMission.Escort;
                default:
                    return false;
            }
        }

        /// <summary>The nearest enemy the ship's stance lets it fight, for a fight anchored at the point; -1 for none.</summary>
        private int Nearest(int ship, Vector3 anchor)
        {
            var best = -1;
            var bestDistance = float.PositiveInfinity;
            var enemies = _world.Enemies;
            for (var enemy = 0; enemy < enemies.Count; enemy++)
            {
                if (!enemies.IsVisible(enemy) || !InReach(ship, anchor, enemies.Positions[enemy], ordered: false))
                {
                    continue;
                }

                var d = Vector3.DistanceSquared(Positions[ship], enemies.Positions[enemy]);
                if (d < bestDistance)
                {
                    best = enemy;
                    bestDistance = d;
                }
            }

            return best;
        }

        /// <summary>Whether the stance still lets the ship fight an enemy at this point.</summary>
        private bool InReach(int ship, Vector3 anchor, Vector3 enemy, bool ordered)
        {
            if (ordered)
            {
                return true;
            }

            switch (_stance[ship])
            {
                case Stance.Aggressive:
                    return Vector3.Distance(Positions[ship], enemy) <= _config.AggressiveSight;
                case Stance.Defensive:
                    var range = _class[ship].LongestRange;
                    return Vector3.Distance(Positions[ship], enemy) <= range
                        || (_state[ship] == PlayerShipState.Engaging && Vector3.Distance(anchor, enemy) <= _config.DefensiveChase + range);
                default:
                    return false;
            }
        }

        /// <summary>A fighting ship with a forward gun flies attack runs once its target is within half again the run
        /// distance; further out it closes in like any ship.</summary>
        private bool FliesRuns(int ship) =>
            _state[ship] == PlayerShipState.Engaging && _class[ship].AimsWithHull
            && Vector3.Distance(Positions[ship], _world.Enemies.Positions[_engaged[ship]]) <= 1.5f * _config.AttackRunDistance;

        private void StartFight(int ship, int enemy, bool ordered)
        {
            if (_state[ship] != PlayerShipState.Engaging)
            {
                _run[ship] = RunPhase.In;

                // A plain move comes back to its destination; anything else to where the fight began.
                var plainMove = _state[ship] == PlayerShipState.Moving && _mission[ship] == ShipMission.None && !InParade(ship);
                _anchor[ship] = plainMove ? _routeGoal[ship] : Positions[ship];
            }

            _engaged[ship] = enemy;
            _ordered[ship] = ordered;
            _avoid[ship] = _steer[ship] = Vector3.Zero;
            _routeGoal[ship] = new Vector3(float.NaN); // no chase route yet
            _state[ship] = PlayerShipState.Engaging;
        }

        private void StepFight(int ship)
        {
            var enemies = _world.Enemies;
            var enemy = _engaged[ship];
            if (!enemies.IsVisible(enemy) || !InReach(ship, _anchor[ship], enemies.Positions[enemy], _ordered[ship]))
            {
                _ordered[ship] = false; // the ordered target is gone: the stance decides from here
                enemy = Nearest(ship, _anchor[ship]);
                if (enemy < 0)
                {
                    EndFight(ship);
                    return;
                }

                _engaged[ship] = enemy;
            }

            var target = enemies.Positions[enemy];
            if (FliesRuns(ship))
            {
                var defensive = !_ordered[ship] && _stance[ship] == Stance.Defensive;
                var before = Positions[ship];
                Positions[ship] = OutOfWrecks(ship, AttackRun.Step(before, ref _heading[ship], ref _run[ship], target,
                    _class[ship].Speed, _dt, _config.AttackRun, _world.Footprint,
                    defensive ? _anchor[ship] : (Vector3?)null, _config.DefensiveChase));
                Burn(ship);
                return;
            }

            var standoff = _config.StandoffShare * _class[ship].ShortestRange;
            if (Vector3.Distance(Positions[ship], target) <= standoff)
            {
                return; // close enough: hold and fire
            }

            var away = Positions[ship] - target;
            away.Y = 0f;
            var goal = target + (away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : Vector3.UnitX) * standoff;
            if (!_ordered[ship] && _stance[ship] == Stance.Defensive)
            {
                var leash = goal - _anchor[ship];
                if (leash.Length() > _config.DefensiveChase)
                {
                    goal = _anchor[ship] + Vector3.Normalize(leash) * _config.DefensiveChase;
                }
            }

            if (Vector3.DistanceSquared(Positions[ship], goal) > 1e-6f)
            {
                Pursue(ship, goal);
            }
        }

        /// <summary>No enemy left to fight: back to the parade slot, the mission, or the anchor.</summary>
        private void EndFight(int ship)
        {
            _engaged[ship] = -1;
            _ordered[ship] = false;
            _state[ship] = PlayerShipState.Idle;
            if (InParade(ship))
            {
                FlyTo(ship, _paradeSlot[ship]);
            }
            else if (_mission[ship] != ShipMission.None)
            {
                StartMission(ship);
            }
            else if (Vector3.DistanceSquared(Positions[ship], _anchor[ship]) > 1f)
            {
                FlyTo(ship, _anchor[ship]);
            }
        }

        /// <summary>An order, a mission change or running dry ends the fight where the ship is; the caller decides
        /// what it does next.</summary>
        private void DropFight(int ship)
        {
            _engaged[ship] = -1;
            _ordered[ship] = false;
            if (_state[ship] == PlayerShipState.Engaging)
            {
                _state[ship] = PlayerShipState.Idle;
            }
        }
    }
}
