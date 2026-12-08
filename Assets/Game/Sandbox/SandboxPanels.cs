using System.Collections.Generic;
using Mothership.Game.Builder;
using Mothership.Game.Command;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// The sandbox's screen UI (placeholder IMGUI): the top bar with counts, Add buttons, build mode, speed and
    /// formation; a marker on every player ship (larger when selected; yellow below 25 % fuel, red when stranded);
    /// a faint dotted line to where a ship is heading, for ships just ordered while selected (until deselected)
    /// and for the ship under the mouse; the patrol line while waypoints are entered; the fleet panel with the docked
    /// ships per class; the Production panel (<see cref="ProductionPanel"/>); the Enemies panel
    /// (<see cref="EnemiesPanel"/>); the selection panel with a fuel bar per ship, the stance buttons and a stats line
    /// (<see cref="ShipStats"/>); HP bars and the hover tooltip (<see cref="StatsOverlay"/>); and, once the
    /// mothership is destroyed, the "Mothership lost" screen with Restart. Clicks on a panel are not world clicks.
    /// </summary>
    public sealed class SandboxPanels : MonoBehaviour
    {
        /// <summary>Below this share of a tank a ship's marker and fuel bar turn yellow.</summary>
        public const float LowFuel = 0.25f;

        private const float MarkerPixels = 12f;
        private const float SelectedMarkerPixels = 22f;


        /// <summary>Classes that dock inside, for the fleet panel.</summary>
        private static readonly ShipRole[] Roles = { ShipRole.Fighter, ShipRole.Miner, ShipRole.Tanker };

        /// <summary>Every class, for the selection panel.</summary>
        private static readonly ShipRole[] SelectionRoles = { ShipRole.Fighter, ShipRole.Miner, ShipRole.Tanker, ShipRole.Frigate };
        private static readonly Color SelectedColor = new Color(0.3f, 1f, 0.4f);
        private static readonly Color MarkerColor = new Color(1f, 1f, 1f, 0.45f);
        private static readonly Color LowFuelColor = new Color(1f, 0.85f, 0.1f);
        private static readonly Color StrandedColor = new Color(1f, 0.25f, 0.2f);
        private static readonly Color HeadingColor = new Color(0.3f, 1f, 0.4f, 0.35f);

        private const float SelectionRowHeight = 22f;
        private const float MinProductionHeight = 60f;

        private Rect _bar;
        private Rect _fleetPanel;
        private Rect _selectionPanel;
        private Rect _productionPanel;
        private Rect _enemiesPanel;
        private Rect _lostScreen;
        private ProductionPanel _production;
        private EnemiesPanel _enemies;
        private SandboxGame _game;
        private ShipBuilder _builder;
        private FleetCommands _commands;
        private UnityEngine.Camera _view;
        private Texture2D _ring;
        private Texture2D _dot;

        private Fleet Fleet => _game.World.Fleet;

        /// <summary>HP bars over damaged ships and the hover tooltip.</summary>
        public StatsOverlay Stats { get; private set; }

        /// <summary>The stats line of the selection panel: the full stats of one ship, or the counts and total HP of a
        /// group; null without a selection.</summary>
        public string SelectionStats
        {
            get
            {
                var ships = _commands.Selection.Ships;
                return ships.Count == 0 ? null : ships.Count == 1 ? ShipStats.One(Fleet, ships[0]) : ShipStats.Group(Fleet, ships);
            }
        }

        public void Init(SandboxGame game, ShipBuilder builder, FleetCommands commands, UnityEngine.Camera view)
        {
            _game = game;
            _builder = builder;
            _commands = commands;
            _view = view;
            _production = new ProductionPanel(game);
            _enemies = new EnemiesPanel(game);
            Stats = new StatsOverlay(game.World, view);
            if (commands != null)
            {
                commands.Enemies = _enemies;
            }

            _ring = Circle(32, ring: true);
            _dot = Circle(8, ring: false);
        }

        /// <summary>Adds a docked ship of the class; it launches through a Launch Bay. Returns its id, or -1.</summary>
        public int AddShip(ShipClassAsset shipClass) => Fleet.Spawn(shipClass.ToSim());

        /// <summary>The factory queues.</summary>
        public ProductionPanel Production => _production;

        /// <summary>The enemy spawn tool.</summary>
        public EnemiesPanel Enemies => _enemies;

        /// <summary>Why the class cannot be added now, or null when it can.</summary>
        public string AddHint(ShipClassAsset shipClass)
        {
            if (Fleet.Alive >= Fleet.Capacity)
            {
                return $"Fleet full ({Fleet.Capacity}).";
            }

            var def = shipClass.ToSim();
            if (_game.Hub.Population < def.Crew)
            {
                return $"{shipClass.displayName} needs {def.Crew} crew; {_game.Hub.Population} civilians free.";
            }

            return Fleet.CanSpawn(def) ? null : "Player ships need a Launch Bay.";
        }

        /// <summary>The docked player ships of the role, in id order.</summary>
        public List<int> Docked(ShipRole role)
        {
            var ships = new List<int>();
            for (var ship = 0; ship < Fleet.Count; ship++)
            {
                if (Fleet.ClassOf(ship).Role == role && Fleet.StateOf(ship) == PlayerShipState.Docked)
                {
                    ships.Add(ship);
                }
            }

            return ships;
        }

        public void LaunchDocked(ShipRole role)
        {
            var ships = Docked(role);
            if (ships.Count > 0)
            {
                Fleet.Order(OrderKind.Launch, ships);
            }
        }

        public void SelectDocked(ShipRole role) => _commands.Selection.Box(Docked(role), additive: false);

        /// <summary>The selected ships of the role, in selection order.</summary>
        public List<int> Selected(ShipRole role)
        {
            var ships = new List<int>();
            foreach (var ship in _commands.Selection.Ships)
            {
                if (Fleet.ClassOf(ship).Role == role)
                {
                    ships.Add(ship);
                }
            }

            return ships;
        }

        /// <summary>Red when stranded, yellow below <see cref="LowFuel"/>, else the given colour.</summary>
        public static Color FuelColor(float fuel, bool stranded, Color normal) =>
            stranded ? StrandedColor : fuel < LowFuel ? LowFuelColor : normal;

        /// <summary>One more screen area (GUI coordinates) owned by another UI, such as the showcase picker; clicks
        /// there are not world clicks.</summary>
        public Rect ExtraPanel { get; set; }

        /// <summary>The Enemies panel's area this frame (zero outside command mode), so other panels can keep clear of it.</summary>
        public Rect EnemiesArea => _enemiesPanel;

        /// <summary>Places the panels for this frame and tells the builder and the command input where they are.
        /// The command panels show only in command mode; the selection panel only with a selection.</summary>
        public void UpdateLayout()
        {
            _bar = new Rect(Screen.width - 810, 10, 800, 102);
            var command = !_builder.BuildMode;
            _fleetPanel = command ? new Rect(10, 10, 300, 32 + 26 * Roles.Length) : Rect.zero;
            var rows = 0;
            foreach (var role in SelectionRoles)
            {
                if (Selected(role).Count > 0)
                {
                    rows++;
                }
            }

            rows += rows > 0 ? 1 : 0; // the stats line
            _selectionPanel = command && rows > 0
                ? new Rect(10, Screen.height - 64 - rows * SelectionRowHeight, Mathf.Min(Screen.width - 20, 900), 14 + rows * SelectionRowHeight)
                : Rect.zero;
            // Under the fleet panel, down to the selection panel (or the screen edge); the rest scrolls.
            var top = _fleetPanel.yMax + 10;
            var bottom = _selectionPanel.height > 0f ? _selectionPanel.y - 10 : Screen.height - 10;
            var height = _production.Height(bottom - top);
            _productionPanel = command && height >= MinProductionHeight ? new Rect(10, top, 300, height) : Rect.zero; // no room: hidden
            _enemiesPanel = command ? new Rect(Screen.width - 310, _bar.yMax + 10, 300, EnemiesPanel.Height) : Rect.zero;
            if (!command)
            {
                _enemies.Placing = false;
            }

            _lostScreen = _game.World.Lost ? new Rect(Screen.width / 2f - 160f, Screen.height / 2f - 60f, 320f, 120f) : Rect.zero;
            _builder.BlockedRects = new[] { _bar, _fleetPanel, _productionPanel, _selectionPanel, _enemiesPanel, _lostScreen, ExtraPanel };
        }

        private void Update()
        {
            if (_game != null && _game.World != null)
            {
                UpdateLayout();
            }
        }

        private void OnGUI()
        {
            if (_game == null || _game.World == null)
            {
                return;
            }

            if (Event.current.type == EventType.Repaint && !_builder.BuildMode)
            {
                DrawHeadingLines();
                DrawMarkers();
                DrawPatrolLine();
            }

            TopBar();
            if (_fleetPanel.width > 0f)
            {
                FleetPanel();
            }

            if (_productionPanel.width > 0f)
            {
                _production.Draw(_productionPanel);
            }

            if (_enemiesPanel.width > 0f)
            {
                _enemies.Draw(_enemiesPanel);
            }

            if (_selectionPanel.width > 0f)
            {
                SelectionPanel();
            }

            if (_lostScreen.width > 0f)
            {
                LostScreen();
            }
            else if (!_builder.BuildMode)
            {
                Stats.Draw(Event.current.mousePosition); // last, so the tooltip lies over the panels
            }
        }

        /// <summary>Shown once the mothership is destroyed: the game is lost; Restart starts the sandbox over.</summary>
        public bool ShowsLostScreen => _lostScreen.width > 0f;

        private void LostScreen()
        {
            GUILayout.BeginArea(_lostScreen, GUI.skin.box);
            GUILayout.FlexibleSpace();
            GUILayout.Label("Mothership lost");
            if (GUILayout.Button("Restart", GUILayout.Height(30)))
            {
                _game.Restart();
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndArea();
        }

        private void TopBar()
        {
            var hub = _game.Hub;
            GUILayout.BeginArea(_bar, GUI.skin.box);
            GUILayout.Label(
                $"Resources {hub.Resources}   Civilians {hub.Population}/{hub.Capacity}   docked {hub.CountInside()}   " +
                $"shuttles {hub.CountRole(CivilianRole.Shuttle)}   crew in ships {hub.CrewTaken}   " +
                $"stranded {hub.CountState(CivilianState.Stranded)}   maintenance {hub.MaintenanceCount}");
            GUILayout.Label(
                $"Player ships {Fleet.Alive}/{Fleet.Capacity}   docked {Fleet.CountState(PlayerShipState.Docked)}   " +
                $"stranded {Fleet.CountState(PlayerShipState.Stranded)}   Captured crew {_game.World.Pods.CapturedCrew}   " +
                $"Mothership HP {Mathf.CeilToInt(_game.World.MothershipHp)}/{Mathf.CeilToInt(_game.World.MothershipMaxHp)}" +
                (hub.Bays.Any(SizeClass.Small, utility: true) ? "" : "   No Launch Bay: no rescue, no player ships."));

            GUILayout.BeginHorizontal();
            GUI.enabled = hub.CanAddCivilians;
            if (GUILayout.Button("Add 10", GUILayout.Width(70)))
            {
                hub.AddCivilians(10);
            }

            if (GUILayout.Button("Add 100", GUILayout.Width(70)))
            {
                hub.AddCivilians(100);
            }

            string addHint = null;
            foreach (var shipClass in _game.ShipClasses)
            {
                var hint = AddHint(shipClass);
                addHint = addHint ?? hint;
                GUI.enabled = hint == null;
                if (GUILayout.Button("Add " + shipClass.displayName, GUILayout.Width(100)))
                {
                    AddShip(shipClass);
                }
            }

            GUI.enabled = true;
            if (GUILayout.Button(_builder.BuildMode ? "Build mode: on (B)" : "Build mode: off (B)", GUILayout.Width(140)))
            {
                _builder.BuildMode = !_builder.BuildMode;
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            var clock = _game.Clock;
            GUILayout.Label(clock.Paused ? "PAUSED (Space)" : "Speed " + clock.Speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x (+/-)", GUILayout.Width(125));
            var selection = _commands.Selection.Ships;
            GUILayout.Label(selection.Count > 0 ? $"Formation {Fleet.FormationOf(selection[0])} (F)   stance (V)" : "No selection", GUILayout.Width(220));
            GUILayout.Label($"FPS {_game.Fps:F0}   sim {_game.StepMs:F2} ms/frame", GUILayout.Width(220));
            GUILayout.Label(addHint ?? ""); // why an Add button is off
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void FleetPanel()
        {
            GUILayout.BeginArea(_fleetPanel, GUI.skin.box);
            GUILayout.Label("Docked player ships");
            foreach (var role in Roles)
            {
                var docked = Docked(role).Count;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{role}s {docked}", GUILayout.Width(110));
                GUI.enabled = docked > 0;
                if (GUILayout.Button("Select", GUILayout.Width(70)))
                {
                    SelectDocked(role);
                }

                if (GUILayout.Button("Launch", GUILayout.Width(70)))
                {
                    LaunchDocked(role);
                }

                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GUILayout.EndArea();
        }

        /// <summary>The selection panel's area this frame (GUI coordinates); empty without a selection.</summary>
        public Rect SelectionArea => _selectionPanel;

        /// <summary>The Parade button: top right of the selection panel.</summary>
        public static Rect ParadeButton(Rect selectionPanel) => new Rect(selectionPanel.xMax - 108, selectionPanel.y + 5, 100, 20);

        /// <summary>The stance buttons, left of the Parade button, in <see cref="FleetCommands.Stances"/> order.</summary>
        public static Rect StanceButton(Rect selectionPanel, int index) =>
            new Rect(ParadeButton(selectionPanel).x - 8 - (FleetCommands.Stances.Length - index) * 88, selectionPanel.y + 5, 84, 20);

        /// <summary>Where the per-ship fuel bars stop: left of the stance buttons.</summary>
        private static float BarsEnd(Rect selectionPanel) => StanceButton(selectionPanel, 0).x - 8;

        private void SelectionPanel()
        {
            const float barWidth = 24f;
            const float rowHeight = SelectionRowHeight;
            var panel = _selectionPanel;
            GUI.Box(panel, GUIContent.none);
            if (GUI.Button(ParadeButton(panel), "Parade (G)"))
            {
                _commands.ParadeSelected();
            }

            var shared = _commands.SharedStance();
            for (var i = 0; i < FleetCommands.Stances.Length; i++)
            {
                var stance = FleetCommands.Stances[i];
                if (GUI.Toggle(StanceButton(panel, i), shared == stance, stance.ToString(), GUI.skin.button)
                    && shared != stance)
                {
                    _commands.SetStance(stance);
                }
            }

            var y = panel.y + 7;
            foreach (var role in SelectionRoles)
            {
                var ships = Selected(role);
                if (ships.Count == 0)
                {
                    continue;
                }

                GUI.Label(new Rect(panel.x + 8, y, 110, rowHeight), $"{role}s {ships.Count}");
                var x = panel.x + 120;
                foreach (var ship in ships)
                {
                    if (x + barWidth > BarsEnd(panel))
                    {
                        break; // more ships than room: the count says how many
                    }

                    var fuel = Fleet.FuelOf(ship);
                    var bar = new Rect(x, y + 6, barWidth, 8);
                    Fill(bar, new Color(0f, 0f, 0f, 0.6f));
                    Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(fuel), bar.height),
                        FuelColor(fuel, Fleet.StateOf(ship) == PlayerShipState.Stranded, SelectedColor));
                    x += barWidth + 4;
                }

                y += rowHeight;
            }

            GUI.Label(new Rect(panel.x + 8, y, panel.width - 16, rowHeight), SelectionStats);
        }

        private void DrawMarkers()
        {
            for (var ship = 0; ship < Fleet.Count; ship++)
            {
                if (!Fleet.IsVisible(ship) || !ToGui(Fleet.Positions[ship], out var point))
                {
                    continue;
                }

                var selected = _commands.Selection.Contains(ship);
                var size = selected ? SelectedMarkerPixels : MarkerPixels;
                GUI.color = FuelColor(Fleet.FuelOf(ship), Fleet.StateOf(ship) == PlayerShipState.Stranded, selected ? SelectedColor : MarkerColor);
                GUI.DrawTexture(new Rect(point.x - size / 2f, point.y - size / 2f, size, size), _ring);
            }

            GUI.color = Color.white;
        }

        /// <summary>A faint dotted line to where a ship is heading, for the ships <see cref="FleetCommands.ShowsHeading"/>
        /// names.</summary>
        private void DrawHeadingLines()
        {
            GUI.color = HeadingColor;
            for (var ship = 0; ship < Fleet.Count; ship++)
            {
                if (!_commands.ShowsHeading(ship))
                {
                    continue;
                }

                if (Fleet.IsVisible(ship) && Fleet.TryGetDestination(ship, out var destination)
                    && ToGui(Fleet.Positions[ship], out var from) && ToGui(destination, out var to))
                {
                    DottedLine(from, to, spacing: 14f, size: 3f);
                }
            }

            GUI.color = Color.white;
        }

        private void DottedLine(Vector2 from, Vector2 to, float spacing, float size)
        {
            var steps = Mathf.Min(400, Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / spacing)));
            for (var s = 0; s <= steps; s++)
            {
                var p = Vector2.Lerp(from, to, (float)s / steps);
                GUI.DrawTexture(new Rect(p.x - size / 2f, p.y - size / 2f, size, size), _dot);
            }
        }

        private void DrawPatrolLine()
        {
            if (!_commands.PatrolInput || _commands.PatrolPoints.Count == 0 || _commands.Selection.Ships.Count == 0)
            {
                return;
            }

            var points = new List<Vector2>();
            var first = _commands.Selection.Ships[0];
            if (Fleet.IsVisible(first) && ToGui(Fleet.Positions[first], out var start))
            {
                points.Add(start);
            }

            foreach (var waypoint in _commands.PatrolPoints)
            {
                if (ToGui(PartConverter.ToSim(waypoint), out var p))
                {
                    points.Add(p);
                }
            }

            GUI.color = SelectedColor;
            for (var i = 1; i < points.Count; i++)
            {
                DottedLine(points[i - 1], points[i], spacing: 10f, size: 4f);
            }

            GUI.color = Color.white;
        }

        private bool ToGui(System.Numerics.Vector3 world, out Vector2 point)
        {
            var p = _view.WorldToScreenPoint(PartConverter.ToUnity(world));
            point = new Vector2(p.x, Screen.height - p.y);
            return p.z > 0f;
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        /// <summary>A white circle texture: a ring 3 px wide (at full size), or a filled dot.</summary>
        private static Texture2D Circle(int size, bool ring)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var centre = (size - 1) / 2f;
            var outer = size / 2f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var d = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                    var inside = ring ? d <= outer && d >= outer - 3f : d <= outer;
                    texture.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }

            texture.Apply();
            return texture;
        }

        private void OnDestroy()
        {
            Destroy(_ring);
            Destroy(_dot);
        }
    }
}
