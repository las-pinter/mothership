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
    /// takes the next site or flies home. Drones never cross the ship: they climb straight up (out of the hatch on
    /// top of the hull), fly level at a cruise height above the tallest part, and drop straight down onto the site;
    /// the same way back. They need no fuel. When no site needs them, drones clear wrecks within
    /// <see cref="HubConfig.WreckClearRange"/> of the hull, in wreck number order, the same way; a drone on a wreck
    /// finishes it before it takes a new site.
    /// </summary>
    public sealed class Construction
    {
        private const float WorkPointSpacing = 15f;
        private const float WorkPointHeight = 10f;

        /// <summary>The cruise height lies this far above the highest box of the ship.</summary>
        public const float CruiseClearance = 20f;

        private readonly ShipTree _tree;
        private readonly HubConfig _config;
        private readonly Vector3[] _position;
        private readonly Vector3[] _previous;
        private readonly DroneState[] _state;
        private readonly int[] _site;
        private readonly int[] _place; // 0..MaxDronesPerSite-1: where around the site the drone works
        private readonly int[] _wreck;
        private int _treeVersion = -1;
        private float _cruise;
        private Vector3 _hatch;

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
            _wreck = new int[count];
            for (var i = 0; i < count; i++)
            {
                _site[i] = -1;
                _wreck[i] = -1;
            }
        }

        public int Count => _state.Length;

        /// <summary>The world whose wrecks the drones clear (set by the world that owns this construction).</summary>
        internal World World { get; set; }

        /// <summary>Seconds since a drone last left or entered the hull; infinity before the first.</summary>
        public float SecondsSinceHatch { get; private set; } = float.PositiveInfinity;

        /// <summary>Drones leave from and return to the hull origin.</summary>
        public static Vector3 Home => Vector3.Zero;

        /// <summary>Where drones pass the hull's top surface, straight above <see cref="Home"/>.</summary>
        public Vector3 Hatch
        {
            get
            {
                Measure();
                return _hatch;
            }
        }

        /// <summary>The height drones fly level at, above every box of the ship.</summary>
        public float CruiseHeight
        {
            get
            {
                Measure();
                return _cruise;
            }
        }

        public Vector3 Position(int drone) => _position[drone];

        /// <summary>The position before the last step, for drawing between steps.</summary>
        public Vector3 PreviousPosition(int drone) => _previous[drone];

        public DroneState StateOf(int drone) => _state[drone];

        /// <summary>The site a drone flies to or works on, or -1.</summary>
        public int SiteOf(int drone) => _site[drone];

        /// <summary>A wreck is gone (-1: all of them): drones on it fly home or to their next job.</summary>
        internal void DropWrecks(int wreck)
        {
            for (var i = 0; i < _wreck.Length; i++)
            {
                if (_wreck[i] >= 0 && (wreck < 0 || _wreck[i] == wreck))
                {
                    _wreck[i] = -1;
                    _state[i] = DroneState.Returning;
                }
            }
        }

        /// <summary>The wreck a drone flies to or clears, or -1.</summary>
        public int WreckOf(int drone) => _wreck[drone];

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

                if (_site[i] < 0 && _wreck[i] < 0 && _state[i] != DroneState.Outbound)
                {
                    Assign(i);
                }

                switch (_state[i])
                {
                    case DroneState.Outbound:
                        var target = _wreck[i] >= 0 ? WreckPoint(_wreck[i], _place[i]) : WorkPoint(_site[i], _place[i]);
                        if (Fly(i, target, dt))
                        {
                            _state[i] = DroneState.Working;
                        }

                        break;
                    case DroneState.Working:
                        if (_wreck[i] >= 0)
                        {
                            World.Wrecks.AddWork(_wreck[i], _config.DroneWorkRate * dt);
                        }
                        else
                        {
                            _tree.AddWork(_site[i], _config.DroneWorkRate * dt);
                        }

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

            AssignWreck(drone);
        }

        /// <summary>No site needs the drone: the first wreck near the hull with a free place.</summary>
        private void AssignWreck(int drone)
        {
            var wrecks = World.Wrecks;
            if (wrecks.Alive == 0 || World.Lost)
            {
                return;
            }

            for (var wreck = 0; wreck < wrecks.Count; wreck++)
            {
                if (!wrecks.IsAlive(wreck) || !wrecks.NearHull(wreck))
                {
                    continue;
                }

                var place = FreeWreckPlace(wreck);
                if (place < 0)
                {
                    continue;
                }

                if (_state[drone] == DroneState.Home)
                {
                    SecondsSinceHatch = 0f;
                }

                _wreck[drone] = wreck;
                _place[drone] = place;
                _state[drone] = DroneState.Outbound;
                return;
            }
        }

        private int FreeWreckPlace(int wreck)
        {
            for (var place = 0; place < _config.MaxDronesPerSite; place++)
            {
                var taken = false;
                for (var i = 0; i < _wreck.Length && !taken; i++)
                {
                    taken = _wreck[i] == wreck && _place[i] == place;
                }

                if (!taken)
                {
                    return place;
                }
            }

            return -1;
        }

        /// <summary>Above the wreck, drones side by side along the world X axis.</summary>
        private Vector3 WreckPoint(int wreck, int place)
        {
            var offset = (place - (_config.MaxDronesPerSite - 1) * 0.5f) * WorkPointSpacing;
            return World.Wrecks.Positions[wreck] + new Vector3(offset, WorkPointHeight, 0f);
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
            var point = box.Center + across * offset;
            return new Vector3(point.X, Top(box) + WorkPointHeight, point.Z);
        }

        /// <summary>Moves a drone one step along its route to a point; true once it is there.</summary>
        private bool Fly(int drone, Vector3 target, float dt)
        {
            var step = _config.DroneSpeed * dt;
            while (step > 0f)
            {
                var waypoint = NextWaypoint(_position[drone], target);
                var to = waypoint - _position[drone];
                var distance = to.Length();
                if (distance <= step)
                {
                    _position[drone] = waypoint;
                    step -= distance;
                    if (waypoint == target)
                    {
                        return true;
                    }

                    if (distance <= 0f)
                    {
                        break; // no progress possible; never loop forever
                    }

                    continue;
                }

                _position[drone] += to * (step / distance);
                return false;
            }

            return _position[drone] == target;
        }

        /// <summary>Up to cruise height, level until straight above the target, then down to it.</summary>
        private Vector3 NextWaypoint(Vector3 from, Vector3 target)
        {
            var dx = target.X - from.X;
            var dz = target.Z - from.Z;
            if (dx * dx + dz * dz <= 1e-4f)
            {
                return target;
            }

            Measure();
            return from.Y < _cruise - 1e-3f ? new Vector3(from.X, _cruise, from.Z) : new Vector3(target.X, _cruise, target.Z);
        }

        /// <summary>Hatch and cruise height, measured again whenever the tree changed.</summary>
        private void Measure()
        {
            if (_tree.Version == _treeVersion)
            {
                return;
            }

            _treeVersion = _tree.Version;
            var hullTop = 0f;
            foreach (var box in _tree.WorldBoxes(ShipTree.HullNode))
            {
                hullTop = MathF.Max(hullTop, Top(box));
            }

            var top = hullTop;
            foreach (var node in _tree.NodeIds)
            {
                foreach (var box in _tree.WorldBoxes(node))
                {
                    top = MathF.Max(top, Top(box));
                }
            }

            _hatch = new Vector3(Home.X, hullTop, Home.Z);
            _cruise = top + CruiseClearance;
        }

        /// <summary>The highest point of a box in ship space, whatever its rotation.</summary>
        private static float Top(in OrientedBox box)
        {
            var x = Vector3.Transform(Vector3.UnitX, box.Rotation);
            var y = Vector3.Transform(Vector3.UnitY, box.Rotation);
            var z = Vector3.Transform(Vector3.UnitZ, box.Rotation);
            return box.Center.Y + MathF.Abs(x.Y) * box.HalfExtents.X + MathF.Abs(y.Y) * box.HalfExtents.Y
                + MathF.Abs(z.Y) * box.HalfExtents.Z;
        }
    }
}
