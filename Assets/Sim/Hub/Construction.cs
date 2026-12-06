using System;
using System.Numerics;

namespace Mothership.Sim
{
    public enum DroneState
    {
        /// <summary>Inside the hull, not drawn.</summary>
        Home,
        Outbound,
        Working,
        Returning,
    }

    /// <summary>
    /// The hull's construction drones. A free drone takes the oldest construction site whose parent is built and
    /// that has fewer than the per-site maximum of drones, flies to it, adds work each step until it is built, then
    /// takes the next site or flies home. Drones fly straight over the hull and need no fuel.
    /// </summary>
    public sealed class Construction
    {
        private const float WorkPointSpacing = 15f;
        private const float WorkPointHeight = 10f;

        private readonly ShipTree _tree;
        private readonly HubConfig _config;
        private readonly Vector3[] _position;
        private readonly Vector3[] _previous;
        private readonly DroneState[] _state;
        private readonly int[] _site;
        private readonly int[] _place; // 0..MaxDronesPerSite-1: where around the site the drone works

        public Construction(ShipTree tree, HubConfig config)
        {
            _tree = tree ?? throw new ArgumentNullException(nameof(tree));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            var count = tree.Hull.ConstructionDrones;
            _position = new Vector3[count];
            _previous = new Vector3[count];
            _state = new DroneState[count];
            _site = new int[count];
            _place = new int[count];
            for (var i = 0; i < count; i++)
            {
                _site[i] = -1;
            }
        }

        public int Count => _state.Length;

        /// <summary>Seconds since a drone last left or entered the hull; infinity before the first.</summary>
        public float SecondsSinceHatch { get; private set; } = float.PositiveInfinity;

        /// <summary>Drones leave from and return to the hull origin.</summary>
        public static Vector3 Home => Vector3.Zero;

        public Vector3 Position(int drone) => _position[drone];

        /// <summary>The position before the last step, for drawing between steps.</summary>
        public Vector3 PreviousPosition(int drone) => _previous[drone];

        public DroneState StateOf(int drone) => _state[drone];

        /// <summary>The site a drone flies to or works on, or -1.</summary>
        public int SiteOf(int drone) => _site[drone];

        /// <summary>Drones assigned to a site (flying to it or working on it).</summary>
        public int DronesOn(int site)
        {
            var n = 0;
            for (var i = 0; i < _site.Length; i++)
            {
                if (_site[i] == site)
                {
                    n++;
                }
            }

            return n;
        }

        public void Step(float dt)
        {
            Array.Copy(_position, _previous, _position.Length);
            SecondsSinceHatch += dt;
            for (var i = 0; i < _state.Length; i++)
            {
                if (_site[i] >= 0 && !IsOpen(_site[i]))
                {
                    _site[i] = -1; // built or removed: look for the next one
                    _state[i] = DroneState.Returning;
                }

                if (_site[i] < 0 && _state[i] != DroneState.Outbound)
                {
                    Assign(i);
                }

                switch (_state[i])
                {
                    case DroneState.Outbound:
                        if (Fly(i, WorkPoint(_site[i], _place[i]), dt))
                        {
                            _state[i] = DroneState.Working;
                        }

                        break;
                    case DroneState.Working:
                        _tree.AddWork(_site[i], _config.DroneWorkRate * dt);
                        break;
                    case DroneState.Returning:
                        if (Fly(i, Home, dt))
                        {
                            SecondsSinceHatch = 0f; // back in through the hatch
                            _state[i] = DroneState.Home;
                        }

                        break;
                }
            }
        }

        private bool IsOpen(int site) => _tree.Contains(site) && !_tree.IsBuilt(site);

        private void Assign(int drone)
        {
            for (var k = 0; k < _tree.SiteCount; k++)
            {
                var site = _tree.SiteAt(k);
                if (!_tree.CanWork(site))
                {
                    continue;
                }

                var place = FreePlace(site);
                if (place < 0)
                {
                    continue;
                }

                if (_state[drone] == DroneState.Home)
                {
                    SecondsSinceHatch = 0f; // leaves through the hatch
                }

                _site[drone] = site;
                _place[drone] = place;
                _state[drone] = DroneState.Outbound;
                return;
            }
        }

        private int FreePlace(int site)
        {
            for (var place = 0; place < _config.MaxDronesPerSite; place++)
            {
                var taken = false;
                for (var i = 0; i < _site.Length && !taken; i++)
                {
                    taken = _site[i] == site && _place[i] == place;
                }

                if (!taken)
                {
                    return place;
                }
            }

            return -1;
        }

        /// <summary>Above the site's first box, drones side by side along the part's X axis.</summary>
        private Vector3 WorkPoint(int site, int place)
        {
            var boxes = _tree.WorldBoxes(site);
            if (boxes.Length == 0)
            {
                return _tree.WorldPose(site).Position + Vector3.UnitY * WorkPointHeight;
            }

            var box = boxes[0];
            var across = Vector3.Transform(Vector3.UnitX, box.Rotation);
            var offset = (place - (_config.MaxDronesPerSite - 1) * 0.5f) * WorkPointSpacing;
            return box.Center + across * offset + Vector3.UnitY * (box.HalfExtents.Y + WorkPointHeight);
        }

        /// <summary>Moves a drone straight towards a point; true once it is there.</summary>
        private bool Fly(int drone, Vector3 target, float dt)
        {
            var to = target - _position[drone];
            var distance = to.Length();
            var step = _config.DroneSpeed * dt;
            if (distance <= step)
            {
                _position[drone] = target;
                return true;
            }

            _position[drone] += to * (step / distance);
            return false;
        }
    }
}
