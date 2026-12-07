using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The parade: the default place of ships without orders. Each role has an ordered block (see
    /// <see cref="ParadeLayout"/>); a joining ship takes the next slot, and when one leaves, the ships behind it
    /// move up. Ships join when launched or built without an order, or by the parade order; any other order,
    /// a mission, or running dry takes them out. Slots follow the hull outline when it changes, and a holding ship
    /// pushed aside by a passing one glides back to its slot.
    /// </summary>
    public sealed partial class Fleet
    {
        private const int RoleCount = 4;

        private readonly List<int>[] _parade = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        private int[] _paradeIndex;
        private Vector3[] _paradeSlot;
        private Vector2[] _paradeFootprint;
        private ParadeLayout _paradeLayout;

        /// <summary>The ship's place in its role's parade block, or -1 when it is not in the parade.</summary>
        public int ParadeIndexOf(int ship) => ParadeIndex[ship];

        /// <summary>Whether the ship belongs to the parade (inside, on its way, or holding its slot).</summary>
        public bool InParade(int ship) => ParadeIndex[ship] >= 0;

        /// <summary>The ship's parade slot, when it is in the parade.</summary>
        public bool TryGetParadeSlot(int ship, out Vector3 slot)
        {
            slot = InParade(ship) ? _paradeSlot[ship] : default;
            return InParade(ship);
        }

        /// <summary>Whether the ship holds its parade slot (arrived, not flying), so it faces
        /// <see cref="ParadeLayout.Facing"/>.</summary>
        public bool HoldsParade(int ship) => InParade(ship) && _state[ship] == PlayerShipState.Idle;

        private int[] ParadeIndex
        {
            get
            {
                if (_paradeIndex == null)
                {
                    _paradeIndex = new int[Capacity];
                    _paradeSlot = new Vector3[Capacity];
                    Array.Fill(_paradeIndex, -1);
                }

                return _paradeIndex;
            }
        }

        /// <summary>Puts the ship in the parade: a ship inside launches, a ship outside flies to its slot, a ship
        /// already landing in a bay finishes landing and launches again. Stranded ships stay where they are.</summary>
        private void JoinParade(int ship)
        {
            if (_state[ship] == PlayerShipState.Stranded)
            {
                return;
            }

            if (!InParade(ship))
            {
                ClearMission(ship);
                _hasGoal[ship] = false;
                _wantsDock[ship] = false;
                var block = _parade[(int)_class[ship].Role];
                block.Add(ship);
                ParadeIndex[ship] = block.Count - 1;
                _paradeSlot[ship] = SlotFor(ship);
                RefreshTankersAfter(_class[ship].Role);
            }

            switch (_state[ship])
            {
                case PlayerShipState.Docked:
                    RequestLaunch(ship);
                    break;
                case PlayerShipState.Inbound:
                case PlayerShipState.LandingLine:
                    _world.Bays.Cancel(RegistryId(ship)); // a berth reservation was cancelled with the mission
                    FlyTo(ship, _paradeSlot[ship]);
                    break;
                case PlayerShipState.Idle:
                case PlayerShipState.Moving:
                    FlyTo(ship, _paradeSlot[ship]);
                    break;
                // Waiting to launch, launching or landing: OnLaunched and OnLanded send it on.
            }
        }

        /// <summary>A holding parade ship pushed aside by a passing one glides back to its slot. A slot inside a wreck is
        /// held at the wreck's edge, where the ship stays without burning fuel.</summary>
        private void HoldParadeSlot(int ship)
        {
            var slot = OutOfWrecks(ship, _paradeSlot[ship]); // the edge, if in a wreck
            if (Positions[ship] != slot)
            {
                var before = Positions[ship];
                Positions[ship] = OutOfWrecks(ship, World.MoveTowards(before, slot, _config.GlideSpeed * _dt));
                if (Positions[ship] != before)
                {
                    Burn(ship);
                }
            }
        }

        /// <summary>Takes the ship out of the parade; the ships behind it in its block move up.</summary>
        private void LeaveParade(int ship)
        {
            if (_paradeIndex == null || !InParade(ship))
            {
                return;
            }

            var role = _class[ship].Role;
            var block = _parade[(int)role];
            block.RemoveAt(ParadeIndex[ship]);
            ParadeIndex[ship] = -1;
            RefreshBlock(role);
            RefreshTankersAfter(role);
        }

        /// <summary>Recomputes the layout when the hull outline changed, and sends every parade ship to its new slot.</summary>
        private void SyncParade()
        {
            if (_paradeLayout != null && _paradeFootprint == _world.Footprint)
            {
                return;
            }

            _paradeFootprint = _world.Footprint;
            _paradeLayout = new ParadeLayout(_paradeFootprint, _config);
            for (var role = 0; role < RoleCount; role++)
            {
                RefreshBlock((ShipRole)role);
            }
        }

        private Vector3 SlotFor(int ship)
        {
            SyncParade();
            var role = _class[ship].Role;
            return _paradeLayout.Slot(role, ParadeIndex[ship], role == ShipRole.Tanker ? _parade[(int)ShipRole.Miner].Count : 0);
        }

        /// <summary>Tanker slots follow the miner rows, so a change in the miner block moves the tankers.</summary>
        private void RefreshTankersAfter(ShipRole changed)
        {
            if (changed == ShipRole.Miner)
            {
                RefreshBlock(ShipRole.Tanker);
            }
        }

        /// <summary>Gives each ship of the block the slot of its place; a ship outside whose slot moved flies there.</summary>
        private void RefreshBlock(ShipRole role)
        {
            var block = _parade[(int)role];
            for (var i = 0; i < block.Count; i++)
            {
                var ship = block[i];
                ParadeIndex[ship] = i;
                var slot = SlotFor(ship);
                if (slot == _paradeSlot[ship])
                {
                    continue;
                }

                _paradeSlot[ship] = slot;
                if (_state[ship] == PlayerShipState.Idle || _state[ship] == PlayerShipState.Moving)
                {
                    FlyTo(ship, slot);
                }
            }
        }
    }
}
