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

namespace Mothership.Game.Tests
{
    /// <summary>The panels' data in the sandbox scene: Add buttons, docked list, selection by class, fuel colours.</summary>
    public class SandboxPanelsTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Sandbox.unity";
        private SandboxGame _game;
        private ShipBuilder _builder;
        private SandboxPanels _panels;

        private Fleet Fleet => _game.World.Fleet;

        private ShipClassAsset Class(ShipRole role) => _game.ShipClasses.Single(c => c.role == role);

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
            _game.Clock.TogglePause(); // the tests step the sim themselves
        }

        private void AddLaunchBay()
        {
            var slot = Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == "Side Aft Starboard");
            Assert.That(_builder.Attach(ShipTree.HullNode, slot, _builder.Parts.Single(p => p.id == "launch-bay"), out _, asSite: false), Is.EqualTo(AttachResult.Ok));
            _game.Advance(1);
        }

        private int AddFactory(string id, string slotName)
        {
            var slot = Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == slotName);
            Assert.That(_builder.Attach(ShipTree.HullNode, slot, _builder.Parts.Single(p => p.id == id), out var node, asSite: false),
                Is.EqualTo(AttachResult.Ok));
            _game.Advance(1);
            return node;
        }

        [UnityTest]
        public IEnumerator ProductionPanel_QueuesAMiner_ThatJoinsTheFleet()
        {
            AddLaunchBay();
            var factory = AddFactory("utility-factory", "Side Fore Starboard");
            var production = _panels.Production;

            Assert.That(production.ClassesOf(factory).Select(c => c.role), Is.EqualTo(new[] { ShipRole.Miner, ShipRole.Tanker }));
            Assert.That(production.Enqueue(factory, Class(ShipRole.Fighter)), Is.False, "a Utility Factory builds no fighters");
            Assert.That((ProductionPanel.CountFor(false), ProductionPanel.CountFor(true)), Is.EqualTo((1, 5)));
            Assert.That(production.Enqueue(factory, Class(ShipRole.Miner), ProductionPanel.CountFor(shift: true)), Is.True);
            production.Cancel(factory, 4);
            _game.Advance(2);
            Assert.That(production.StatusText(factory), Does.StartWith("Building Miner"));

            _game.Advance(30 * 21);
            yield return null;

            Assert.That(Fleet.Count, Is.EqualTo(1));
            Assert.That(Fleet.ClassOf(0).Role, Is.EqualTo(ShipRole.Miner));
            Assert.That(_game.World.Production.QueueOf(factory).Count, Is.EqualTo(3), "five queued, one cancelled, one built");
        }

        [UnityTest]
        public IEnumerator ProductionPanel_ShowsNoCrew()
        {
            var factory = AddFactory("frigate-factory", "Top Fore");
            _game.Hub.TakeCrew(_game.Hub.Population - 5);
            _panels.Production.Enqueue(factory, Class(ShipRole.Frigate));

            _game.Advance(2);
            yield return null;

            Assert.That(_panels.Production.StatusText(factory), Does.StartWith("No crew"));
        }

        [UnityTest]
        public IEnumerator AddButtons_NeedALaunchBay_AndAddedShipsLaunch()
        {
            foreach (var shipClass in _game.ShipClasses)
            {
                var hint = shipClass.role == ShipRole.Frigate ? null : "Player ships need a Launch Bay.";
                Assert.That(_panels.AddHint(shipClass), Is.EqualTo(hint), "a frigate needs no bay: " + shipClass.id);
            }

            AddLaunchBay();
            foreach (var shipClass in _game.ShipClasses)
            {
                Assert.That(_panels.AddHint(shipClass), Is.Null);
            }

            var fighter = _panels.AddShip(Class(ShipRole.Fighter));
            Assert.That(fighter, Is.GreaterThanOrEqualTo(0));
            Assert.That(Fleet.IsVisible(fighter), Is.False, "starts inside");
            _game.Advance(30 * 10);
            Assert.That(Fleet.IsVisible(fighter), Is.True, "launched");
            yield return null;
        }

        [UnityTest]
        public IEnumerator FleetPanel_ListsDockedShipsByClass_SelectsAndLaunchesThem()
        {
            AddLaunchBay();
            var miners = new[] { _panels.AddShip(Class(ShipRole.Miner)), _panels.AddShip(Class(ShipRole.Miner)) };
            var tanker = _panels.AddShip(Class(ShipRole.Tanker));
            _game.Advance(30 * 20);
            Fleet.Order(OrderKind.Dock, miners.Append(tanker).ToArray());
            _game.Advance(30 * 120);

            Assert.That(_panels.Docked(ShipRole.Miner), Is.EqualTo(miners));
            Assert.That(_panels.Docked(ShipRole.Tanker), Is.EqualTo(new[] { tanker }));
            Assert.That(_panels.Docked(ShipRole.Fighter), Is.Empty);

            _panels.SelectDocked(ShipRole.Miner);
            Assert.That(_game.Commands.Selection.Ships, Is.EqualTo(miners));
            Assert.That(_panels.Selected(ShipRole.Miner), Is.EqualTo(miners));
            Assert.That(_panels.Selected(ShipRole.Tanker), Is.Empty);
            yield return null; // the panels draw with a selection without errors

            _panels.LaunchDocked(ShipRole.Miner);
            _game.Advance(30 * 20);
            Assert.That(_panels.Docked(ShipRole.Miner), Is.Empty);
            Assert.That(_panels.Docked(ShipRole.Tanker), Is.EqualTo(new[] { tanker }), "only the miners launch");
        }

        [Test]
        public void FuelColour_YellowBelowAQuarter_RedWhenStranded()
        {
            var normal = Color.green;
            Assert.That(SandboxPanels.FuelColor(0.5f, stranded: false, normal), Is.EqualTo(normal));
            Assert.That(SandboxPanels.FuelColor(0.24f, stranded: false, normal), Is.Not.EqualTo(normal));
            Assert.That(SandboxPanels.FuelColor(0.24f, stranded: false, normal).b, Is.LessThan(0.5f), "yellow");
            Assert.That(SandboxPanels.FuelColor(0f, stranded: true, normal).r, Is.EqualTo(1f));
            Assert.That(SandboxPanels.FuelColor(0f, stranded: true, normal).g, Is.LessThan(0.5f), "red");
        }

        [UnityTest]
        public IEnumerator Panels_BlockWorldClicks()
        {
            _panels.UpdateLayout();
            Assert.That(_builder.IsBlocked(new Vector2(Screen.width - 400, 40)), Is.True, "the top bar");
            Assert.That(_builder.IsBlocked(new Vector2(150, 116)), Is.True, "the fleet panel in command mode (below the top bar)");
            Assert.That(_builder.IsBlocked(new Vector2(Screen.width / 2f, Screen.height / 2f)), Is.False, "the middle of the screen");

            _builder.BuildMode = true;
            _panels.UpdateLayout();
            Assert.That(_builder.IsBlocked(new Vector2(150, 116)), Is.False, "no fleet panel in build mode");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheParadeButton_SitsInTheSelectionPanel_RightOfTheFuelBars()
        {
            var ship = _panels.AddShip(Class(ShipRole.Frigate)); // capital ships need no Launch Bay
            Assert.That(ship, Is.GreaterThanOrEqualTo(0));
            _game.Commands.Selection.Box(new[] { ship }, additive: false);
            _panels.UpdateLayout();
            yield return null;

            var panel = _panels.SelectionArea;
            var button = SandboxPanels.ParadeButton(panel);
            Assert.That(panel.width, Is.GreaterThan(0f), "a selection shows the panel");
            Assert.That(panel.Contains(button.min) && panel.Contains(button.max - Vector2.one), Is.True, "inside the panel");
            Assert.That(_builder.IsBlocked(button.center), Is.True, "a click on it is not a world click");
            Assert.That(button.x, Is.GreaterThan(panel.x + 120f + 24f), "room for at least one fuel bar left of it");
        }

        [Test]
        public void HubSettings_PassTheHpNumbersToTheSim()
        {
            var settings = ScriptableObject.CreateInstance<HubSettings>();
            settings.civilianHpSmall = 41f;
            settings.civilianHpMedium = 81f;
            settings.civilianHpLarge = 201f;
            settings.mothershipHp = 12345f;
            var config = settings.ToSim();
            Assert.That(new[] { config.CivilianHpSmall, config.CivilianHpMedium, config.CivilianHpLarge, config.MothershipHp },
                Is.EqualTo(new[] { 41f, 81f, 201f, 12345f }));
            Object.Destroy(settings);
        }

        [Test]
        public void HubSettings_PassTheStanceNumbersToTheSim()
        {
            var settings = ScriptableObject.CreateInstance<HubSettings>();
            settings.aggressiveSight = 2100f;
            settings.defensiveChase = 510f;
            settings.standoffShare = 0.7f;
            settings.retargetSeconds = 0.4f;
            var config = settings.ToSim();
            Assert.That(new[] { config.AggressiveSight, config.DefensiveChase, config.StandoffShare, config.RetargetSeconds },
                Is.EqualTo(new[] { 2100f, 510f, 0.7f, 0.4f }));
            Object.Destroy(settings);
        }

        [UnityTest]
        public IEnumerator TheLostScreen_ShowsWhenTheMothershipIsDestroyed_AndRestartStartsOver()
        {
            yield return null;
            Assert.That(_panels.ShowsLostScreen, Is.False);
            Assert.That(_game.World.DamageMothership(1e9f), Is.True);
            yield return null;
            Assert.That(_panels.ShowsLostScreen, Is.True);

            var old = _game;
            _game.Restart();
            for (var i = 0; i < 10 && (Object.FindAnyObjectByType<SandboxGame>() == null || Object.FindAnyObjectByType<SandboxGame>() == old); i++)
            {
                yield return null;
            }

            yield return null; // its Start runs
            var fresh = Object.FindAnyObjectByType<SandboxGame>();
            Assert.That(old == null, Is.True, "the old sandbox was destroyed by the reload");
            Assert.That(fresh != null, Is.True, "a fresh sandbox was loaded");
            Assert.That(fresh.World.Lost, Is.False);
            Assert.That(fresh.World.MothershipHp, Is.GreaterThan(0f));
            yield return null;
            Assert.That(fresh.Panels.ShowsLostScreen, Is.False);
        }

        [Test]
        public void HubSettings_PassTheThreatNumbersToTheSim()
        {
            var settings = ScriptableObject.CreateInstance<HubSettings>();
            settings.fleeRange = 1600f;
            settings.shelterSeconds = 12f;
            settings.repairShare = 0.03f;
            var config = settings.ToSim();
            Assert.That(new[] { config.FleeRange, config.ShelterSeconds, config.RepairShare }, Is.EqualTo(new[] { 1600f, 12f, 0.03f }));
            Object.Destroy(settings);
        }

        [Test]
        public void HubSettings_PassTheParadeNumbersToTheSim()
        {
            var settings = ScriptableObject.CreateInstance<HubSettings>();
            settings.paradeGap = 300f;
            settings.paradeColumns = 3;
            settings.fighterParadeSpacing = 50f;
            settings.frigateParadeSpacing = 200f;
            settings.utilityParadeSpacing = 70f;
            var config = settings.ToSim();
            Assert.That(config.ParadeGap, Is.EqualTo(300f));
            Assert.That(config.ParadeColumns, Is.EqualTo(3));
            Assert.That(config.FighterParadeSpacing, Is.EqualTo(50f));
            Assert.That(config.FrigateParadeSpacing, Is.EqualTo(200f));
            Assert.That(config.UtilityParadeSpacing, Is.EqualTo(70f));

            var outline = new[] { new System.Numerics.Vector2(-540f, -165f), new System.Numerics.Vector2(540f, 165f) };
            Assert.That(new ParadeLayout(outline, config).Slot(ShipRole.Fighter, 1).X, Is.EqualTo(840f), "a bigger gap moves the fighter block out");
            Object.Destroy(settings);
        }
    }
}
