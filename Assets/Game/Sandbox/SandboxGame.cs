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
    /// maintenance ships, player ships and asteroids with instancing, and shows the top bar. It starts in command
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
        private double _stepMs;
        private float _smoothedDelta = 1f / 60f;

        private static readonly Color JoblessColor = new Color(0.55f, 0.6f, 0.7f);
        private static readonly Color MinerColor = new Color(1f, 0.7f, 0.25f);
        private static readonly Color ShuttleColor = new Color(0.3f, 0.85f, 1f);
        private static readonly Color StrandedColor = new Color(1f, 0.2f, 0.2f);
        private static readonly Color MaintenanceColor = new Color(0.4f, 1f, 0.5f);
        private static readonly Color AsteroidColor = new Color(0.45f, 0.4f, 0.37f);
        private static readonly Color FighterColor = new Color(0.95f, 0.95f, 1f);
        private static readonly Color PlayerMinerColor = new Color(1f, 0.5f, 0.1f);
        private static readonly Color TankerColor = new Color(0.75f, 0.45f, 1f);

        public World World => _world;
        public Hub Hub => _hub;

        /// <summary>Pause and speed.</summary>
        public TimeControl Clock => _clock;

        /// <summary>Selection and orders in command mode.</summary>
        public FleetCommands Commands => _commands;

        /// <summary>The player ship classes the Add buttons offer.</summary>
        public IReadOnlyList<ShipClassAsset> ShipClasses => shipClasses;

        private void Start()
        {
            _world = new World(settings.ToSim(), builder.Tree);
            _hub = _world.Hub;
            _clock = new TimeControl(_world.StepSeconds);
            builder.BuildMode = false; // the sandbox starts in command mode
            _commands = gameObject.AddComponent<FleetCommands>();
            _commands.Init(this, builder, UnityEngine.Camera.main);
            gameObject.AddComponent<CommandInput>();
            _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var random = new System.Random(7); // presentation only: asteroid sizes and spins
            _asteroids = new Matrix4x4[_hub.Asteroids.Count];
            for (var i = 0; i < _asteroids.Length; i++)
            {
                var size = 20f + (float)random.NextDouble() * 50f;
                var spin = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, 0f);
                _asteroids[i] = Matrix4x4.TRS(PartConverter.ToUnity(_hub.Asteroids[i]), spin, Vector3.one * size);
            }
        }

        /// <summary>Runs the sim forward immediately, for tests.</summary>
        public void Advance(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                _world.Step();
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
                _world.Step();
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

            for (var ship = 0; ship < _hub.Count; ship++)
            {
                if (!_hub.IsVisible(ship))
                {
                    continue; // docked inside the mothership
                }

                var color = _hub.StateOf(ship) == CivilianState.Stranded ? StrandedColor
                    : _hub.RoleOf(ship) == CivilianRole.Miner ? MinerColor
                    : _hub.RoleOf(ship) == CivilianRole.Shuttle ? ShuttleColor
                    : JoblessColor;
                Add(color, Ship(_hub.PreviousPositions[ship], _hub.Positions[ship], alpha, ShipLength(_hub.SizeOf(ship))));
            }

            for (var i = 0; i < _hub.MaintenanceCount; i++)
            {
                if (_hub.MaintenanceVisible(i))
                {
                    Add(MaintenanceColor, Ship(_hub.MaintenancePreviousPosition(i), _hub.MaintenancePosition(i), alpha, 22f));
                }
            }

            var fleet = _world.Fleet;
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (!fleet.IsVisible(ship))
                {
                    continue; // docked inside the mothership
                }

                var role = fleet.ClassOf(ship).Role;
                var color = fleet.StateOf(ship) == PlayerShipState.Stranded ? StrandedColor
                    : role == ShipRole.Miner ? PlayerMinerColor
                    : role == ShipRole.Tanker ? TankerColor
                    : FighterColor;
                Add(color, Ship(fleet.PreviousPositions[ship], fleet.Positions[ship], alpha, ShipLength(fleet.ClassOf(ship).Size)));
            }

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

        private static Matrix4x4 Ship(System.Numerics.Vector3 previous, System.Numerics.Vector3 current, float alpha, float size)
        {
            var from = PartConverter.ToUnity(previous);
            var to = PartConverter.ToUnity(current);
            var direction = to - from;
            var rotation = direction.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            return Matrix4x4.TRS(Vector3.LerpUnclamped(from, to, alpha), rotation, new Vector3(size * 0.4f, size * 0.25f, size));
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

        private void OnGUI()
        {
            var bar = new Rect(Screen.width - 760, 10, 750, 76);
            GUILayout.BeginArea(bar, GUI.skin.box);
            GUILayout.Label(
                $"Resources {_hub.Resources}   Civilians {_hub.Count}/{_hub.Capacity}   docked {_hub.CountInside()}   " +
                $"miners {_hub.CountRole(CivilianRole.Miner)}  shuttles {_hub.CountRole(CivilianRole.Shuttle)}   " +
                $"stranded {_hub.CountState(CivilianState.Stranded)}   maintenance {_hub.MaintenanceCount}");
            if (!_hub.Bays.Any(SizeClass.Small, utility: true))
            {
                GUILayout.Label("No Launch Bay: no mining and no rescue.");
            }

            GUILayout.BeginHorizontal();
            GUI.enabled = _hub.Count < _hub.Capacity;
            if (GUILayout.Button("Add 10", GUILayout.Width(80)))
            {
                _hub.AddCivilians(10);
            }

            if (GUILayout.Button("Add 100", GUILayout.Width(80)))
            {
                _hub.AddCivilians(100);
            }

            GUI.enabled = true;
            if (GUILayout.Button(builder.BuildMode ? "Build mode: on (B)" : "Build mode: off (B)", GUILayout.Width(150)))
            {
                builder.BuildMode = !builder.BuildMode;
            }

            GUILayout.Label(_clock.Paused ? "PAUSED (Space)" : $"Speed {_clock.Speed}x (+/-)", GUILayout.Width(110));
            GUILayout.Label($"FPS {1f / _smoothedDelta:F0}   sim {_stepMs:F2} ms/frame");
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            builder.BlockedRect = bar;
        }
    }
}
