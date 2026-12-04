using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Maintenance ships: housed inside, three per maintenance dock, they launch and land only through
    /// military/utility bays. An idle one launches for the nearest stranded civilian nobody serves, refuels
    /// it on the spot and lands again. They are not part of the population and burn no fuel. When their dock is
    /// removed they are removed too, and the civilian they served waits for another rescuer.</summary>
    public sealed partial class Hub
    {
        private const SizeClass MaintenanceSize = SizeClass.Small;

        private readonly List<MaintenanceShip> _maintenance = new List<MaintenanceShip>();
        private readonly bool[] _maintenanceSlotFree;
        private int _nextMaintenanceId;

        public enum MaintenanceState : byte
        {
            /// <summary>Inside, ready.</summary>
            Docked,
            WaitingLaunch,
            Launching,
            Outbound,
            Refuelling,
            Returning,
            LandingLine,
            Landing,
        }

        public int MaintenanceCount => _maintenance.Count;
        public Vector3 MaintenancePosition(int index) => _maintenance[index].Position;
        public Vector3 MaintenancePreviousPosition(int index) => _maintenance[index].Previous;
        public MaintenanceState MaintenanceStateOf(int index) => _maintenance[index].State;
        public bool MaintenanceVisible(int index) => _maintenance[index].State >= MaintenanceState.Outbound;

        /// <summary>The maintenance ship id serving a stranded civilian, or -1.</summary>
        public int RescuerOf(int ship) => _rescuer[ship];

        private int BayShipId(MaintenanceShip m) => Capacity + m.Slot;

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

                _bays.Cancel(BayShipId(m));
                _maintenanceSlotFree[m.Slot] = true;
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
                    var slot = Array.IndexOf(_maintenanceSlotFree, true);
                    if (slot < 0)
                    {
                        break; // the configured maximum is reached
                    }

                    _maintenanceSlotFree[slot] = false;
                    _maintenance.Add(new MaintenanceShip { Id = _nextMaintenanceId++, Home = facility.Node, Slot = slot, Target = -1 });
                }
            }

            _maintenance.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        /// <summary>The maintenance ship behind a bay registry id, or null when it was removed with its dock.</summary>
        private MaintenanceShip BySlot(int bayShip)
        {
            var slot = bayShip - Capacity;
            foreach (var m in _maintenance)
            {
                if (m.Slot == slot)
                {
                    return m;
                }
            }

            return null;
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
                    case MaintenanceState.WaitingLaunch:
                        if (_bays.IsLaunching(BayShipId(m)))
                        {
                            m.State = MaintenanceState.Launching;
                        }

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
                            MaintenanceGoLand(BayShipId(m));
                        }

                        break;

                    case MaintenanceState.Returning:
                        m.Position = m.Route.Advance(_dt);
                        if (m.Route.Done)
                        {
                            if (m.HasBay)
                            {
                                _bays.ArriveLanding(BayShipId(m));
                                m.State = MaintenanceState.LandingLine;
                            }
                            else
                            {
                                MaintenanceGoLand(BayShipId(m)); // no bay yet: hold and try again
                            }
                        }

                        break;

                    case MaintenanceState.LandingLine:
                        var id = BayShipId(m);
                        if (_bays.IsLanding(id))
                        {
                            m.State = MaintenanceState.Landing;
                        }
                        else
                        {
                            m.Position = World.MoveTowards(m.Position, _world.BayLineSpot(_bays.BayOf(id), _bays.LineIndex(id)), _config.GlideSpeed * _dt);
                        }

                        break;

                    case MaintenanceState.Landing:
                        var bay = _bays.BayOf(BayShipId(m));
                        m.Position = World.MoveTowards(m.Position, _bays.Get(bay).Launch.Position, _config.MaintenanceSpeed * _dt);
                        break;
                }
            }
        }

        /// <summary>Each docked maintenance ship, in id order, launches for the nearest stranded civilian nobody
        /// serves. Without a military/utility bay nobody launches.</summary>
        private void Dispatch()
        {
            if (_maintenance.Count == 0 || CountState(CivilianState.Stranded) == 0)
            {
                return;
            }

            foreach (var m in _maintenance)
            {
                if (m.State != MaintenanceState.Docked)
                {
                    continue;
                }

                var bay = _bays.ChooseLaunch(MaintenanceSize, utility: true);
                if (bay < 0)
                {
                    return;
                }

                var from = _bays.Get(bay).Launch.Position;
                var target = -1;
                var best = float.PositiveInfinity;
                for (var ship = 0; ship < Count; ship++)
                {
                    if (_state[ship] != CivilianState.Stranded || _rescuer[ship] >= 0)
                    {
                        continue;
                    }

                    var d = Vector3.DistanceSquared(from, Positions[ship]);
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
                _bays.RequestLaunch(bay, BayShipId(m), MaintenanceSize);
                m.State = MaintenanceState.WaitingLaunch;
            }
        }

        private void MaintenanceLaunched(int bayShip, int bay)
        {
            var m = BySlot(bayShip) ?? throw new InvalidOperationException($"No maintenance ship {bayShip}.");
            m.Position = m.Previous = _bays.Get(bay).Launch.Position;
            if (m.Target < 0)
            {
                MaintenanceGoLand(bayShip); // its civilian is gone: straight back in
                return;
            }

            m.State = MaintenanceState.Outbound;
            m.Route = Route.Plan(m.Position, Positions[m.Target], _world.Clearance, _config.MaintenanceSpeed);
        }

        private void MaintenanceLanded(int bayShip)
        {
            var m = BySlot(bayShip) ?? throw new InvalidOperationException($"No maintenance ship {bayShip}.");
            m.State = MaintenanceState.Docked;
            m.HasBay = false;
        }

        /// <summary>Flies home to the military/utility bay with the shortest landing; with none it holds in place
        /// and tries again when the hold ends.</summary>
        private void MaintenanceGoLand(int bayShip)
        {
            var m = BySlot(bayShip);
            if (m == null)
            {
                return;
            }

            var bay = _bays.ChooseLanding(m.Position, _config.MaintenanceSpeed, MaintenanceSize, utility: true);
            m.State = MaintenanceState.Returning;
            m.HasBay = bay >= 0;
            if (bay < 0)
            {
                m.Route = Route.Plan(m.Position, m.Position, _world.Clearance, _config.MaintenanceSpeed);
                return;
            }

            _bays.ReserveLanding(bay, bayShip, MaintenanceSize);
            m.Route = Route.Plan(m.Position, _world.BayLineSpot(bay, 0), _world.Clearance, _config.MaintenanceSpeed);
        }

        /// <summary>Its bay was removed while it waited inside: it stays docked; its rescue goes to the next
        /// dispatch.</summary>
        private void MaintenanceReleasedInside(int bayShip)
        {
            var m = BySlot(bayShip);
            if (m == null)
            {
                return;
            }

            if (m.Target >= 0 && _rescuer[m.Target] == m.Id)
            {
                _rescuer[m.Target] = -1;
            }

            m.Target = -1;
            m.State = MaintenanceState.Docked;
        }

        private void Refuelled(int ship)
        {
            _rescuer[ship] = -1;
            _fuel[ship] = 1f;
            _needsRebalance = true;
            Decide(ship);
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
            public bool HasBay;
        }
    }
}
