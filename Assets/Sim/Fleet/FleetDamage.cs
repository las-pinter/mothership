using System;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Hull HP of player ships. Ships outside take damage; at zero a ship is destroyed: it leaves the parade, its
    /// missions, queues and berths, ships escorting or refuelling it stop, and a rescuer on its way turns back. A
    /// destroyed ship keeps its number until a new ship takes it; the cap counts living ships. Selections and groups
    /// that still hold the number must drop it (from <see cref="World.Destroyed"/>), or they pick up the new ship.
    /// </summary>
    public sealed partial class Fleet
    {
        private readonly float[] _hp;
        private int _destroyedCount;

        /// <summary>Ships that are not destroyed.</summary>
        public int Alive => Count - _destroyedCount;

        public float HpOf(int ship) => _hp[ship];

        /// <summary>Stranded ships cannot move until refuelled, destroyed ones never again: orders and releases skip both.</summary>
        private bool CanTakeOrders(int ship) =>
            _state[ship] != PlayerShipState.Stranded && _state[ship] != PlayerShipState.Destroyed;

        /// <summary>Damages a ship outside. Returns true when this hit destroys it; a ship inside or already
        /// destroyed takes no damage.</summary>
        public bool Damage(int ship, float amount)
        {
            World.RequireDamage(amount);
            if (!IsVisible(ship))
            {
                return false;
            }

            _hp[ship] = Math.Max(0f, _hp[ship] - amount);
            if (_hp[ship] > 0f)
            {
                return false;
            }

            Destroy(ship);
            return true;
        }

        /// <summary>A ship inside the mothership, or berthed at a Dock or Platform, regains
        /// <see cref="HubConfig.RepairShare"/> of its full HP per second.</summary>
        private void Repair(int ship)
        {
            var docked = _state[ship] == PlayerShipState.Docked;
            if (!docked && _state[ship] == PlayerShipState.Berthed)
            {
                var type = _world.Facilities.Get(_world.Facilities.FacilityOf(RegistryId(ship))).Def.Type;
                docked = type == FacilityType.Dock || type == FacilityType.Platform;
            }

            if (docked)
            {
                var max = _class[ship].Hp;
                _hp[ship] = Math.Min(max, _hp[ship] + _config.RepairShare * max * _dt);
            }
        }

        private void Destroy(int ship)
        {
            ClearMission(ship);
            _world.Bays.Cancel(RegistryId(ship));
            _world.Facilities.Cancel(RegistryId(ship));
            _world.Hub.TargetLost(RegistryId(ship));
            _rescuer[ship] = -1;
            _state[ship] = PlayerShipState.Destroyed;
            _destroyedCount++;
            for (var other = 0; other < Count; other++)
            {
                if (_target[other] == ship && (_mission[other] == ShipMission.Escort || _mission[other] == ShipMission.Refuel))
                {
                    ClearMission(other); // nothing left to follow: it holds where it is
                }
            }

            _world.ReportDestroyed(new Destruction(BodyKind.Player, ship, Positions[ship]));
        }

        /// <summary>A destroyed ship's number, else the next free one, set up fresh for a new ship. Every per-ship array
        /// of the fleet must be reset here, or a reused number inherits the dead ship's values.</summary>
        private int NewShip(ShipClassDef def)
        {
            var ship = Count;
            if (_destroyedCount > 0)
            {
                ship = Array.IndexOf(_state, PlayerShipState.Destroyed, 0, Count);
                _destroyedCount--;
            }
            else
            {
                Count++;
            }

            _class[ship] = def;
            _hp[ship] = def.Hp;
            _heading[ship] = Vector3.UnitX;
            _world.Gunnery.Reset(new BodyRef(BodyKind.Player, ship));
            _fuel[ship] = 1f;
            _fuelCargo[ship] = def.FuelCargoTanks;
            _route[ship] = default;
            _goal[ship] = _offset[ship] = _rock[ship] = _routeGoal[ship] = _avoid[ship] = _steer[ship] = _push[ship] = Vector3.Zero;
            _hasGoal[ship] = _wantsDock[ship] = false;
            _formation[ship] = default;
            _mission[ship] = ShipMission.None;
            _waypoints[ship] = null;
            _waypoint[ship] = 0;
            _target[ship] = 0;
            _angle[ship] = _angularSpeed[ship] = _timer[ship] = 0f;
            _cargo[ship] = 0;
            _trip[ship] = TripNone;
            _rescuer[ship] = -1;
            _stance[ship] = Stance.Defensive;
            _engaged[ship] = -1;
            _ordered[ship] = false;
            _anchor[ship] = Vector3.Zero;
            _run[ship] = RunPhase.In;
            return ship;
        }
    }
}
