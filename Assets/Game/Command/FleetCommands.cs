using System.Collections.Generic;
using Mothership.Game.Builder;
using Mothership.Game.Parts;
using Mothership.Game.Sandbox;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Command
{
    /// <summary>
    /// Command mode of the sandbox (build mode off): mouse and keys select player ships and give them orders.
    /// Left click selects, left drag box-selects, Shift adds. A right click (a press and release that barely moves;
    /// a longer drag orbits the camera) gives the context order for the selection: on an own ship tankers refuel it
    /// and the others escort it; on an enemy the armed ones attack it; on a dry escape pod tankers collect it (without a
    /// tanker the selection moves there); on the mothership they guard it, or dock with Shift; on an asteroid miners mine
    /// it and the others move there; elsewhere they move. P, right clicks and Enter (or P) set a patrol, Esc cancels.
    /// The stance buttons set the selection's stance and V cycles it. F cycles the formation, L launches docked ships,
    /// Ctrl+digit saves a control group, the digit recalls it and a double tap centres the camera on it. Alt+left
    /// click makes the camera follow a ship; Home looks at the mothership again. These methods
    /// are what <see cref="CommandInput"/> calls for the keys and clicks.
    /// </summary>
    public sealed class FleetCommands : MonoBehaviour
    {
        /// <summary>How close to a ship's or asteroid's centre a click has to be, in pixels.</summary>
        public const float PickPixels = 16f;

        private readonly Selection _selection = new Selection();
        private readonly List<Vector3> _patrol = new List<Vector3>();
        private readonly HashSet<int> _headings = new HashSet<int>();
        private SandboxGame _game;
        private ShipBuilder _builder;
        private OrbitCamera _orbit;
        private UnityEngine.Camera _view;

        public Selection Selection => _selection;

        /// <summary>Waypoints entered so far while patrol input is on.</summary>
        public IReadOnlyList<Vector3> PatrolPoints => _patrol;

        public bool PatrolInput { get; private set; }

        /// <summary>The ship under the mouse, or -1; its heading line is shown.</summary>
        public int Hovered { get; set; } = -1;

        /// <summary>Whether to draw the ship's heading line: it was given an order while selected and is still
        /// selected (deselecting forgets it, selecting it again does not bring the line back), or it is hovered.</summary>
        public bool ShowsHeading(int ship) => ship == Hovered || _headings.Contains(ship);

        public ShipBuilder Builder => _builder;

        /// <summary>Commands work only while build mode is off.</summary>
        public bool Active => _builder != null && !_builder.BuildMode;

        private Fleet Fleet => _game.World.Fleet;

        public void Init(SandboxGame game, ShipBuilder builder, UnityEngine.Camera view)
        {
            _game = game;
            _builder = builder;
            _view = view;
            _orbit = view != null ? view.GetComponent<OrbitCamera>() : null;
            _selection.Changed += () => _headings.RemoveWhere(ship => !_selection.Contains(ship));
        }

        /// <summary>Shows the heading lines of the selected ships, as after a right-click order.</summary>
        public void ShowHeadings()
        {
            foreach (var ship in _selection.Ships)
            {
                _headings.Add(ship);
            }
        }

        /// <summary>The enemy spawn tool; while it is placing, a left click places its group.</summary>
        public EnemiesPanel Enemies { get; set; }

        /// <summary>Selects the ship under the point (Shift adds); a click on nothing clears the selection unless
        /// Shift is held. While the Enemies panel is placing, the click places its group on the plane instead.</summary>
        public void LeftClick(Vector2 screen, bool shift)
        {
            if (Enemies != null && Enemies.Placing)
            {
                if (ScreenPicker.PlanePoint(_view, screen, out var point))
                {
                    Enemies.Place(PartConverter.ToSim(point));
                }

                return;
            }

            var ship = ScreenPicker.NearestShip(_view, Fleet, screen, PickPixels);
            if (ship >= 0)
            {
                _selection.Click(ship, shift);
            }
            else if (!shift)
            {
                _selection.Clear();
            }
        }

        /// <summary>The player ship under the screen point, or -1.</summary>
        public int ShipAt(Vector2 screen) => ScreenPicker.NearestShip(_view, Fleet, screen, PickPixels);

        /// <summary>Alt+left click: the camera follows the player ship (or else the enemy) under the point until the
        /// player pans, presses Home, or the ship docks or is destroyed. Returns false when there is no ship there.</summary>
        public bool FollowAt(Vector2 screen)
        {
            if (_orbit == null)
            {
                return false;
            }

            var clock = _game.Clock;
            var ship = ShipAt(screen);
            if (ship >= 0)
            {
                _orbit.Follow(() => Fleet.IsVisible(ship)
                    ? Between(Fleet.PreviousPositions[ship], Fleet.Positions[ship], clock.Alpha) : (Vector3?)null);
                return true;
            }

            var enemies = _game.World.Enemies;
            var enemy = ScreenPicker.NearestEnemy(_view, enemies, screen, PickPixels);
            if (enemy < 0)
            {
                return false;
            }

            _orbit.Follow(() => enemies.IsVisible(enemy)
                ? Between(enemies.PreviousPositions[enemy], enemies.Positions[enemy], clock.Alpha) : (Vector3?)null);
            return true;
        }

        /// <summary>Home: the camera looks at the mothership again (and stops following).</summary>
        public void FocusMothership() => _orbit?.Focus(Vector3.zero);

        private static Vector3 Between(System.Numerics.Vector3 previous, System.Numerics.Vector3 current, float alpha) =>
            Vector3.LerpUnclamped(PartConverter.ToUnity(previous), PartConverter.ToUnity(current), alpha);

        public void BoxSelect(Rect screenRect, bool shift) => _selection.Box(ScreenPicker.ShipsInRect(_view, Fleet, screenRect), shift);

        /// <summary>The context order for the selection at the screen point, or a waypoint while patrol input is on.</summary>
        public void RightClick(Vector2 screen, bool shift)
        {
            var ships = _selection.Ships;
            if (ships.Count == 0)
            {
                return;
            }

            if (PatrolInput)
            {
                if (ScreenPicker.PlanePoint(_view, screen, out var waypoint))
                {
                    _patrol.Add(waypoint);
                }

                return;
            }

            ShowHeadings();
            var target = ScreenPicker.NearestShip(_view, Fleet, screen, PickPixels);
            if (target >= 0)
            {
                Fleet.OrderOnShip(ships, target);
                return;
            }

            var enemy = ScreenPicker.NearestEnemy(_view, _game.World.Enemies, screen, PickPixels);
            if (enemy >= 0)
            {
                Fleet.Attack(ships, enemy);
                return;
            }

            var pod = ScreenPicker.NearestDryPod(_view, _game.World.Pods, screen, PickPixels);
            if (pod >= 0 && HasTanker(ships))
            {
                Fleet.Collect(ships, pod);
                return;
            }

            if (ScreenPicker.HitsMothership(_view, screen))
            {
                Fleet.Order(shift ? OrderKind.Dock : OrderKind.Guard, ships);
                return;
            }

            var rock = ScreenPicker.NearestAsteroid(_view, _game.World.Asteroids, screen, PickPixels);
            if (rock >= 0)
            {
                Fleet.Order(OrderKind.Mine, ships, _game.World.Asteroids[rock]);
                return;
            }

            if (ScreenPicker.PlanePoint(_view, screen, out var point))
            {
                Fleet.Order(OrderKind.Move, ships, PartConverter.ToSim(point));
            }
        }

        private bool HasTanker(IReadOnlyList<int> ships)
        {
            foreach (var ship in ships)
            {
                if (Fleet.ClassOf(ship).Role == ShipRole.Tanker)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The stances in the order of the stance buttons and of V.</summary>
        public static readonly Stance[] Stances = { Stance.Aggressive, Stance.Defensive, Stance.Passive };

        /// <summary>The stance every selected ship has, or null for none or a mix.</summary>
        public Stance? SharedStance()
        {
            var ships = _selection.Ships;
            if (ships.Count == 0)
            {
                return null;
            }

            var stance = Fleet.StanceOf(ships[0]);
            foreach (var ship in ships)
            {
                if (Fleet.StanceOf(ship) != stance)
                {
                    return null;
                }
            }

            return stance;
        }

        /// <summary>A stance button: the selection takes the stance.</summary>
        public void SetStance(Stance stance)
        {
            if (_selection.Ships.Count > 0)
            {
                Fleet.SetStance(_selection.Ships, stance);
            }
        }

        /// <summary>V: the selection takes the stance after the first selected ship's, in <see cref="Stances"/> order.</summary>
        public void CycleStance()
        {
            var ships = _selection.Ships;
            if (ships.Count > 0)
            {
                var next = (System.Array.IndexOf(Stances, Fleet.StanceOf(ships[0])) + 1) % Stances.Length;
                Fleet.SetStance(ships, Stances[next]);
            }
        }

        /// <summary>P: starts patrol input for the selection, or finishes it when it is on.</summary>
        public void TogglePatrol()
        {
            if (PatrolInput)
            {
                CommitPatrol();
            }
            else if (_selection.Ships.Count > 0)
            {
                PatrolInput = true;
                _patrol.Clear();
            }
        }

        /// <summary>Enter: the selection loops through the waypoints (one waypoint: between its spot and the point).</summary>
        public void CommitPatrol()
        {
            if (PatrolInput && _patrol.Count > 0 && _selection.Ships.Count > 0)
            {
                var points = new System.Numerics.Vector3[_patrol.Count];
                for (var i = 0; i < points.Length; i++)
                {
                    points[i] = PartConverter.ToSim(_patrol[i]);
                }

                Fleet.Patrol(_selection.Ships, points);
                ShowHeadings();
            }

            CancelPatrol();
        }

        public void CancelPatrol()
        {
            PatrolInput = false;
            _patrol.Clear();
        }

        /// <summary>F: the selection takes the formation after the first selected ship's.</summary>
        public void CycleFormation()
        {
            var ships = _selection.Ships;
            if (ships.Count > 0)
            {
                Fleet.SetFormation(ships, Formation.Next(Fleet.FormationOf(ships[0])));
            }
        }

        /// <summary>L: the docked ships in the selection launch.</summary>
        public void LaunchSelected()
        {
            if (_selection.Ships.Count > 0)
            {
                Fleet.Order(OrderKind.Launch, _selection.Ships);
            }
        }

        /// <summary>G or the Parade button: the selection goes to its parade slots (docked ships launch first).</summary>
        public void ParadeSelected()
        {
            if (_selection.Ships.Count > 0)
            {
                ShowHeadings();
                Fleet.Order(OrderKind.Parade, _selection.Ships);
            }
        }

        public void SaveGroup(int digit) => _selection.Save(digit);

        /// <summary>Selects the group; a double tap centres the camera on its visible ships.</summary>
        public void RecallGroup(int digit, float now)
        {
            if (!_selection.Recall(digit, now) || _orbit == null)
            {
                return;
            }

            var sum = Vector3.zero;
            var count = 0;
            foreach (var ship in _selection.Ships)
            {
                if (Fleet.IsVisible(ship))
                {
                    sum += PartConverter.ToUnity(Fleet.Positions[ship]);
                    count++;
                }
            }

            if (count > 0)
            {
                _orbit.Focus(sum / count);
            }
        }
    }
}
