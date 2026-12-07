using System;

namespace Mothership.Sim
{
    /// <summary>
    /// Hull HP of civilians (by size, from the config). Only civilians outside take damage. A destroyed civilian is
    /// lost from the population and a newcomer takes its slot; one already marked as crew counts as crew taken, as it
    /// would have when it landed. A maintenance ship on its way to a destroyed ship turns back.
    /// </summary>
    public sealed partial class Hub
    {
        private readonly float[] _hp;
        private int _lost;

        public float HpOf(int ship) => _hp[ship];

        /// <summary>Damages a civilian outside. Returns true when this hit destroys it.</summary>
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

            var at = Positions[ship];
            _bays.Cancel(ship);
            TargetLost(ship);
            if (_crewOnLanding[ship])
            {
                Retire(ship); // already counted as crew
            }
            else
            {
                if (_role[ship] != CivilianRole.Jobless)
                {
                    _needsRebalance = true; // a job opens for someone else
                }

                _role[ship] = CivilianRole.Jobless;
                _registry.Cancel(ship);
                _state[ship] = CivilianState.Lost;
                _targetKind[ship] = TargetNone;
                _lost++;
            }

            _world.ReportDestroyed(new Destruction(BodyKind.Civilian, ship, at));
            return true;
        }

        /// <summary>A ship with this registry id was destroyed: maintenance ships on their way to it turn back.</summary>
        internal void TargetLost(int registryId)
        {
            foreach (var m in _maintenance)
            {
                if (m.Target != registryId)
                {
                    continue;
                }

                m.Target = -1; // a ship still inside goes straight back in when it launches
                if (m.State == MaintenanceState.Outbound || m.State == MaintenanceState.Refuelling)
                {
                    MaintenanceGoLand(BayShipId(m));
                }
            }

            if (registryId < Capacity)
            {
                _rescuer[registryId] = -1;
            }
        }

        /// <summary>A lost civilian's slot for a newcomer. <see cref="NewCivilian"/> sets size, speed, fuel, HP, dock, rescuer
        /// and role; the caller sets state, position and timer; <see cref="Damage"/> already cleared the registry, bays and
        /// target. A new per-civilian field must be reset in one of these places.</summary>
        private int TakeLostSlot()
        {
            var ship = Array.IndexOf(_state, CivilianState.Lost, 0, Count);
            if (ship < 0)
            {
                throw new InvalidOperationException("The lost count says a slot is free, but none is.");
            }

            _lost--;
            return ship;
        }
    }
}
