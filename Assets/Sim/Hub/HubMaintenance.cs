using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Maintenance ships: housed inside, three per maintenance dock, they launch and land only through
    /// military/utility bays. An idle one launches for the nearest stranded civilian or player ship nobody serves,
    /// refuels it on the spot and lands again. They also refuel dry player escape pods, which then fly home. They are not
    /// part of the population and burn no fuel. When their dock is removed they are removed too, and the ship they
    /// served waits for another rescuer. A target is a civilian index, a player ship's registry id (from the world's
    /// player base up), or a pod's target id (from the world's pod base up).</summary>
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

        /// <summary>The bay registry id of a maintenance ship, by its index.</summary>
        public int MaintenanceBayId(int index) => BayShipId(_maintenance[index]);

        private void SyncMaintenance()
        {
            for (var i = _maintenance.Count - 1; i >= 0; i--)
            {
                var m = _maintenance[i];
                if (_registry.Exists(m.Home))
                {
                    continue;
                }

                ReleaseTarget(m);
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
                        m.Position = SteerAroundWrecks(m);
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
                            if (IsPodTarget(m.Target))
                            {
                                _world.Pods.Rescued(m.Target - _world.PodBase, m.Id);
                            }
                            else if (IsPlayerTarget(m.Target))
                            {
                                _world.Fleet.Rescued(m.Target - _world.PlayerBase, m.Id);
                            }
                            else
                            {
                                Refuelled(m.Target);
                            }

                            m.Target = -1;
                            MaintenanceGoLand(BayShipId(m));
                        }

                        break;

                    case MaintenanceState.Returning:
                        m.Position = SteerAroundWrecks(m);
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
                        var landing = BayShipId(m);
                        var door = _bays.Get(_bays.BayOf(landing)).Launch.Position;
                        var distance = Vector3.Distance(m.Position, door);
                        m.Position = World.MoveTowards(m.Position, door, _config.MaintenanceSpeed * _dt);
                        if (m.Position == door)
                        {
                            _bays.ReachDoor(landing, _dt - distance / _config.MaintenanceSpeed); // the slot time starts at the door
                        }

                        break;
                }
            }
        }

        /// <summary>Each docked maintenance ship, in id order, launches for the nearest stranded civilian, player ship
        /// or player pod nobody serves (civilians win a tie, then ships). Without a military/utility bay nobody
        /// launches.</summary>
        private void Dispatch()
        {
            var fleet = _world.Fleet;
            var pods = _world.Pods;
            if (_maintenance.Count == 0
                || (CountState(CivilianState.Stranded) == 0 && fleet.CountState(PlayerShipState.Stranded) == 0 && !AnyPodNeedsRescue()))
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

                for (var ship = 0; ship < fleet.Count; ship++)
                {
                    if (!fleet.NeedsRescue(ship))
                    {
                        continue;
                    }

                    var d = Vector3.DistanceSquared(from, fleet.Positions[ship]);
                    if (d < best)
                    {
                        best = d;
                        target = fleet.RegistryId(ship);
                    }
                }

                for (var pod = 0; pod < pods.Count; pod++)
                {
                    if (!pods.NeedsRescue(pod))
                    {
                        continue;
                    }

                    var d = Vector3.DistanceSquared(from, pods.Positions[pod]);
                    if (d < best)
                    {
                        best = d;
                        target = pods.TargetId(pod);
                    }
                }

                if (target < 0)
                {
                    return; // nobody left to rescue
                }

                if (IsPodTarget(target))
                {
                    pods.SetRescuer(target - _world.PodBase, m.Id);
                }
                else if (IsPlayerTarget(target))
                {
                    fleet.SetRescuer(target - _world.PlayerBase, m.Id);
                }
                else
                {
                    _rescuer[target] = m.Id;
                }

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
            m.Route = Route.Plan(m.Position, TargetPosition(m.Target), _world.Clearance, _config.MaintenanceSpeed);
            m.Steer = Vector3.Zero;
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
                m.Steer = Vector3.Zero;
                return;
            }

            _bays.ReserveLanding(bay, bayShip, MaintenanceSize);
            m.Route = Route.Plan(m.Position, _world.BayLineSpot(bay, 0), _world.Clearance, _config.MaintenanceSpeed);
            m.Steer = Vector3.Zero;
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

            ReleaseTarget(m);
            m.Target = -1;
            m.State = MaintenanceState.Docked;
        }

        private bool IsPodTarget(int target) => target >= _world.PodBase;

        private bool IsPlayerTarget(int target) => target >= _world.PlayerBase && target < _world.PodBase;

        private Vector3 TargetPosition(int target) =>
            IsPodTarget(target) ? _world.Pods.Positions[target - _world.PodBase]
            : IsPlayerTarget(target) ? _world.Fleet.Positions[target - _world.PlayerBase] : Positions[target];

        private bool AnyPodNeedsRescue()
        {
            var pods = _world.Pods;
            for (var pod = 0; pod < pods.Count; pod++)
            {
                if (pods.NeedsRescue(pod))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The ship this maintenance ship was on its way to waits for another rescuer.</summary>
        private void ReleaseTarget(MaintenanceShip m)
        {
            if (m.Target < 0)
            {
                return;
            }

            if (IsPodTarget(m.Target))
            {
                _world.Pods.ClearRescuer(m.Target - _world.PodBase, m.Id);
            }
            else if (IsPlayerTarget(m.Target))
            {
                _world.Fleet.ClearRescuer(m.Target - _world.PlayerBase, m.Id);
            }
            else if (_rescuer[m.Target] == m.Id)
            {
                _rescuer[m.Target] = -1;
            }
        }

        private void Refuelled(int ship)
        {
            _rescuer[ship] = -1;
            _fuel[ship] = 1f;
            _needsRebalance = true;
            Decide(ship);
        }

        /// <summary>A maintenance ship's route step, around wrecks.</summary>
        private Vector3 SteerAroundWrecks(MaintenanceShip m) =>
            _world.Wrecks.Steer(m.Position, m.Route.Advance(_dt), Shots.Radius(MaintenanceSize), _config.MaintenanceSpeed, _dt, ref m.Steer);

        private sealed class MaintenanceShip
        {
            public int Id;
            public int Home;
            public int Slot;
            public MaintenanceState State;
            public Vector3 Position;
            public Vector3 Previous;
            public Route Route;
            public Vector3 Steer;
            public int Target;
            public float Timer;
            public bool HasBay;
        }
    }
}
