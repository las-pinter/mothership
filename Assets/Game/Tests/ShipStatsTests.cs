using System.Collections;
using System.Linq;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Game.Sandbox;
using Mothership.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using SimVector3 = System.Numerics.Vector3;

namespace Mothership.Game.Tests
{
    /// <summary>Ship stats in the sandbox UI: the selection panel's stats line, the hover tooltip and HP bars.</summary>
    public class ShipStatsTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Sandbox.unity";
        private SandboxGame _game;
        private ShipBuilder _builder;
        private SandboxPanels _panels;
        private UnityEngine.Camera _view;

        private Fleet Fleet => _game.World.Fleet;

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
            _builder = Object.FindAnyObjectByType<ShipBuilder>();
            _panels = _game.Panels;
            _view = UnityEngine.Camera.main;
            _game.Clock.TogglePause(); // the tests step the sim themselves
            var slot = Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == "Side Aft Starboard");
            Assert.That(_builder.Attach(ShipTree.HullNode, slot, _builder.Parts.Single(p => p.id == "launch-bay"), out _, asSite: false),
                Is.EqualTo(AttachResult.Ok));
            _game.Advance(1); // player ships need a Launch Bay
        }

        /// <summary>Ships of the classes, launched and holding out at sea (docked ships take no damage).</summary>
        private int[] Out(params ShipClassDef[] classes)
        {
            var ships = classes.Select(def => Fleet.Spawn(def)).ToArray();
            Assert.That(ships, Has.All.GreaterThanOrEqualTo(0));
            Fleet.Order(OrderKind.Move, ships, new SimVector3(1500f, 0f, 0f));
            _game.Advance(30 * 120);
            Assert.That(ships.Select(Fleet.StateOf), Has.All.EqualTo(PlayerShipState.Idle), "out at their spots");
            return ships;
        }

        private Vector2 Screen(SimVector3 at)
        {
            var p = _view.WorldToScreenPoint(PartConverter.ToUnity(at));
            return new Vector2(p.x, p.y);
        }

        [UnityTest]
        public IEnumerator OneSelectedShip_ShowsClassHpSpeedFuelStanceAndWeapons()
        {
            var fighter = Class(ShipRole.Fighter);
            var ship = Out(fighter)[0];
            Fleet.Damage(ship, 20f);
            _game.Commands.Selection.Box(new[] { ship }, additive: false);

            var stats = _panels.SelectionStats;
            Assert.That(stats, Does.StartWith(fighter.Name));
            Assert.That(stats, Does.Contain($"HP {Mathf.CeilToInt(fighter.Hp - 20f)}/{Mathf.CeilToInt(fighter.Hp)}"));
            Assert.That(stats, Does.Contain($"speed {fighter.Speed:0.##} m/s"));
            Assert.That(Fleet.FuelOf(ship), Is.LessThan(1f), "it burnt some on the way out");
            Assert.That(stats, Does.Contain($"fuel {Mathf.RoundToInt(100f * Fleet.FuelOf(ship))}%"));
            Assert.That(stats, Does.Contain(Stance.Defensive.ToString()));
            var gun = fighter.Hardpoints[0].Weapon;
            Assert.That(stats, Does.Contain($"weapon: {gun.Damage:0.##} dmg, {gun.ShotsPerSecond:0.##}/s, {gun.Range:0.##} m"));
            yield return null;
        }

        [Test]
        public void Weapons_CountEqualOnes_AndAnUnarmedShipSaysSo()
        {
            var gun = new WeaponDef(15f, 1.5f, 900f, 700f);
            var cannon = new WeaponDef(120f, 0.25f, 1500f, 400f);
            var pose = new Mothership.Sim.Pose(SimVector3.Zero, System.Numerics.Quaternion.Identity);
            var armed = new ShipClassDef("x", "X", ShipRole.Frigate, SizeClass.Large, 50f, 600f, hardpoints: new[]
            {
                Hardpoint.Turret(pose, gun), Hardpoint.Turret(pose, cannon), Hardpoint.Turret(pose, new WeaponDef(15f, 1.5f, 900f, 700f)),
            });
            Assert.That(ShipStats.Weapons(armed), Is.EqualTo("weapons: 2x 15 dmg, 1.5/s, 900 m; 120 dmg, 0.25/s, 1500 m"));
            Assert.That(ShipStats.Weapons(new ShipClassDef("y", "Y", ShipRole.Tanker, SizeClass.Small, 50f, 600f)), Is.EqualTo("unarmed"));
        }

        [UnityTest]
        public IEnumerator AGroup_ShowsCountsPerClass_AndTotalHp()
        {
            var fighter = Class(ShipRole.Fighter);
            var tanker = Class(ShipRole.Tanker);
            var ships = Out(fighter, tanker, fighter);
            Fleet.Damage(ships[1], 50f);
            _game.Commands.Selection.Box(ships, additive: false);

            var max = 2 * fighter.Hp + tanker.Hp;
            Assert.That(_panels.SelectionStats,
                Is.EqualTo($"{fighter.Name} 2, {tanker.Name} 1   HP {Mathf.CeilToInt(max - 50f)}/{Mathf.CeilToInt(max)}"));
            _game.Commands.Selection.Box(new int[0], additive: false);
            Assert.That(_panels.SelectionStats, Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Hovering_ShowsClassAndHp_PlayerShipsFirst_ThenEnemies()
        {
            var fighter = Class(ShipRole.Fighter);
            var ship = Out(fighter)[0];

            var enemies = _game.World.Enemies;
            var enemy = enemies.Spawn(fighter, 1, new SimVector3(-2500f, 0f, 2500f))[0];
            enemies.Damage(enemy, 30f);
            var overlay = _panels.Stats;
            Assert.That(overlay.HoverText(Screen(Fleet.Positions[ship])),
                Is.EqualTo(ShipStats.Hover(fighter.Name, fighter.Hp, fighter.Hp)));
            Assert.That(overlay.HoverText(Screen(enemies.Positions[enemy])),
                Is.EqualTo(ShipStats.Hover("Enemy " + fighter.Name, fighter.Hp - 30f, fighter.Hp)));
            Assert.That(overlay.HoverText(Screen(new SimVector3(0f, 0f, -4000f))), Is.Null, "nothing there");
            yield return null;
        }

        [UnityTest]
        public IEnumerator OnlyDamagedShips_HaveAnHpBar()
        {
            var fighter = Class(ShipRole.Fighter);
            var enemies = _game.World.Enemies;
            var hit = enemies.Spawn(fighter, 1, new SimVector3(-2500f, 0f, 2500f))[0];
            enemies.Spawn(fighter, 1, new SimVector3(2500f, 0f, 2500f));
            var overlay = _panels.Stats;
            Assert.That(overlay.HpBars(), Is.Empty);

            enemies.Damage(hit, fighter.Hp * 0.5f);
            var bars = overlay.HpBars();
            Assert.That(bars, Has.Count.EqualTo(1));
            Assert.That(bars[0].Share, Is.EqualTo(0.5f).Within(1e-4f));
            var screen = Screen(enemies.Positions[hit]);
            Assert.That(bars[0].Point.x, Is.EqualTo(screen.x).Within(0.5f), "over the damaged one");
            Assert.That(ShipStats.HpColor(0.5f), Is.Not.EqualTo(ShipStats.HpColor(1f)));
            Assert.That(ShipStats.HpColor(0.2f), Is.Not.EqualTo(ShipStats.HpColor(0.5f)));
            yield return null;
        }
    }
}
