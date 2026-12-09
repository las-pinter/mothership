using System.Collections;
using System.Linq;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Game.Sandbox;
using Mothership.Game.Showcase;
using Mothership.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mothership.Game.Tests
{
    public class ShowcaseTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Showcase.unity";
        private const int ScenarioCount = 11;

        private SandboxGame _game;
        private ShipBuilder _builder;
        private ScenarioRunner _runner;

        private static int[] ScenarioIndices => Enumerable.Range(0, ScenarioCount).ToArray();

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("needs the editor to load the scene by path");
#endif
            yield return null;
            Find();
            Assert.That(_runner, Is.Not.Null, "ScenarioRunner in " + ScenePath);
        }

        private void Find()
        {
            _game = Object.FindAnyObjectByType<SandboxGame>();
            _builder = Object.FindAnyObjectByType<ShipBuilder>();
            _runner = Object.FindAnyObjectByType<ScenarioRunner>();
        }

        /// <summary>The index of the scenario asset with this name in the scene's list.</summary>
        private int IndexOf(string assetName)
        {
            var index = _runner.Scenarios.ToList().FindIndex(s => s.name == assetName);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), assetName + " in the scene's scenarios");
            return index;
        }

        /// <summary>Restarts the scene with the given scenario and waits until it has begun.</summary>
        private IEnumerator Play(int index)
        {
            var expected = _runner.Scenarios[index];
            _runner.Play(index);
            for (var frame = 0; frame < 30; frame++)
            {
                yield return null;
                Find();
                if (_runner != null && _runner.Current == expected && _runner.Elapsed < 1f)
                {
                    yield break;
                }
            }

            Assert.Fail($"scenario {index} did not start after a restart");
        }

        /// <summary>Runs the sim step by step, applying due steps, until the scenario has finished.</summary>
        private void RunToEnd()
        {
            var limit = Mathf.CeilToInt(_runner.Current.Duration / _game.World.StepSeconds) + 30;
            for (var step = 0; step < limit && !_runner.Finished; step++)
            {
                _game.Advance(1);
                _runner.ApplyDue();
            }

            Assert.That(_runner.Finished, Is.True, "the scenario ran all its steps");
        }

        [Test]
        public void TheSceneOffersTheScenarios()
        {
            Assert.That(_runner.Scenarios.Count, Is.EqualTo(ScenarioCount));
            Assert.That(_runner.Scenarios.Select(s => s.displayName), Is.EqualTo(new[]
            {
                "Factory release", "Drone construction", "Bay doors and lights", "Hull skirting and lines", "Parade",
                "Fighter skirmish", "Turret defence", "Wrecks and pods", "Capture", "Civilians flee", "Hull traffic",
            }));
        }

        [UnityTest]
        public IEnumerator EveryScenario_ReachesItsExpectedEndState([ValueSource(nameof(ScenarioIndices))] int index)
        {
            yield return Play(index);
            var scenario = _runner.Current;
            while (_runner.Elapsed < 1f && !_runner.Finished)
            {
                _game.Advance(1);
                _runner.ApplyDue(); // every step at 0 s has run: net changes count from here
            }

            var netAtStart = _game.World.LanesVersion;
            RunToEnd();

            Assert.That(_runner.Problems, Is.Empty, scenario.name + " ran every step cleanly");
            Assert.That(_game.Clock.Paused, Is.True, "paused after the last step");
            var fleet = _game.World.Fleet;
            foreach (var expected in scenario.expectedShips)
            {
                var ships = Enumerable.Range(0, fleet.Count).Where(s => fleet.ClassOf(s).Id == expected.shipClass.id).ToArray();
                Assert.That(ships.Length, Is.EqualTo(expected.count), $"{scenario.name}: {expected.shipClass.displayName} ships");
                Assert.That(ships.Count(fleet.IsVisible), Is.EqualTo(expected.outside), $"{scenario.name}: {expected.shipClass.displayName} ships outside");
            }

            if (scenario.expectedSites >= 0)
            {
                Assert.That(_builder.Tree.SiteCount, Is.EqualTo(scenario.expectedSites), $"{scenario.name}: sites left");
            }

            var world = _game.World;
            if (scenario.expectedEnemies >= 0)
            {
                Assert.That(world.Enemies.Alive, Is.EqualTo(scenario.expectedEnemies), $"{scenario.name}: enemies alive");
            }

            if (scenario.expectedWrecks >= 0)
            {
                Assert.That(world.Wrecks.Alive, Is.EqualTo(scenario.expectedWrecks), $"{scenario.name}: wrecks");
            }

            if (scenario.expectedCapturedCrew >= 0)
            {
                Assert.That(world.Pods.CapturedCrew, Is.EqualTo(scenario.expectedCapturedCrew), $"{scenario.name}: captured crew");
            }

            if (scenario.minDoorStops >= 0)
            {
                Assert.That(world.Hub.DoorStops, Is.GreaterThanOrEqualTo(scenario.minDoorStops), $"{scenario.name}: door stops");
            }

            if (scenario.minNetChanges >= 0)
            {
                Assert.That(world.LanesVersion - netAtStart, Is.GreaterThanOrEqualTo(scenario.minNetChanges), $"{scenario.name}: lane net changes");
            }

            // M6b: whatever the scenario, no flying civilian ends up inside the hull.
            var boxes = world.Tree.NodeIds.Where(world.Tree.IsBuilt).SelectMany(world.Tree.WorldBoxes).ToArray();
            var hub = world.Hub;
            var inside = Enumerable.Range(0, hub.Count).Count(s => hub.StateOf(s) == CivilianState.Flying && boxes.Any(b => Inside(b, hub.Positions[s])));
            Assert.That(inside, Is.Zero, $"{scenario.name}: flying civilians inside the hull");
        }

        private static bool Inside(OrientedBox box, System.Numerics.Vector3 p)
        {
            var local = System.Numerics.Vector3.Transform(p - box.Center, System.Numerics.Quaternion.Conjugate(box.Rotation));
            return System.Math.Abs(local.X) < box.HalfExtents.X && System.Math.Abs(local.Y) < box.HalfExtents.Y
                && System.Math.Abs(local.Z) < box.HalfExtents.Z;
        }

        [UnityTest]
        public IEnumerator TheFighterSkirmish_SetsTheStance_AndAttacksTheNearestEnemy()
        {
            yield return Play(IndexOf("FighterSkirmish"));
            var attack = _runner.Current.steps.Single(s => s.kind == StepKind.Order && s.order == ScenarioOrder.Attack);
            var fleet = _game.World.Fleet;
            var steps = Mathf.CeilToInt((attack.time + 0.5f) / _game.World.StepSeconds);
            for (var step = 0; step < steps; step++)
            {
                _game.Advance(1);
                _runner.ApplyDue();
            }

            var enemies = _game.World.Enemies;
            var target = Enumerable.Range(0, enemies.Count).Where(enemies.IsVisible)
                .OrderBy(e => System.Numerics.Vector3.Distance(enemies.Positions[e], PartConverter.ToSim(attack.point))).First();
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                Assert.That(fleet.StanceOf(ship), Is.EqualTo(Mothership.Sim.Stance.Aggressive), $"fighter {ship}");
                Assert.That(fleet.EngagedOf(ship), Is.EqualTo(target), $"fighter {ship} attacks the ordered enemy");
            }

            RunToEnd();
            Assert.That(_runner.Problems, Is.Empty);
        }

        [UnityTest]
        public IEnumerator TheTurretDefenceScenario_EndsWithTheMothershipHit()
        {
            yield return Play(IndexOf("TurretDefence"));
            RunToEnd();
            Assert.That(_game.World.MothershipHp, Is.LessThan(_game.World.MothershipMaxHp));
            Assert.That(_game.World.Lost, Is.False);
        }

        [UnityTest]
        public IEnumerator TheCiviliansFleeScenario_EndsWithTheCiviliansSheltering()
        {
            yield return Play(IndexOf("CiviliansFlee"));
            RunToEnd();
            Assert.That(_game.World.Hub.Sheltering, Is.True);
        }

        [UnityTest]
        public IEnumerator TheParadeScenario_EndsWithEveryShipHoldingItsSlot()
        {
            yield return Play(4);
            RunToEnd();
            var fleet = _game.World.Fleet;
            Assert.That(fleet.Count, Is.EqualTo(14));
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                Assert.That(fleet.HoldsParade(ship), Is.True, $"ship {ship} ({fleet.ClassOf(ship).Name}) {fleet.StateOf(ship)}");
                Assert.That(fleet.TryGetParadeSlot(ship, out var slot) && System.Numerics.Vector3.Distance(fleet.Positions[ship], slot) < 1f, Is.True, $"ship {ship} at its slot");
            }
        }

        [UnityTest]
        public IEnumerator Restart_PlaysTheScenarioAgainFromTheStart()
        {
            yield return Play(3);
            RunToEnd();
            Assert.That(_game.World.Fleet.Count, Is.EqualTo(3));

            yield return Play(3);
            Assert.That(_runner.Finished, Is.False);
            Assert.That(_game.Clock.Paused, Is.False, "a fresh scene runs");
            Assert.That(_game.World.Fleet.Count, Is.Zero, "the fleet starts empty again");
            RunToEnd();
            Assert.That(_game.World.Fleet.Count, Is.EqualTo(3), "the replay ends the same way");
        }

        [UnityTest]
        public IEnumerator SettingTheFields_StartsTheChosenScenario()
        {
            _runner.scenario = 2; // what an editor tool does: plain field sets, no method calls
            _runner.restart = true;
            for (var frame = 0; frame < 30 && (_runner == null || _runner.Current != _runner.Scenarios[2]); frame++)
            {
                yield return null;
                Find();
            }

            Assert.That(_runner.Current, Is.SameAs(_runner.Scenarios[2]));
            Assert.That(_runner.restart, Is.False, "the request clears itself");
        }

        [UnityTest]
        public IEnumerator ThePicker_BlocksWorldClicks()
        {
            yield return null;
            var panel = _runner.GetComponent<ShowcasePanel>();
            Assert.That(panel.Area.width, Is.GreaterThan(0f));
            Assert.That(_builder.IsBlocked(panel.Area.center), Is.True);
        }

        [UnityTest]
        public IEnumerator ThePicker_SitsBelowTheEnemiesPanel()
        {
            yield return null;
            yield return null;
            var panel = _runner.GetComponent<ShowcasePanel>();
            var enemies = _game.Panels.EnemiesArea;
            Assert.That(enemies.width, Is.GreaterThan(0f), "command mode shows the Enemies panel");
            Assert.That(panel.Area.Overlaps(enemies), Is.False);
            Assert.That(panel.Area.y, Is.GreaterThanOrEqualTo(enemies.yMax));
        }

        [Test]
        public void Validate_ReportsAMissingSlot_AndStepsOutOfOrder()
        {
            var scenario = ScriptableObject.CreateInstance<ScenarioAsset>();
            scenario.steps.Add(new ScenarioStep { time = 5f, kind = StepKind.PlacePart, part = _builder.Parts[0], slot = "Nowhere" });
            scenario.steps.Add(new ScenarioStep { time = 1f, kind = StepKind.Pause });
            var problems = scenario.Validate(ScenarioAsset.HullSlotNames(_builder.Tree));
            Assert.That(problems, Has.Some.Contains("no slot 'Nowhere'"));
            Assert.That(problems, Has.Some.Contains("time order"));
            Object.Destroy(scenario);
        }

        [Test]
        public void TheShippedScenarios_AreValid()
        {
            foreach (var scenario in _runner.Scenarios)
            {
                Assert.That(scenario.Validate(ScenarioAsset.HullSlotNames(_builder.Tree)), Is.Empty, scenario.name);
            }
        }
    }
}
