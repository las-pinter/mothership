using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Maintenance ships: housed at maintenance docks, they fly to stranded civilians and refuel
    /// them on the spot. They are not part of the population and burn no fuel. When their dock is removed
    /// they are removed too, and the civilian they served waits for another rescuer.</summary>
    public sealed partial class Hub
    {
        private readonly List<MaintenanceShip> _maintenance = new List<MaintenanceShip>();
        private int _nextMaintenanceId;

        public enum MaintenanceState : byte
        {
            Idle,
            Outbound,
            Refuelling,
            Returning,
        }

        public int MaintenanceCount => _maintenance.Count;
        public Vector3 MaintenancePosition(int index) => _maintenance[index].Position;
        public Vector3 MaintenancePreviousPosition(int index) => _maintenance[index].Previous;
        public MaintenanceState MaintenanceStateOf(int index) => _maintenance[index].State;

        /// <summary>The maintenance ship id serving a stranded civilian, or -1.</summary>
        public int RescuerOf(int ship) => _rescuer[ship];

        private void SyncMaintenance()
        {
            for (var i = _maintenance.Count - 1; i >= 0; i--)
            {
                var m = _maintenance[i];
                if (_registry.Exists(m.Home))
                {
                    continue;
                }

                if (m.Target >= 0 && _rescuer[m.Target] == m.Id)
                {
                    _rescuer[m.Target] = -1;
                }

                _maintenance.RemoveAt(i);
            }

            foreach (var facility in _registry.Facilities)
            {
                if (facility.Def.Type != FacilityType.Maintenance)
                {
                    continue;
                }

                var housed = 0;
                foreach (var m in _maintenance)
                {
                    if (m.Home == facility.Node)
                    {
                        housed++;
                    }
                }

                for (; housed < facility.Def.MaintenanceShips; housed++)
                {
                    var m = new MaintenanceShip { Id = _nextMaintenanceId++, Home = facility.Node, Slot = housed, Target = -1 };
                    m.Position = m.Previous = ParkPosition(m);
                    _maintenance.Add(m);
                }
            }

            _maintenance.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        private void StepMaintenance()
        {
            foreach (var m in _maintenance)
            {
                m.Previous = m.Position;
            }

            Dispatch();
            foreach (var m in _maintenance)
            {
                switch (m.State)
                {
                    case MaintenanceState.Idle:
                        m.Position = ParkPosition(m);
                        break;

                    case MaintenanceState.Outbound:
                        m.Position = m.Route.Advance(_dt);
                        if (m.Route.Done)
                        {
                            m.State = MaintenanceState.Refuelling;
                            m.Timer = _registry.Get(m.Home).Def.ServiceSeconds;
                        }

                        break;

                    case MaintenanceState.Refuelling:
                        m.Timer -= _dt;
                        if (m.Timer <= 0f)
                        {
                            Refuelled(m.Target);
                            m.Target = -1;
                            m.State = MaintenanceState.Returning;
                            m.Route = Route.Plan(m.Position, ParkPosition(m), _clearance, _config.MaintenanceSpeed);
                        }

                        break;

                    case MaintenanceState.Returning:
                        m.Position = m.Route.Advance(_dt);
                        if (m.Route.Done)
                        {
                            m.State = MaintenanceState.Idle;
                        }

                        break;
                }
            }
        }

        /// <summary>Each idle maintenance ship, in id order, takes the nearest stranded civilian nobody serves.</summary>
        private void Dispatch()
        {
            if (_maintenance.Count == 0 || CountState(CivilianState.Stranded) == 0)
            {
                return;
            }

            foreach (var m in _maintenance)
            {
                if (m.State != MaintenanceState.Idle)
                {
                    continue;
                }

                var target = -1;
                var best = float.PositiveInfinity;
                for (var ship = 0; ship < Count; ship++)
                {
                    if (_state[ship] != CivilianState.Stranded || _rescuer[ship] >= 0)
                    {
                        continue;
                    }

                    var d = Vector3.DistanceSquared(m.Position, Positions[ship]);
                    if (d < best)
                    {
                        best = d;
                        target = ship;
                    }
                }

                if (target < 0)
                {
                    return; // nobody left to rescue
                }

                _rescuer[target] = m.Id;
                m.Target = target;
                m.State = MaintenanceState.Outbound;
                m.Route = Route.Plan(m.Position, Positions[target], _clearance, _config.MaintenanceSpeed);
            }
        }

        private void Refuelled(int ship)
        {
            _rescuer[ship] = -1;
            _fuel[ship] = 1f;
            _needsRebalance = true;
            Decide(ship);
        }

        private Vector3 ParkPosition(MaintenanceShip m)
        {
            var berth = _registry.Get(m.Home).Berth;
            var side = Vector3.Transform(Vector3.UnitX, berth.Rotation);
            var housed = _registry.Get(m.Home).Def.MaintenanceShips;
            return berth.Position + side * (m.Slot - 0.5f * (housed - 1)) * _config.BerthSpacing;
        }

        private sealed class MaintenanceShip
        {
            public int Id;
            public int Home;
            public int Slot;
            public MaintenanceState State;
            public Vector3 Position;
            public Vector3 Previous;
            public Route Route;
            public int Target;
            public float Timer;
        }
    }
}
