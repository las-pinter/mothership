using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mothership.Game.Sandbox;
using Mothership.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using SimVector3 = System.Numerics.Vector3;

namespace Mothership.Game.Tests
{
    /// <summary>The shapes and colours of combat in the sandbox scene: enemies, tracers, wrecks, pods and flashes.
    /// Whether they look right is for a person to judge; these tests check what is drawn.</summary>
    public class CombatVisualsTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Sandbox.unity";
        private SandboxGame _game;

        private World World => _game.World;
        private CombatVisuals Combat => _game.Combat;

        private ShipClassDef Class(ShipRole role) => _game.ShipClasses.Single(c => c.role == role).ToSim();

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
            _game = Object.FindAnyObjectByType<SandboxGame>();
            _game.Clock.TogglePause(); // the tests step the sim themselves
        }

        /// <summary>Every shape the combat visuals hand out for one frame.</summary>
        private List<(Color Color, Matrix4x4 Matrix)> Shapes(float time = 0f)
        {
            var shapes = new List<(Color, Matrix4x4)>();
            Combat.Draw(World, _game.Models, (color, matrix) => shapes.Add((color, matrix)), 1f, time);
            return shapes;
        }

        private int Count(Color color, float time = 0f) => Shapes(time).Count(s => s.Color == color);

        [UnityTest]
        public IEnumerator Enemies_AreRed_AndTheFrigateUsesItsModel()
        {
            var frigate = Class(ShipRole.Frigate);
            Assert.That(_game.Models.BoxCount(frigate.Id), Is.GreaterThan(1), "the frigate has a model");
            World.Enemies.Spawn(Class(ShipRole.Fighter), 1, new SimVector3(3000f, 0f, 0f));
            World.Enemies.Spawn(frigate, 1, new SimVector3(-3000f, 0f, 0f));
            _game.Advance(1);

            Assert.That(Count(CombatVisuals.EnemyColor), Is.EqualTo(1 + _game.Models.BoxCount(frigate.Id)));
            World.Enemies.Clear();
            Assert.That(Count(CombatVisuals.EnemyColor), Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Shots_AreStreaks_CyanForThePlayerSide_OrangeForEnemies()
        {
            var gun = new WeaponDef(1f, 1f, 3000f, 600f);
            World.Shots.Fire(new BodyRef(BodyKind.Player, 0), new SimVector3(3000f, 0f, 3000f), SimVector3.UnitX, gun);
            World.Shots.Fire(new BodyRef(BodyKind.Mothership, 0), new SimVector3(3000f, 0f, 3200f), SimVector3.UnitX, gun);
            World.Shots.Fire(new BodyRef(BodyKind.Enemy, 0), new SimVector3(-3000f, 0f, 3000f), -SimVector3.UnitX, gun);
            _game.Advance(1);

            var shapes = Shapes();
            var cyan = shapes.Where(s => s.Color == CombatVisuals.PlayerTracerColor).ToArray();
            Assert.That(cyan, Has.Length.EqualTo(2));
            Assert.That(shapes.Count(s => s.Color == CombatVisuals.EnemyTracerColor), Is.EqualTo(1));
            var scale = cyan[0].Matrix.lossyScale;
            Assert.That(scale.z, Is.GreaterThan(5f * scale.x), "a long thin streak");
            var along = cyan[0].Matrix.MultiplyVector(Vector3.forward).normalized;
            Assert.That(Vector3.Dot(along, Vector3.right), Is.GreaterThan(0.99f), "pointing the way it flies");
            yield return null;
        }

        [UnityTest]
        public IEnumerator AWreck_IsDarkGrey_AndDarkerAfterHits()
        {
            var frigate = Class(ShipRole.Frigate);
            World.Enemies.Damage(World.Enemies.Spawn(frigate, 1, new SimVector3(3000f, 0f, 0f))[0], 1e6f);
            var wreck = Enumerable.Range(0, World.Wrecks.Count).Single(World.Wrecks.IsAlive);
            var max = World.Wrecks.MaxHpOf(wreck);
            var fresh = CombatVisuals.WreckColor(max, max);
            Assert.That(Count(fresh), Is.EqualTo(_game.Models.BoxCount(frigate.Id)), "the frigate's model, in grey");

            World.Wrecks.Damage(wreck, max * 0.6f);
            var hit = CombatVisuals.WreckColor(World.Wrecks.HpOf(wreck), max);
            Assert.That(hit.grayscale, Is.LessThan(fresh.grayscale));
            Assert.That(Count(hit), Is.EqualTo(_game.Models.BoxCount(frigate.Id)));
            Assert.That(Count(fresh), Is.Zero);
            yield return null;
        }

        [Test]
        public void WreckColors_GetDarker_InAFewShades()
        {
            var colors = Enumerable.Range(0, 101).Select(i => CombatVisuals.WreckColor(100f - i, 100f)).ToArray();
            for (var i = 1; i < colors.Length; i++)
            {
                Assert.That(colors[i].grayscale, Is.LessThanOrEqualTo(colors[i - 1].grayscale));
            }

            Assert.That(colors.Distinct().Count(), Is.EqualTo(CombatVisuals.WreckShades));
        }

        [UnityTest]
        public IEnumerator ADestruction_FlashesOnce_ThenFades()
        {
            var crewless = new ShipClassDef("crewless", "Crewless", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: 0);
            var enemy = World.Enemies.Spawn(crewless, 1, new SimVector3(3000f, 0f, 0f))[0]; // no pod: pods are white too
            _game.Advance(1);
            World.Enemies.Damage(enemy, 1e6f); // between steps: listed until the next step starts
            _game.Advance(3);

            Assert.That(Combat.Flashes, Has.Count.EqualTo(1));
            Assert.That(Combat.Flashes[0].Position, Is.EqualTo(new Vector3(3000f, 0f, 0f)).Using(Vector3EqualityComparer(20f)), "where it died");
            Assert.That(Count(CombatVisuals.FlashColor), Is.EqualTo(1));
            Combat.Age(CombatVisuals.FlashSeconds);
            Assert.That(Combat.Flashes, Is.Empty);

            // Destroyed during a step: listed after that step and seen again before the next one, still one flash.
            var target = World.Enemies.Spawn(crewless, 1, new SimVector3(-3000f, 0f, 0f))[0];
            _game.Advance(1);
            var at = World.Enemies.Positions[target];
            World.Shots.Fire(new BodyRef(BodyKind.Player, 0), at + new SimVector3(0f, 0f, 100f), -SimVector3.UnitZ,
                new WeaponDef(1e6f, 1f, 500f, 3000f));
            _game.Advance(3);
            Assert.That(World.Enemies.IsVisible(target), Is.False, "the shot destroyed it");
            Assert.That(Combat.Flashes, Has.Count.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pods_AreWhiteDots_AndDryOnesBlink()
        {
            var crewed = new ShipClassDef("crewed", "Crewed", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: 40);
            World.Enemies.Damage(World.Enemies.Spawn(crewed, 1, new SimVector3(0f, 0f, 2000f))[0], 1e6f);
            var pods = World.Pods;
            var pod = Enumerable.Range(0, pods.Count).Single(pods.IsVisible);
            Combat.Age(CombatVisuals.FlashSeconds); // the flash is white too
            Assert.That(pods.StateOf(pod), Is.EqualTo(PodState.Flying));
            Assert.That(Count(CombatVisuals.PodColor, time: 0f), Is.EqualTo(1));
            Assert.That(Count(CombatVisuals.PodColor, time: 0.3f), Is.EqualTo(1), "a flying pod does not blink");

            _game.Advance(30 * 40);
            Assert.That(pods.StateOf(pod), Is.EqualTo(PodState.Stranded));
            Combat.Age(CombatVisuals.FlashSeconds);
            Assert.That(Count(CombatVisuals.PodColor, time: 0f), Is.EqualTo(1));
            Assert.That(Count(CombatVisuals.PodColor, time: 0.3f), Is.Zero, "a dry pod blinks");
            yield return null;
        }

        private static UnityEngine.TestTools.Utils.Vector3EqualityComparer Vector3EqualityComparer(float error) =>
            new UnityEngine.TestTools.Utils.Vector3EqualityComparer(error);
    }
}
