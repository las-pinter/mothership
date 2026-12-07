using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Tankers: refuel a ship from the fuel cargo, help stranded player ships nearby on their own, refill an
    /// empty hold at a Fuel Depot, and collect dry pods (on a Collect order, or on their own within 2 km).</summary>
    public sealed partial class Fleet
    {
        /// <summary>Tankers pump when this close to their target.</summary>
        private const float PumpRange = 40f;

        /// <summary>An idle tanker helps stranded player ships and collects dry pods up to this far away on its own.</summary>
        private const float AssistRange = 2000f;

        /// <summary>Pumps fuel into the target at one tank per pump time, until it is full or the cargo is out.</summary>
        private void Pump(int ship)
        {
            var target = _target[ship];
            if (!IsVisible(target) || Vector3.Distance(Positions[ship], Positions[target]) > PumpRange)
            {
                _state[ship] = PlayerShipState.Following;
                StepFollowing(ship);
                return;
            }

            var give = Math.Min(_dt / Math.Max(_class[ship].PumpSecondsPerTank, _dt), Math.Min(_fuelCargo[ship], 1f - _fuel[target]));
            _fuelCargo[ship] -= give;
            _fuel[target] += give;
            if (_state[target] == PlayerShipState.Stranded && _fuel[target] > 0f)
            {
                _state[target] = PlayerShipState.Idle; // it can fly again
                _rescuer[target] = -1; // a maintenance ship on its way has nothing to do
            }

            if (_fuel[target] >= 1f - 1e-4f || _fuelCargo[ship] <= 1e-4f)
            {
                _fuel[target] = Math.Min(_fuel[target], 1f);
                FinishRefuel(ship);
            }
        }

        /// <summary>The job is done. A tanker with an empty hold refills at the nearest Fuel Depot, if any.</summary>
        private void FinishRefuel(int ship)
        {
            ClearMission(ship);
            _state[ship] = PlayerShipState.Idle;
            if (_fuelCargo[ship] <= 1e-4f)
            {
                _fuelCargo[ship] = 0f;
                GoToFacility(ship, FacilityType.Refuel);
            }
        }

        /// <summary>An idle tanker helps the nearest stranded player ship within 2 km that no other tanker or
        /// maintenance ship serves, if it has fuel in its hold; else it collects the nearest dry pod within 2 km that
        /// nobody serves.</summary>
        private void AutoAssist()
        {
            var ships = CountState(PlayerShipState.Stranded) > 0;
            var pods = _world.Pods.AnyToCollect();
            if (!ships && !pods)
            {
                return;
            }

            for (var ship = 0; ship < Count; ship++)
            {
                if (_class[ship].Role != ShipRole.Tanker || _state[ship] != PlayerShipState.Idle
                    || _mission[ship] != ShipMission.None || _wantsDock[ship])
                {
                    continue;
                }

                if (ships && _fuelCargo[ship] > 1e-4f && AssistShip(ship))
                {
                    continue;
                }

                if (pods)
                {
                    CollectNearestPod(ship);
                }
            }
        }

        private bool AssistShip(int ship)
        {
            var best = -1;
            var bestDistance = AssistRange;
            for (var other = 0; other < Count; other++)
            {
                if (!NeedsRescue(other))
                {
                    continue;
                }

                var d = Vector3.Distance(Positions[ship], Positions[other]);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = other;
                }
            }

            if (best < 0)
            {
                return false;
            }

            BeginMission(ship, ShipMission.Refuel);
            _target[ship] = best;
            StartMission(ship);
            return true;
        }

        private void CollectNearestPod(int ship)
        {
            var pods = _world.Pods;
            var best = -1;
            var bestDistance = AssistRange;
            for (var pod = 0; pod < pods.Count; pod++)
            {
                if (!pods.CanCollect(pod, ordered: false))
                {
                    continue;
                }

                var d = Vector3.Distance(Positions[ship], pods.Positions[pod]);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = pod;
                }
            }

            if (best >= 0)
            {
                BeginCollect(ship, best);
                StartMission(ship);
            }
        }

        /// <summary>Queues a collect order: tankers among the ships fly to the dry pod and take its crew aboard (a
        /// docked tanker launches first). Other ships, a pod still flying, and a pod another tanker collects are
        /// ignored.</summary>
        public void Collect(IReadOnlyList<int> ships, int pod)
        {
            if (pod < 0 || pod >= _world.Pods.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(pod), pod, "No such pod.");
            }

            Queue(new PendingOrder { Kind = OrderKind.Collect, Target = pod }, ships);
        }

        private void ApplyCollect(int ship, int pod)
        {
            if (!CanTakeOrders(ship) || _class[ship].Role != ShipRole.Tanker || !_world.Pods.CanCollect(pod, ordered: true))
            {
                return;
            }

            BeginCollect(ship, pod);
            Launch(ship);
        }

        private void BeginCollect(int ship, int pod)
        {
            BeginMission(ship, ShipMission.Collect);
            _target[ship] = pod;
            _world.Pods.SetCollector(pod, ship);
        }

        /// <summary>Closes in on the pod and takes it aboard within pump range. A pod that is gone, flying again or
        /// another tanker's ends the job.</summary>
        private void StepCollect(int ship)
        {
            var pods = _world.Pods;
            var pod = _target[ship];
            if (pods.CollectorOf(pod) != ship || pods.StateOf(pod) != PodState.Stranded)
            {
                ClearMission(ship);
                _state[ship] = PlayerShipState.Idle;
                return;
            }

            Pursue(ship, pods.Positions[pod]);
            if (Vector3.Distance(Positions[ship], pods.Positions[pod]) <= PumpRange)
            {
                pods.Collected(pod, ship);
                ClearMission(ship);
                _state[ship] = PlayerShipState.Idle;
            }
        }

        private bool IsServed(int stranded)
        {
            for (var ship = 0; ship < Count; ship++)
            {
                if (_mission[ship] == ShipMission.Refuel && _target[ship] == stranded)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
