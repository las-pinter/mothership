using System.Collections.Generic;
using Mothership.Game.Command;
using Mothership.Game.Parts;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// Over the world in command mode: a small HP bar above every damaged player ship and enemy, and a tooltip with
    /// class and HP for the ship under the mouse (player ships first, then enemies). Wreck HP is never shown.
    /// </summary>
    public sealed class StatsOverlay
    {
        /// <summary>How near (pixels) the mouse must be to a ship's centre for its tooltip.</summary>
        public const float HoverPixels = 16f;

        private const float BarWidth = 24f;
        private const float BarHeight = 4f;
        private const float BarLift = 14f; // pixels above the ship's centre

        private readonly World _world;
        private readonly UnityEngine.Camera _view;
        private readonly List<(Vector2 Point, float Share)> _bars = new List<(Vector2, float)>();

        public StatsOverlay(World world, UnityEngine.Camera view)
        {
            _world = world;
            _view = view;
        }

        /// <summary>The tooltip for the ship nearest the screen point (y up, as the mouse reports it), or null.</summary>
        public string HoverText(Vector2 screen)
        {
            var fleet = _world.Fleet;
            var ship = ScreenPicker.NearestShip(_view, fleet, screen, HoverPixels);
            if (ship >= 0)
            {
                return ShipStats.Hover(fleet.ClassOf(ship).Name, fleet.HpOf(ship), fleet.ClassOf(ship).Hp);
            }

            var enemies = _world.Enemies;
            var enemy = ScreenPicker.NearestEnemy(_view, enemies, screen, HoverPixels);
            return enemy >= 0 ? ShipStats.Hover("Enemy " + enemies.ClassOf(enemy).Name, enemies.HpOf(enemy), enemies.ClassOf(enemy).Hp) : null;
        }

        /// <summary>This frame's HP bars: GUI point (y down) of each damaged ship on screen and its share of HP left.</summary>
        public IReadOnlyList<(Vector2 Point, float Share)> HpBars()
        {
            _bars.Clear();
            var fleet = _world.Fleet;
            for (var ship = 0; ship < fleet.Count; ship++)
            {
                if (fleet.IsVisible(ship))
                {
                    AddBar(fleet.Positions[ship], fleet.HpOf(ship), fleet.ClassOf(ship).Hp);
                }
            }

            var enemies = _world.Enemies;
            for (var enemy = 0; enemy < enemies.Count; enemy++)
            {
                if (enemies.IsVisible(enemy))
                {
                    AddBar(enemies.Positions[enemy], enemies.HpOf(enemy), enemies.ClassOf(enemy).Hp);
                }
            }

            return _bars;
        }

        /// <summary>Draws the bars and, at <paramref name="mouseGui"/> (y down), the tooltip of the ship under the
        /// mouse. Call from OnGUI.</summary>
        public void Draw(Vector2 mouseGui)
        {
            if (Event.current.type == EventType.Repaint)
            {
                foreach (var (point, share) in HpBars())
                {
                    var bar = new Rect(point.x - BarWidth / 2f, point.y - BarLift, BarWidth, BarHeight);
                    Fill(bar, new Color(0f, 0f, 0f, 0.6f));
                    Fill(new Rect(bar.x, bar.y, bar.width * share, bar.height), ShipStats.HpColor(share));
                }
            }

            var text = HoverText(new Vector2(mouseGui.x, Screen.height - mouseGui.y));
            if (text != null)
            {
                var content = new GUIContent(text);
                var size = GUI.skin.box.CalcSize(content);
                var x = Mathf.Min(mouseGui.x + 16f, Screen.width - size.x); // kept on screen
                var y = Mathf.Min(mouseGui.y + 16f, Screen.height - size.y);
                GUI.Box(new Rect(x, y, size.x, size.y), content);
            }
        }

        private void AddBar(System.Numerics.Vector3 position, float hp, float max)
        {
            if (hp >= max)
            {
                return; // undamaged: no bar
            }

            var p = _view.WorldToScreenPoint(PartConverter.ToUnity(position));
            if (p.z > 0f)
            {
                _bars.Add((new Vector2(p.x, Screen.height - p.y), Mathf.Clamp01(hp / max)));
            }
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
