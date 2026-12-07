using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Civilians under threat. A civilian outside (flying, or at a facility) with an enemy within
    /// <see cref="HubConfig.FleeRange"/> breaks off and lands at the nearest bay that takes it. While an enemy is within
    /// that range of the mothership's hull, and for <see cref="HubConfig.ShelterSeconds"/> after the last one left,
    /// docked civilians do not launch. Each civilian looks for enemies every <see cref="HubConfig.RetargetSeconds"/>
    /// (spread over the steps by its number), as often as ships pick targets; the mothership's surroundings are checked
    /// every step. Docked civilians repair (see
    /// <see cref="HubConfig.RepairShare"/>).
    /// </summary>
    public sealed partial class Hub
    {
        private readonly List<Vector3> _enemyAt = new List<Vector3>();
        private float _shelter;

        /// <summary>Docked civilians stay in: an enemy is, or was in the last <see cref="HubConfig.ShelterSeconds"/>,
        /// within <see cref="HubConfig.FleeRange"/> of the hull.</summary>
        public bool Sheltering => _shelter > 0f;

        /// <summary>Once a step, before the civilians move: where the enemies are, and whether the colony shelters.</summary>
        private void UpdateShelter()
        {
            _enemyAt.Clear();
            var enemies = _world.Enemies;
            var near = false;
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                if (!enemies.IsVisible(ship))
                {
                    continue;
                }

                var at = enemies.Positions[ship];
                _enemyAt.Add(at);
                if (!near && new Vector2(at.X, at.Z).Length() - _world.Clearance <= _config.FleeRange) // cheap test first
                {
                    near = Vector3.Distance(_world.Hull.Closest(at), at) <= _config.FleeRange;
                }
            }

            _shelter = near ? _config.ShelterSeconds : Math.Max(0f, _shelter - _dt);
        }

        /// <summary>A civilian outside with an enemy within range lands at the nearest bay that takes it.</summary>
        private void FleeIfThreatened(int ship)
        {
            if (_enemyAt.Count == 0 || (_world.Tick + ship) % LookPeriod() != 0)
            {
                return;
            }

            var state = _state[ship];
            var outside = state == CivilianState.Queued || state == CivilianState.Berthed
                || (state == CivilianState.Flying && _targetKind[ship] != TargetBay);
            if (!outside)
            {
                return;
            }

            var range = _config.FleeRange * _config.FleeRange;
            foreach (var at in _enemyAt)
            {
                if (Vector3.DistanceSquared(at, Positions[ship]) <= range)
                {
                    GoLand(ship);
                    return;
                }
            }
        }

        private int LookPeriod() => Math.Max(1, (int)MathF.Round(_config.RetargetSeconds / _dt));

        /// <summary>A docked civilian regains <see cref="HubConfig.RepairShare"/> of its full HP per second.</summary>
        private void Repair(int ship)
        {
            var max = MaxHp(_size[ship]);
            _hp[ship] = Math.Min(max, _hp[ship] + _config.RepairShare * max * _dt);
        }
    }
}
