using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// Capital ships (Large; the frigate) do not fit any bay: they are built at a factory's exit and stay outside.
    /// They dock at a Dock Arm berth or a factory platform, whichever is cheaper to reach, and docking refuels them.
    /// </summary>
    public sealed partial class Fleet
    {
        /// <summary>Ships too big for any bay: every Large class (bays hold Small and Medium slots only). A later Large
        /// class that should use a bay needs an explicit flag instead of this rule.</summary>
        public static bool IsCapital(ShipClassDef def) => def.Size == SizeClass.Large;

        /// <summary>Adds a finished capital ship outside at a pose (crew already taken); it holds there. -1 when the
        /// fleet is full.</summary>
        internal int SpawnOutside(ShipClassDef def, Pose at)
        {
            if (Count >= Capacity)
            {
                return -1;
            }

            var ship = Count++;
            _class[ship] = def;
            _fuel[ship] = 1f;
            _fuelCargo[ship] = def.FuelCargoTanks;
            Positions[ship] = PreviousPositions[ship] = at.Position;
            _state[ship] = PlayerShipState.Idle;
            JoinParade(ship); // built or added without an order: to the parade
            return ship;
        }

        /// <summary>Where an instantly added capital ship appears: the exit of the first factory that builds its role,
        /// else just outside the mothership on +X.</summary>
        private Pose CapitalSpawnPoint(ShipClassDef def)
        {
            foreach (var factory in _world.Tree.Factories())
            {
                if (factory.Def.CanBuild(def.Role))
                {
                    return factory.Exit;
                }
            }

            return new Pose(new Vector3(_world.Clearance, 0f, 0f), Quaternion.Identity);
        }

        /// <summary>Flies to the nearest Dock Arm berth or factory platform; with none it holds and tries again.</summary>
        private void TryBerth(int ship)
        {
            var speed = _class[ship].Speed;
            var dock = _world.Facilities.Choose(FacilityType.Dock, Positions[ship], speed);
            var platform = _world.Facilities.Choose(FacilityType.Platform, Positions[ship], speed);
            var node = dock < 0 ? platform
                : platform < 0 ? dock
                : Vector3.DistanceSquared(Positions[ship], _world.FacilityLineSpot(platform, 0))
                  < Vector3.DistanceSquared(Positions[ship], _world.FacilityLineSpot(dock, 0)) ? platform : dock;
            if (node < 0)
            {
                _wantsDock[ship] = true;
                _state[ship] = PlayerShipState.Idle;
                return;
            }

            _wantsDock[ship] = false;
            _world.Facilities.Reserve(node, RegistryId(ship));
            FlyTo(ship, _world.FacilityLineSpot(node, 0));
            _trip[ship] = TripFacility;
        }
    }
}
