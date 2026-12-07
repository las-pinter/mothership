using System.Collections;
using System.Linq;
using Mothership.Game.Builder;
using Mothership.Game.Command;
using Mothership.Game.Parts;
using Mothership.Game.Sandbox;
using Mothership.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mothership.Game.Tests
{
    /// <summary>Drives the command-mode methods the mouse and keys call, in the sandbox scene.</summary>
    public class FleetCommandsTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Sandbox.unity";
        private static readonly ShipClassDef Fighter = new ShipClassDef("fighter", "Fighter", ShipRole.Fighter, SizeClass.Small, 120f, 1000f);
        private static readonly ShipClassDef Miner = new ShipClassDef("miner", "Miner", ShipRole.Miner, SizeClass.Medium, 60f, 240f, cargo: 10);
        private static readonly ShipClassDef Tanker = new ShipClassDef("tanker", "Tanker", ShipRole.Tanker, SizeClass.Medium, 50f, 300f,
            fuelCargoTanks: 4, pumpSecondsPerTank: 5f);

        private SandboxGame _game;
        private ShipBuilder _builder;
        private FleetCommands _commands;
        private UnityEngine.Camera _view;

        private Fleet Fleet => _game.World.Fleet;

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
            _commands = _game.Commands;
            _view = UnityEngine.Camera.main;
            _game.Clock.TogglePause(); // the tests step the sim themselves
            var slot = Enumerable.Range(0, _builder.Tree.Hull.Slots.Count).Single(i => _builder.Tree.Hull.Slots[i].Name == "Side Aft Starboard");
            Assert.That(_builder.Attach(ShipTree.HullNode, slot, _builder.Parts.Single(p => p.id == "launch-bay"), out _, asSite: false), Is.EqualTo(AttachResult.Ok));
            _game.Advance(1);
        }

        /// <summary>A ship of the class, launched and holding at the point.</summary>
        private int Ready(ShipClassDef def, Vector3 at)
        {
            var ship = Fleet.Spawn(def);
            Assert.That(ship, Is.GreaterThanOrEqualTo(0));
            Fleet.Order(OrderKind.Move, new[] { ship }, PartConverter.ToSim(at));
            _game.Advance(30 * 120);
            Assert.That(Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Idle), "holding at its spot");
            return ship;
        }

        private Vector2 Screen(Vector3 world)
        {
            var p = _view.WorldToScreenPoint(world);
            return new Vector2(p.x, p.y);
        }

        private Vector2 ScreenOf(int ship) => Screen(PartConverter.ToUnity(Fleet.Positions[ship]));

        [UnityTest]
        public IEnumerator LeftClick_Selects_ShiftAdds_AndAClickOnNothingClears()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var b = Ready(Fighter, new Vector3(1500f, 0f, 1500f));
            yield return null;

            _commands.LeftClick(ScreenOf(a), shift: false);
            Assert.That(_commands.Selection.Ships, Is.EqualTo(new[] { a }));
            _commands.LeftClick(ScreenOf(b), shift: true);
            Assert.That(_commands.Selection.Ships, Is.EqualTo(new[] { a, b }));
            _commands.LeftClick(ScreenOf(b), shift: false);
            Assert.That(_commands.Selection.Ships, Is.EqualTo(new[] { b }));
            _commands.LeftClick(Screen(new Vector3(-3000f, 0f, -3000f)), shift: true);
            Assert.That(_commands.Selection.Ships, Is.EqualTo(new[] { b }), "Shift keeps the selection");
            _commands.LeftClick(Screen(new Vector3(-3000f, 0f, -3000f)), shift: false);
            Assert.That(_commands.Selection.Ships, Is.Empty);
        }

        [UnityTest]
        public IEnumerator ABox_SelectsTheShipsInside()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var b = Ready(Fighter, new Vector3(1700f, 0f, 0f));
            var c = Ready(Fighter, new Vector3(-1500f, 0f, -1500f));
            yield return null;

            var pa = ScreenOf(a);
            var pb = ScreenOf(b);
            var box = Rect.MinMaxRect(Mathf.Min(pa.x, pb.x) - 10f, Mathf.Min(pa.y, pb.y) - 10f, Mathf.Max(pa.x, pb.x) + 10f, Mathf.Max(pa.y, pb.y) + 10f);
            _commands.BoxSelect(box, shift: false);
            Assert.That(_commands.Selection.Ships, Is.EquivalentTo(new[] { a, b }));
            Assert.That(_commands.Selection.Contains(c), Is.False);
        }

        [UnityTest]
        public IEnumerator RightClick_OnThePlane_MovesTheSelection()
        {
            var ship = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            yield return null;
            _commands.LeftClick(ScreenOf(ship), shift: false);
            var goal = new Vector3(1500f, 0f, 1500f);
            _commands.RightClick(Screen(goal), shift: false);
            _game.Advance(30 * 60);
            Assert.That(Vector3.Distance(PartConverter.ToUnity(Fleet.Positions[ship]), goal), Is.LessThan(30f));
        }

        [UnityTest]
        public IEnumerator HeadingLines_ShowAfterAnOrder_UntilDeselected_AndOnHover()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var b = Ready(Fighter, new Vector3(1500f, 0f, 800f));
            yield return null;
            _commands.Selection.Box(new[] { a, b }, additive: false);
            Assert.That(_commands.ShowsHeading(a), Is.False, "selecting alone shows nothing");

            _commands.RightClick(Screen(new Vector3(-1500f, 0f, 1500f)), shift: false);
            Assert.That(_commands.ShowsHeading(a) && _commands.ShowsHeading(b), Is.True, "ordered while selected");

            _commands.Selection.Click(a, additive: false); // b leaves the selection
            Assert.That(_commands.ShowsHeading(a), Is.True);
            Assert.That(_commands.ShowsHeading(b), Is.False, "deselected");
            _commands.Selection.Click(b, additive: true);
            Assert.That(_commands.ShowsHeading(b), Is.False, "selecting it again does not bring the line back");

            _commands.Hovered = _commands.ShipAt(ScreenOf(b));
            Assert.That(_commands.Hovered, Is.EqualTo(b));
            Assert.That(_commands.ShowsHeading(b), Is.True, "hovered");
        }

        [UnityTest]
        public IEnumerator RightClick_OnAShip_TankersRefuelIt_OthersEscortIt()
        {
            var leader = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var escort = Ready(Fighter, new Vector3(1500f, 0f, 800f));
            var tanker = Ready(Tanker, new Vector3(1500f, 0f, -800f));
            yield return null;
            _commands.Selection.Box(new[] { escort, tanker }, additive: false);
            _commands.RightClick(ScreenOf(leader), shift: false);
            _game.Advance(1);
            Assert.That(Fleet.MissionOf(escort), Is.EqualTo(ShipMission.Escort));
            Assert.That(Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.Refuel));
            Assert.That(Fleet.TargetOf(escort), Is.EqualTo(leader));
        }

        [UnityTest]
        public IEnumerator RightClick_OnTheMothership_Guards_AndWithShiftDocks()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var b = Ready(Fighter, new Vector3(1500f, 0f, 800f));
            yield return null;
            var hull = Screen(Vector3.zero);
            Assert.That(ScreenPicker.HitsMothership(_view, hull), Is.True, "the hull is at the centre");

            _commands.Selection.Box(new[] { a }, additive: false);
            _commands.RightClick(hull, shift: false);
            _commands.Selection.Box(new[] { b }, additive: false);
            _commands.RightClick(hull, shift: true);
            _game.Advance(1);
            Assert.That(Fleet.MissionOf(a), Is.EqualTo(ShipMission.Guard));
            Assert.That(Fleet.StateOf(b), Is.EqualTo(PlayerShipState.Inbound), "on its way to land");
        }

        [UnityTest]
        public IEnumerator RightClick_OnAnAsteroid_StartsMining()
        {
            var miner = Ready(Miner, new Vector3(-1500f, 0f, 0f));
            yield return null;
            var rocks = _game.World.Asteroids;
            var rock = Enumerable.Range(0, rocks.Count)
                .Select(i => (Index: i, Point: Screen(PartConverter.ToUnity(rocks[i])), Depth: _view.WorldToScreenPoint(PartConverter.ToUnity(rocks[i])).z))
                .Where(r => r.Depth > 0f && r.Point.x > 0 && r.Point.y > 0 && r.Point.x < UnityEngine.Screen.width && r.Point.y < UnityEngine.Screen.height)
                .First();
            _commands.Selection.Box(new[] { miner }, additive: false);
            _commands.RightClick(rock.Point, shift: false);
            _game.Advance(1);
            Assert.That(Fleet.MissionOf(miner), Is.EqualTo(ShipMission.Mine));
        }

        [UnityTest]
        public IEnumerator Patrol_TakesWaypointsUntilEnter_AndEscCancels()
        {
            var ship = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            yield return null;
            _commands.Selection.Box(new[] { ship }, additive: false);

            _commands.TogglePatrol();
            Assert.That(_commands.PatrolInput, Is.True);
            _commands.RightClick(Screen(new Vector3(1500f, 0f, 1000f)), shift: false);
            _commands.CancelPatrol();
            _game.Advance(1);
            Assert.That(Fleet.MissionOf(ship), Is.EqualTo(ShipMission.None), "Esc cancels");

            _commands.TogglePatrol();
            _commands.RightClick(Screen(new Vector3(1500f, 0f, 1000f)), shift: false);
            _commands.RightClick(Screen(new Vector3(2500f, 0f, 1000f)), shift: false);
            Assert.That(_commands.PatrolPoints.Count, Is.EqualTo(2));
            Assert.That(Fleet.MissionOf(ship), Is.EqualTo(ShipMission.None), "waypoints give no move order");
            _commands.CommitPatrol();
            _game.Advance(1);
            Assert.That(Fleet.MissionOf(ship), Is.EqualTo(ShipMission.Patrol));
            Assert.That(_commands.PatrolInput, Is.False);
        }

        [UnityTest]
        public IEnumerator F_CyclesTheFormation_AndL_LaunchesDockedShips()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var b = Ready(Fighter, new Vector3(1500f, 0f, 400f));
            yield return null;
            _commands.Selection.Box(new[] { a, b }, additive: false);
            _commands.CycleFormation();
            _game.Advance(1);
            Assert.That(Fleet.FormationOf(a), Is.EqualTo(FormationKind.Line));
            Assert.That(Fleet.FormationOf(b), Is.EqualTo(FormationKind.Line));

            Fleet.Order(OrderKind.Dock, new[] { a });
            _game.Advance(30 * 120);
            Assert.That(Fleet.StateOf(a), Is.EqualTo(PlayerShipState.Docked));
            _commands.Selection.Box(new[] { a }, additive: false);
            _commands.LaunchSelected();
            _game.Advance(30 * 10);
            Assert.That(Fleet.IsVisible(a), Is.True, "launched");
        }

        [UnityTest]
        public IEnumerator G_SendsTheSelectionToTheParade_AndDoesNothingWithoutOne()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 0f));
            var b = Ready(Fighter, new Vector3(1500f, 0f, 400f));
            yield return null;
            _commands.Selection.Clear();
            _commands.ParadeSelected();
            _game.Advance(1);
            Assert.That(Fleet.InParade(a) || Fleet.InParade(b), Is.False, "no selection: no order");

            _commands.Selection.Box(new[] { a, b }, additive: false);
            _commands.ParadeSelected();
            _game.Advance(1);
            Assert.That(Fleet.InParade(a) && Fleet.InParade(b), Is.True);
            Assert.That(_commands.ShowsHeading(a) && _commands.ShowsHeading(b), Is.True, "lines to their slots");
            _game.Advance(30 * 60);
            Assert.That(Fleet.HoldsParade(a) && Fleet.HoldsParade(b), Is.True, "holding their slots");
        }

        [UnityTest]
        public IEnumerator ControlGroups_SaveRecall_AndADoubleTapCentresTheCamera()
        {
            var a = Ready(Fighter, new Vector3(2500f, 0f, 2500f));
            var b = Ready(Fighter, new Vector3(2700f, 0f, 2500f));
            yield return null;
            _commands.Selection.Box(new[] { a, b }, additive: false);
            _commands.SaveGroup(3);
            _commands.Selection.Clear();

            _commands.RecallGroup(3, now: 10f);
            Assert.That(_commands.Selection.Ships, Is.EqualTo(new[] { a, b }));
            var orbit = _view.GetComponent<OrbitCamera>();
            Assert.That(orbit.Target, Is.EqualTo(Vector3.zero), "one tap does not move the camera");

            _commands.RecallGroup(3, now: 10.2f);
            Assert.That(Vector3.Distance(orbit.Target, new Vector3(2600f, 0f, 2500f)), Is.LessThan(100f));
        }

        private Vector2 ScreenOf(System.Numerics.Vector3 sim) => Screen(PartConverter.ToUnity(sim));

        [UnityTest]
        public IEnumerator StanceButtons_SetTheSelectionsStance_AndVCyclesIt()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 800f));
            var b = Ready(Fighter, new Vector3(1700f, 0f, 800f));
            _commands.Selection.Box(new[] { a, b }, additive: false);
            Assert.That(_commands.SharedStance(), Is.EqualTo(Stance.Defensive), "new ships start Defensive");

            _commands.SetStance(Stance.Passive);
            _game.Advance(1);
            Assert.That(new[] { Fleet.StanceOf(a), Fleet.StanceOf(b) }, Has.All.EqualTo(Stance.Passive));

            _commands.CycleStance();
            _game.Advance(1);
            Assert.That(_commands.SharedStance(), Is.EqualTo(Stance.Aggressive), "Aggressive, Defensive, Passive, then round");
            _commands.CycleStance();
            _game.Advance(1);
            Assert.That(_commands.SharedStance(), Is.EqualTo(Stance.Defensive));

            _commands.Selection.Click(a, additive: false);
            _commands.SetStance(Stance.Aggressive);
            _game.Advance(1);
            _commands.Selection.Box(new[] { a, b }, additive: false);
            Assert.That(_commands.SharedStance(), Is.Null, "a mix shows no stance");
            yield return null;
        }

        [UnityTest]
        public IEnumerator RightClickOnAnEnemy_Attacks()
        {
            var gun = _game.ShipClasses.Single(c => c.role == ShipRole.Fighter).ToSim();
            Assert.That(gun.Armed, Is.True);
            var ship = Ready(gun, new Vector3(1500f, 0f, 800f));
            Fleet.SetStance(new[] { ship }, Stance.Passive); // it would not go on its own
            var enemy = _game.World.Enemies.Spawn(Fighter, 1, new System.Numerics.Vector3(2600f, 0f, 2600f))[0];
            _game.Advance(1);
            Assert.That(Fleet.EngagedOf(ship), Is.EqualTo(-1));

            _commands.Selection.Click(ship, additive: false);
            _commands.RightClick(ScreenOf(_game.World.Enemies.Positions[enemy]), shift: false);
            _game.Advance(1);
            Assert.That(Fleet.EngagedOf(ship), Is.EqualTo(enemy));
            Assert.That(Fleet.StateOf(ship), Is.EqualTo(PlayerShipState.Engaging));
            yield return null;
        }

        [UnityTest]
        public IEnumerator RightClickOnADryPod_SendsTankersToCollectIt_OthersMoveThere()
        {
            var crewed = new ShipClassDef("crewed", "Crewed", ShipRole.Fighter, SizeClass.Small, 120f, 1000f, crew: 40);
            var tanker = Ready(Tanker, new Vector3(-1500f, 0f, 0f));
            var fighter = Ready(Fighter, new Vector3(-1500f, 0f, 300f));
            _game.World.Enemies.Damage(_game.World.Enemies.Spawn(crewed, 1, new System.Numerics.Vector3(0f, 0f, 2000f))[0], 1e6f);
            var pods = _game.World.Pods;
            var pod = Enumerable.Range(0, pods.Count).Last(pods.IsVisible);
            _game.Advance(30 * 40);
            Assert.That(pods.StateOf(pod), Is.EqualTo(PodState.Stranded));

            _commands.Selection.Click(fighter, additive: false);
            _commands.RightClick(ScreenOf(pods.Positions[pod]), shift: false);
            _game.Advance(1);
            Assert.That(Fleet.StateOf(fighter), Is.EqualTo(PlayerShipState.Moving), "no tanker: a move");

            _commands.Selection.Box(new[] { tanker, fighter }, additive: false);
            _commands.RightClick(ScreenOf(pods.Positions[pod]), shift: false);
            _game.Advance(1);
            Assert.That(Fleet.MissionOf(tanker), Is.EqualTo(ShipMission.Collect));
            Assert.That(Fleet.PodTargetOf(tanker), Is.EqualTo(pod));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ADestroyedShip_LeavesTheSelectionAndItsControlGroups()
        {
            var a = Ready(Fighter, new Vector3(1500f, 0f, 800f));
            var b = Ready(Fighter, new Vector3(1700f, 0f, 800f));
            _commands.Selection.Box(new[] { a, b }, additive: false);
            _commands.SaveGroup(1);
            Fleet.Damage(a, 1e6f);
            _game.Advance(1);
            Assert.That(_commands.Selection.Ships, Is.EqualTo(new[] { b }));
            Assert.That(_commands.Selection.Group(1), Is.EqualTo(new[] { b }));
            yield return null;
        }

        [UnityTest]
        public IEnumerator EnemiesPanel_PlacesTheChosenGroupWhereClicked_AndClearEmptiesTheWorld()
        {
            var panel = _game.Panels.Enemies;
            var enemies = _game.World.Enemies;
            Assert.That(panel.Classes.Select(c => c.role), Is.EqualTo(new[] { ShipRole.Fighter, ShipRole.Frigate }));
            Assert.That(EnemiesPanel.Counts, Is.EqualTo(new[] { 1, 5, 10 }));

            var at = new Vector3(1500f, 0f, 800f);
            _commands.LeftClick(Screen(at), shift: false);
            Assert.That(enemies.Alive, Is.Zero, "a click places nothing until Place is pressed");

            panel.ClassIndex = 1;
            panel.Count = 5;
            panel.Placing = true;
            _commands.LeftClick(Screen(at), shift: false);
            Assert.That(panel.Placing, Is.False, "one group per Place");
            Assert.That(enemies.Alive, Is.EqualTo(5));
            var point = PartConverter.ToSim(at);
            for (var ship = 0; ship < enemies.Count; ship++)
            {
                Assert.That(enemies.ClassOf(ship).Role, Is.EqualTo(ShipRole.Frigate));
                var d = enemies.Positions[ship] - point;
                Assert.That(new System.Numerics.Vector2(d.X, d.Z).Length(), Is.LessThan(400f), "around the clicked point");
            }

            enemies.Damage(0, 1e6f);
            Assert.That(_game.World.Wrecks.Alive, Is.EqualTo(1));
            panel.ClearEnemies();
            Assert.That(enemies.Alive, Is.Zero);
            Assert.That(Enumerable.Range(0, _game.World.Pods.Count).Count(p => _game.World.Pods.IsVisible(p)), Is.Zero, "enemy pods go too");
            panel.ClearWrecks();
            Assert.That(_game.World.Wrecks.Alive, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Panning_MovesTheCameraOnThePlane_AlongTheView()
        {
            var orbit = _view.GetComponent<OrbitCamera>();
            orbit.Set(Vector3.zero, 1000f, 0f, 45f); // yaw 0: looking along +z
            orbit.Pan(new Vector2(0f, 1f), 0.5f);
            Assert.That(orbit.Target.z, Is.GreaterThan(100f), "W moves forward");
            Assert.That(orbit.Target.x, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(orbit.Target.y, Is.EqualTo(0f).Within(1e-3f), "on the plane");
            var forward = orbit.Target.z;

            orbit.Set(Vector3.zero, 4000f, 0f, 45f);
            orbit.Pan(new Vector2(1f, 0f), 0.5f);
            Assert.That(orbit.Target.x, Is.EqualTo(4f * forward).Within(1f), "D moves right, faster when zoomed out");
            yield return null;
        }

        [UnityTest]
        public IEnumerator AltClickFollowsAShip_UntilPanningHomeOrItIsGone()
        {
            var enemies = _game.World.Enemies;
            var enemy = enemies.Spawn(Fighter, 1, new System.Numerics.Vector3(1500f, 0f, 1500f))[0];
            enemies.Move(new[] { enemy }, new System.Numerics.Vector3(3000f, 0f, 1500f));
            _game.Advance(1);
            var orbit = _view.GetComponent<OrbitCamera>();
            yield return null;

            Assert.That(_commands.FollowAt(Screen(new Vector3(-4000f, 0f, -4000f))), Is.False, "nothing there");
            Assert.That(_commands.FollowAt(Screen(PartConverter.ToUnity(enemies.Positions[enemy]))), Is.True);
            _game.Advance(30 * 5);
            yield return null;
            var at = PartConverter.ToUnity(enemies.Positions[enemy]);
            Assert.That(at.x, Is.GreaterThan(1900f), "it moved on");
            Assert.That(Vector3.Distance(orbit.Target, at), Is.LessThan(10f), "the camera went with it");

            orbit.Pan(new Vector2(1f, 0f), 0.1f);
            Assert.That(orbit.IsFollowing, Is.False, "panning stops following");

            Assert.That(_commands.FollowAt(Screen(at)), Is.True);
            _commands.FocusMothership();
            Assert.That(orbit.IsFollowing, Is.False, "Home stops following");
            Assert.That(orbit.Target, Is.EqualTo(Vector3.zero));

            yield return null;
            Assert.That(_commands.FollowAt(Screen(PartConverter.ToUnity(enemies.Positions[enemy]))), Is.True);
            enemies.Damage(enemy, 1e6f);
            yield return null;
            Assert.That(orbit.IsFollowing, Is.False, "a destroyed ship is no longer followed");
        }
    }
}
