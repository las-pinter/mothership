using System;

namespace Mothership.Sim
{
    /// <summary>
    /// Hull HP of civilians (by size, from the config). Civilians are decoration in combat: only those outside take
    /// damage, and a destroyed civilian changes nothing in the colony. It comes back docked at full HP as if it had
    /// landed (one already marked as crew retires, as it would on landing), and the destruction is reported for the
    /// look. A maintenance ship on its way to it turns back.
    /// </summary>
    public sealed partial class Hub
    {
        private readonly float[] _hp;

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
            _registry.Cancel(ship);
            TargetLost(ship);
            _hp[ship] = MaxHp(_size[ship]);
            Landed(ship);
            _world.ReportDestroyed(new Destruction(BodyKind.Civilian, ship, at));
            return true;
        }

        private float MaxHp(SizeClass size) => size == SizeClass.Small ? _config.CivilianHpSmall
            : size == SizeClass.Medium ? _config.CivilianHpMedium : _config.CivilianHpLarge;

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
    }
}
