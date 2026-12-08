using System.Collections.Generic;
using System.Diagnostics;
using Mothership.Game.Builder;
using Mothership.Game.Command;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using Vector3 = UnityEngine.Vector3;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// The live sandbox: runs the hub around the ship the builder holds at a fixed 30 Hz, draws civilians,
    /// maintenance ships, player ships, construction drones, asteroids, <see cref="HullMarkers"/> and
    /// <see cref="CombatVisuals"/> with instancing; <see cref="SandboxPanels"/> draws the UI. It starts in command
    /// mode (<see cref="FleetCommands"/>); B toggles build mode. Space pauses; + and - (main keys or keypad) change
    /// the speed between 1x, 2x and 4x.
    /// </summary>
    public sealed class SandboxGame : MonoBehaviour
    {
        private const int BatchSize = 1023;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private ShipBuilder builder;
        [SerializeField] private HubSettings settings;
        [SerializeField] private Material shipMaterial;
        [SerializeField] private ShipClassAsset[] shipClasses;

        private readonly Dictionary<Color, List<Matrix4x4>> _groups = new Dictionary<Color, List<Matrix4x4>>();
        private readonly Dictionary<Color, MaterialPropertyBlock> _blocks = new Dictionary<Color, MaterialPropertyBlock>();
        private readonly Matrix4x4[] _batch = new Matrix4x4[BatchSize];
        private World _world;
        private Hub _hub;
        private Mesh _cube;
        private Matrix4x4[] _asteroids;
        private TimeControl _clock;
        private FleetCommands _commands;
        private SandboxPanels _panels;
        private double _stepMs;
        private ShipModels _models;
        private readonly HullMarkers _markers = new HullMarkers();
        private readonly CombatVisuals _combat = new CombatVisuals();
        private System.Action<Color, Matrix4x4> _addShape;
        private Quaternion[] _headings;
        private float _smoothedDelta = 1f / 60f;

        private static readonly Color JoblessColor = new Color(0.55f, 0.6f, 0.7f);
        private static readonly Color ShuttleColor = new Color(0.3f, 0.85f, 1f);
        private static readonly Color StrandedColor = new Color(1f, 0.2f, 0.2f);
        private static readonly Color MaintenanceColor = new Color(0.4f, 1f, 0.5f);
        private static readonly Color AsteroidColor = new Color(0.45f, 0.4f, 0.37f);
        private static readonly Color FighterColor = new Color(0.95f, 0.95f, 1f);
        private static readonly Color PlayerMinerColor = new Color(1f, 0.5f, 0.1f);
        private static readonly Color TankerColor = new Color(0.75f, 0.45f, 1f);
        private static readonly Color DroneColor = new Color(1f, 0.85f, 0.3f);
        private const float DroneSize = 8f;

        public World World => _world;
        public Hub Hub => _hub;

        /// <summary>Pause and speed.</summary>
        public TimeControl Clock => _clock;

        /// <summary>Selection and orders in command mode.</summary>
        public FleetCommands Commands => _commands;

        /// <summary>Fixed ship models (the frigate), drawn instead of a marker.</summary>
        public ShipModels Models => _models;

        /// <summary>Bays, berths, platforms, factory exits and the drone hatch, drawn from the sim each frame.</summary>
        public HullMarkers HullMarkers => _markers;

        /// <summary>Enemies, shots, wrecks, pods and destruction flashes.</summary>
        public CombatVisuals Combat => _combat;

        /// <summary>The player ship classes the Add buttons offer.</summary>
        public IReadOnlyList<ShipClassAsset> ShipClasses => shipClasses;

        /// <summary>Frames per second, smoothed.</summary>
        public float Fps => 1f / _smoothedDelta;

        /// <summary>Milliseconds the sim steps took in the last frame that ran any.</summary>
        public double StepMs => _stepMs;

        /// <summary>The screen UI: top bar, markers, fleet and selection panels.</summary>
        public SandboxPanels Panels => _panels;

        private void Start()
        {
            _world = new World(settings.ToSim(), builder.Tree);
            _hub = _world.Hub;
            _clock = new TimeControl(_world.StepSeconds);
            builder.BuildMode = false; // the sandbox starts in command mode
            builder.PlaceAsSites = true; // drones build what the player places
            _commands = gameObject.AddComponent<FleetCommands>();
            _commands.Init(this, builder, UnityEngine.Camera.main);
            gameObject.AddComponent<CommandInput>();
            _panels = gameObject.AddComponent<SandboxPanels>();
            _panels.Init(this, builder, _commands, UnityEngine.Camera.main);
            _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            _models = new ShipModels(shipClasses);
            _addShape = Add;
            _headings = new Quaternion[_world.Fleet.Capacity];
            for (var i = 0; i < _headings.Length; i++)
            {
                _headings[i] = Quaternion.identity;
            }
            var random = new System.Random(7); // presentation only: asteroid sizes and spins
            _asteroids = new Matrix4x4[_hub.Asteroids.Count];
            for (var i = 0; i < _asteroids.Length; i++)
            {
                var size = 20f + (float)random.NextDouble() * 50f;
                var spin = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, 0f);
                _asteroids[i] = Matrix4x4.TRS(PartConverter.ToUnity(_hub.Asteroids[i]), spin, Vector3.one * size);
            }
        }

        /// <summary>Starts over: reloads this scene, with a fresh sim. In the Editor this works without the scene being
        /// in the build settings; a player build would need it listed there.</summary>
        public void Restart()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(gameObject.scene.path,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#else
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.path);
#endif
        }

        /// <summary>Runs the sim forward immediately, for tests.</summary>
        public void Advance(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                Step();
            }
        }

        /// <summary>One sim step; player ships destroyed in it, or by damage dealt since the last step (the sim lists
        /// those only until the next step starts), leave the selection and the control groups, and every destruction
        /// flashes once.</summary>
        private void Step()
        {
            NoteDestroyed();
            _combat.StepStarts();
            _world.Step();
            NoteDestroyed();
        }

        private void NoteDestroyed()
        {
            _combat.Observe(_world);
            foreach (var destruction in _world.Destroyed)
            {
                if (destruction.Kind == BodyKind.Player)
                {
                    _commands.Selection.Drop(destruction.Index);
                }
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.bKey.wasPressedThisFrame)
                {
                    builder.BuildMode = !builder.BuildMode;
                }

                if (keyboard.spaceKey.wasPressedThisFrame)
                {
                    _clock.TogglePause();
                }

                if (keyboard.equalsKey.wasPressedThisFrame || keyboard.numpadPlusKey.wasPressedThisFrame)
                {
                    _clock.Faster();
                }

                if (keyboard.minusKey.wasPressedThisFrame || keyboard.numpadMinusKey.wasPressedThisFrame)
                {
                    _clock.Slower();
                }
            }

            var steps = _clock.StepsFor(Time.deltaTime);
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < steps; i++)
            {
                Step();
            }

            if (steps > 0)
            {
                _stepMs = watch.Elapsed.TotalMilliseconds; // all sim steps of this frame
            }

            Draw(_clock.Alpha);
            _smoothedDelta = Mathf.Lerp(_smoothedDelta, Time.unscaledDeltaTime, 0.05f);
        }

        private void Draw(float alpha)
        {
            if (shipMaterial == null)
            {
                return;
            }

            foreach (var list in _groups.Values)
            {
                list.Clear();
            }

            // Ships in a bay slot are drawn in the bay's tunnel (launching ones too, though the sim keeps them inside).
            for (var ship = 0; ship < _hub.Count; ship++)
            {
                if (!_world.TryGetTunnel(ship, out var previous, out var current))
                {
                    if (!_hub.IsVisible(ship))
                    {
                        continue; // docked inside the mothership
                    }

                    previous = _hub.PreviousPositions[ship];
                    current = _hub.Positions[ship];
                }

                var color = _hub.StateOf(ship) == CivilianState.Stranded ? StrandedColor
                    : _hub.RoleOf(ship) == CivilianRole.Shuttle ? ShuttleColor
                    : JoblessColor;
                Add(color, Ship(previous, current, alpha, ShipLength(_hub.SizeOf(ship))));
            }

            for (var i = 0; i < _hub.MaintenanceCount; i++)
            {
                if (_world.TryGetTunnel(_hub.MaintenanceBayId(i), out var previous, out var current))
                {
                    Add(MaintenanceColor, Ship(previous, current, alpha, 22f));
                }
                else if (_hub.MaintenanceVisible(i))
                {
                    Add(MaintenanceColor, Ship(_hub.MaintenancePreviousPosition(i), _hub.MaintenancePosition(i), alpha, 22f));
                }
            }

            var fleet = _world.Fleet;
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                var inTunnel = _world.TryGetTunnel(fleet.RegistryId(ship), out var previous, out var current);
                if (!inTunnel)
                {
                    if (!fleet.IsVisible(ship))
                    {
                        continue; // docked inside the mothership
                    }

                    previous = fleet.PreviousPositions[ship];
                    current = fleet.Positions[ship];
                }

                var role = fleet.ClassOf(ship).Role;
                var stranded = fleet.StateOf(ship) == PlayerShipState.Stranded;
                if (_models.TryGet(fleet.ClassOf(ship).Id, out var model))
                {
                    AddModel(ship, model, stranded, alpha, previous, current);
                    continue;
                }

                var color = stranded ? StrandedColor
                    : role == ShipRole.Miner ? PlayerMinerColor
                    : role == ShipRole.Tanker ? TankerColor
                    : FighterColor;
                Add(color, Ship(previous, current, alpha, ShipLength(fleet.ClassOf(ship).Size),
                    fleet.HoldsParade(ship) && !inTunnel ? ParadeFacing : (Vector3?)null));
            }

            var drones = _world.Construction;
            for (var i = 0; i < drones.Count; i++)
            {
                if (drones.StateOf(i) != DroneState.Home)
                {
                    Add(DroneColor, Ship(drones.PreviousPosition(i), drones.Position(i), alpha, DroneSize));
                }
            }

            _markers.Update(_world, Time.deltaTime);
            _markers.Draw(_addShape, Time.time);
            _combat.Age(Time.deltaTime);
            _combat.Draw(_world, _models, _addShape, alpha, Time.time);

            foreach (var asteroid in _asteroids)
            {
                Add(AsteroidColor, asteroid);
            }

            foreach (var pair in _groups)
            {
                DrawGroup(pair.Key, pair.Value);
            }
        }

        /// <summary>Placeholder lengths in metres per size class.</summary>
        private static float ShipLength(SizeClass size) => size == SizeClass.Small ? 12f : size == SizeClass.Medium ? 20f : 32f;

        /// <summary>Ships holding their parade slot face the bow.</summary>
        private static readonly Vector3 ParadeFacing = PartConverter.ToUnity(ParadeLayout.Facing);

        /// <summary>A ship box at its interpolated position, facing its direction of travel (or <paramref name="facing"/>).</summary>
        private static Matrix4x4 Ship(System.Numerics.Vector3 previous, System.Numerics.Vector3 current, float alpha, float size, Vector3? facing = null)
        {
            var from = PartConverter.ToUnity(previous);
            var to = PartConverter.ToUnity(current);
            var direction = facing ?? to - from;
            var rotation = direction.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            return Matrix4x4.TRS(Vector3.LerpUnclamped(from, to, alpha), rotation, new Vector3(size * 0.4f, size * 0.25f, size));
        }

        /// <summary>A ship with a fixed model, level on the plane, facing its last direction of travel (the bow when
        /// it holds its parade slot).</summary>
        private void AddModel(int ship, List<(Matrix4x4 Local, Color Color)> model, bool stranded, float alpha,
            System.Numerics.Vector3 previous, System.Numerics.Vector3 current)
        {
            var fleet = _world.Fleet;
            var from = PartConverter.ToUnity(previous);
            var to = PartConverter.ToUnity(current);
            var flat = fleet.HoldsParade(ship) ? ParadeFacing : new Vector3(to.x - from.x, 0f, to.z - from.z);
            if (flat.sqrMagnitude > 1e-6f)
            {
                _headings[ship] = Quaternion.LookRotation(flat);
            }

            var root = Matrix4x4.TRS(Vector3.LerpUnclamped(from, to, alpha), _headings[ship], Vector3.one);
            foreach (var (local, color) in model)
            {
                Add(stranded ? StrandedColor : color, root * local);
            }
        }

        private void Add(Color color, Matrix4x4 matrix)
        {
            if (!_groups.TryGetValue(color, out var list))
            {
                _groups[color] = list = new List<Matrix4x4>();
                var block = new MaterialPropertyBlock();
                block.SetColor(BaseColor, color);
                _blocks[color] = block;
            }

            list.Add(matrix);
        }

        private void DrawGroup(Color color, List<Matrix4x4> matrices)
        {
            var renderParams = new RenderParams(shipMaterial) { matProps = _blocks[color] };
            for (var start = 0; start < matrices.Count; start += BatchSize)
            {
                var count = Mathf.Min(BatchSize, matrices.Count - start);
                matrices.CopyTo(start, _batch, 0, count);
                Graphics.RenderMeshInstanced(renderParams, _cube, 0, _batch, count);
            }
        }
    }
}
