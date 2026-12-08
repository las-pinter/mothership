using System.Collections.Generic;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Game.Sandbox;
using Mothership.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mothership.Game.Showcase
{
    /// <summary>
    /// Plays a <see cref="ScenarioAsset"/> in the Showcase scene: each step runs once the sim time since the start
    /// reaches its time, through the same calls the panels and command input use; the game pauses after the last
    /// step. <see cref="scenario"/> and <see cref="restart"/> are plain fields so they can be set from outside the
    /// game (the Inspector or an editor tool); a restart reloads the scene and starts the chosen scenario fresh.
    /// </summary>
    public sealed class ScenarioRunner : MonoBehaviour
    {
        private const int HullNode = 0;

        /// <summary>The scenario to play after the next (re)load; carried across the scene reload.</summary>
        private static int s_next = -1;

        [SerializeField] private ScenarioAsset[] scenarios = new ScenarioAsset[0];

        [Tooltip("Index of the scenario that plays; set it and tick Restart to switch.")]
        public int scenario;

        [Tooltip("Reloads the scene and plays the chosen scenario from the start; clears itself.")]
        public bool restart;

        private SandboxGame _game;
        private ShipBuilder _builder;
        private OrbitCamera _camera;
        private ScenarioAsset _current;
        private long _startTick = -1;
        private int _nextStep;

        public IReadOnlyList<ScenarioAsset> Scenarios => scenarios;

        /// <summary>The scenario being played, or null before the sim is ready.</summary>
        public ScenarioAsset Current => _current;

        /// <summary>Sim seconds since the scenario started.</summary>
        public float Elapsed => _startTick < 0 ? 0f : (_game.World.Tick - _startTick) * _game.World.StepSeconds;

        /// <summary>True once every step has run and the game was paused.</summary>
        public bool Finished { get; private set; }

        /// <summary>Messages for steps that could not run (missing slot, no factory, empty selection).</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>Picks a scenario and reloads the scene to play it from the start.</summary>
        public void Play(int index)
        {
            scenario = index;
            restart = true;
        }

        private void Awake()
        {
            if (s_next >= 0)
            {
                scenario = s_next;
                s_next = -1;
            }
        }

        private void Update()
        {
            if (restart)
            {
                restart = false;
                s_next = scenario;
                Reload(gameObject.scene.path);
                return;
            }

            ApplyDue();
        }

        /// <summary>Reloads the scene by path. In the Editor this works without the scene being in the build
        /// settings; a player build would need it listed there.</summary>
        private static void Reload(string path)
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(path);
#endif
        }

        /// <summary>Clears the carried-over choice when play mode starts without a domain reload.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_next = -1;

        /// <summary>Starts the scenario once the sim exists, then runs every step that is due. Tests call it after
        /// advancing the sim by hand.</summary>
        public void ApplyDue()
        {
            if (_current == null && !TryBegin())
            {
                return;
            }

            var steps = _current.steps;
            while (_nextStep < steps.Count && steps[_nextStep].time <= Elapsed)
            {
                Apply(steps[_nextStep]);
                _nextStep++;
            }

            if (!Finished && _nextStep >= steps.Count)
            {
                Finished = true;
                _game.Clock.SetPaused(true);
            }
        }

        private bool TryBegin()
        {
            _game = _game != null ? _game : FindAnyObjectByType<SandboxGame>();
            _builder = _builder != null ? _builder : FindAnyObjectByType<ShipBuilder>();
            if (_game == null || _game.World == null || _builder == null || scenarios.Length == 0)
            {
                return false;
            }

            var main = UnityEngine.Camera.main;
            _camera = main != null ? main.GetComponent<OrbitCamera>() : null;
            _current = scenarios[Mathf.Clamp(scenario, 0, scenarios.Length - 1)];
            if (_current == null)
            {
                enabled = false;
                Debug.LogError($"Showcase: scenario slot {scenario} is empty");
                return false;
            }

            _startTick = _game.World.Tick;
            _nextStep = 0;
            foreach (var problem in _current.Validate(ScenarioAsset.HullSlotNames(_builder.Tree)))
            {
                Report(problem);
            }

            return true;
        }

        private void Apply(ScenarioStep step)
        {
            var world = _game.World;
            var fleet = world.Fleet;
            switch (step.kind)
            {
                case StepKind.PlacePart:
                    PlacePart(step);
                    break;
                case StepKind.AddCivilians:
                    _game.Hub.AddCivilians(step.count);
                    break;
                case StepKind.AddShips:
                    var def = step.shipClass.ToSim();
                    for (var i = 0; i < step.count; i++)
                    {
                        if (fleet.Spawn(def) < 0)
                        {
                            Report($"{_current.name}: cannot add {step.shipClass.displayName} (no Launch Bay, no crew or fleet full)");
                            break;
                        }
                    }

                    break;
                case StepKind.QueueBuild:
                    QueueBuild(step);
                    break;
                case StepKind.Select:
                    _game.Commands.Selection.Box(ShipsOf(step.shipClass), false);
                    break;
                case StepKind.Order:
                    GiveOrder(step);
                    break;
                case StepKind.Camera:
                    if (_camera != null)
                    {
                        _camera.Set(step.point, step.distance, step.yaw, step.pitch);
                    }

                    break;
                case StepKind.Speed:
                    _game.Clock.SetSpeed(step.speed);
                    break;
                case StepKind.Pause:
                    _game.Clock.SetPaused(true);
                    break;
                case StepKind.AddEnemies:
                    var spawned = world.Enemies.Spawn(step.shipClass.ToSim(), step.count, PartConverter.ToSim(step.point)).Length;
                    if (spawned < step.count)
                    {
                        Report($"{_current.name}: only {spawned} of {step.count} enemy {step.shipClass.displayName} ships (enemy cap)");
                    }

                    break;
                case StepKind.Stance:
                    var selected = _game.Commands.Selection.Ships;
                    if (selected.Count == 0)
                    {
                        Report($"{_current.name}: stance at {step.time} s with nothing selected");
                        break;
                    }

                    fleet.SetStance(new List<int>(selected), step.stance);
                    break;
            }
        }

        private void PlacePart(ScenarioStep step)
        {
            var slot = ScenarioAsset.HullSlot(_builder.Tree, step.slot);
            if (slot < 0 || step.part == null)
            {
                return; // reported by Validate
            }

            var result = _builder.Attach(HullNode, slot, step.part, out _, step.asSite);
            if (result != AttachResult.Ok)
            {
                Report($"{_current.name}: {step.part.displayName} on '{step.slot}' failed: {result}");
            }
        }

        private void QueueBuild(ScenarioStep step)
        {
            var production = _game.World.Production;
            foreach (var factory in production.Factories)
            {
                if (production.DefOf(factory).CanBuild(step.shipClass.role)
                    && production.Enqueue(factory, step.shipClass.ToSim(), step.count))
                {
                    return;
                }
            }

            Report($"{_current.name}: no built factory takes {step.shipClass.displayName}");
        }

        private void GiveOrder(ScenarioStep step)
        {
            var commands = _game.Commands;
            var ships = new List<int>(commands.Selection.Ships);
            if (ships.Count == 0)
            {
                Report($"{_current.name}: {step.order} order at {step.time} s with nothing selected");
                return;
            }

            var fleet = _game.World.Fleet;
            commands.ShowHeadings();
            switch (step.order)
            {
                case ScenarioOrder.Move:
                    fleet.Order(OrderKind.Move, ships, PartConverter.ToSim(step.point));
                    break;
                case ScenarioOrder.Patrol:
                    var points = new List<System.Numerics.Vector3>();
                    foreach (var waypoint in step.waypoints)
                    {
                        points.Add(PartConverter.ToSim(waypoint));
                    }

                    fleet.Patrol(ships, points);
                    break;
                case ScenarioOrder.Mine:
                    var rocks = _game.World.Asteroids;
                    if (rocks.Count == 0)
                    {
                        Report($"{_current.name}: mine order at {step.time} s with no asteroids");
                        break;
                    }

                    fleet.Order(OrderKind.Mine, ships, rocks[Mathf.Clamp(step.asteroid, 0, rocks.Count - 1)]);
                    break;
                case ScenarioOrder.Dock:
                    fleet.Order(OrderKind.Dock, ships);
                    break;
                case ScenarioOrder.Launch:
                    fleet.Order(OrderKind.Launch, ships);
                    break;
                case ScenarioOrder.Guard:
                    fleet.Order(OrderKind.Guard, ships);
                    break;
                case ScenarioOrder.Attack:
                    var enemy = NearestEnemy(PartConverter.ToSim(step.point));
                    if (enemy < 0)
                    {
                        Report($"{_current.name}: attack order at {step.time} s with no enemy");
                        break;
                    }

                    fleet.Attack(ships, enemy);
                    break;
                case ScenarioOrder.Collect:
                    var pod = NearestDryPod(PartConverter.ToSim(step.point));
                    if (pod < 0)
                    {
                        Report($"{_current.name}: collect order at {step.time} s with no dry pod");
                        break;
                    }

                    fleet.Collect(ships, pod);
                    break;
            }
        }

        /// <summary>The visible enemy ship nearest the point, or -1.</summary>
        private int NearestEnemy(System.Numerics.Vector3 point)
        {
            var enemies = _game.World.Enemies;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                var d = System.Numerics.Vector3.Distance(enemies.Positions[ship], point);
                if (enemies.IsVisible(ship) && d < bestDistance)
                {
                    best = ship;
                    bestDistance = d;
                }
            }

            return best;
        }

        /// <summary>The dry (stranded) pod nearest the point, or -1.</summary>
        private int NearestDryPod(System.Numerics.Vector3 point)
        {
            var pods = _game.World.Pods;
            var best = -1;
            var bestDistance = float.MaxValue;
            for (var pod = 0; pod < pods.Count; pod++)
            {
                var d = System.Numerics.Vector3.Distance(pods.Positions[pod], point);
                if (pods.StateOf(pod) == PodState.Stranded && d < bestDistance)
                {
                    best = pod;
                    bestDistance = d;
                }
            }

            return best;
        }

        /// <summary>The player ships of a class (all of them when the class is null), in id order.</summary>
        private List<int> ShipsOf(ShipClassAsset shipClass)
        {
            var fleet = _game.World.Fleet;
            var ships = new List<int>();
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (shipClass == null || fleet.ClassOf(ship).Id == shipClass.id)
                {
                    ships.Add(ship);
                }
            }

            return ships;
        }

        private void Report(string problem)
        {
            Problems.Add(problem);
            Debug.LogWarning(problem);
        }
    }
}
