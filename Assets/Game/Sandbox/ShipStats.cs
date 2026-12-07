using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Sandbox
{
    /// <summary>
    /// The stats texts of the sandbox UI: one selected ship (class, HP, speed, fuel, stance, weapons), a group (ships
    /// per class and their total HP) and the hover line (class and HP), plus the colour of an HP bar.
    /// </summary>
    public static class ShipStats
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly Color HpHigh = new Color(0.3f, 1f, 0.4f);
        private static readonly Color HpMid = new Color(1f, 0.85f, 0.1f);
        private static readonly Color HpLow = new Color(1f, 0.25f, 0.2f);

        /// <summary>One ship, for example "Fighter   HP 80/100   speed 120 m/s   fuel 64%   Defensive   gun: 10 dmg,
        /// 2/s, 600 m".</summary>
        public static string One(Fleet fleet, int ship)
        {
            var def = fleet.ClassOf(ship);
            return $"{def.Name}   HP {Hp(fleet.HpOf(ship), def.Hp)}   speed {Number(def.Speed)} m/s   " +
                   $"fuel {Mathf.RoundToInt(100f * Mathf.Clamp01(fleet.FuelOf(ship)))}%   {fleet.StanceOf(ship)}   {Weapons(def)}";
        }

        /// <summary>A group, for example "Fighter 3, Frigate 1   HP 1700/1800".</summary>
        public static string Group(Fleet fleet, IReadOnlyList<int> ships)
        {
            var counts = new List<(string Name, int Count)>();
            float hp = 0f, max = 0f;
            foreach (var ship in ships)
            {
                var def = fleet.ClassOf(ship);
                hp += fleet.HpOf(ship);
                max += def.Hp;
                var at = counts.FindIndex(c => c.Name == def.Name);
                if (at < 0)
                {
                    counts.Add((def.Name, 1));
                }
                else
                {
                    counts[at] = (def.Name, counts[at].Count + 1);
                }
            }

            return string.Join(", ", counts.Select(c => $"{c.Name} {c.Count}")) + $"   HP {Hp(hp, max)}";
        }

        /// <summary>The line shown under the mouse, for example "Enemy Frigate   HP 900/1500".</summary>
        public static string Hover(string name, float hp, float max) => $"{name}   HP {Hp(hp, max)}";

        /// <summary>Weapons with their damage, shots per second and range; equal ones are counted, for example
        /// "weapons: 2x 15 dmg, 1.5/s, 900 m; 120 dmg, 0.25/s, 1500 m".</summary>
        public static string Weapons(ShipClassDef def)
        {
            if (!def.Armed)
            {
                return "unarmed";
            }

            var groups = new List<(WeaponDef Weapon, int Count)>();
            foreach (var hardpoint in def.Hardpoints)
            {
                var w = hardpoint.Weapon;
                var at = groups.FindIndex(g => g.Weapon.Damage == w.Damage && g.Weapon.ShotsPerSecond == w.ShotsPerSecond && g.Weapon.Range == w.Range);
                if (at < 0)
                {
                    groups.Add((w, 1));
                }
                else
                {
                    groups[at] = (groups[at].Weapon, groups[at].Count + 1);
                }
            }

            var text = new StringBuilder(groups.Count == 1 && groups[0].Count == 1 ? "weapon: " : "weapons: ");
            for (var i = 0; i < groups.Count; i++)
            {
                var (w, count) = groups[i];
                if (i > 0)
                {
                    text.Append("; ");
                }

                if (count > 1)
                {
                    text.Append(count).Append("x ");
                }

                text.Append($"{Number(w.Damage)} dmg, {Number(w.ShotsPerSecond)}/s, {Number(w.Range)} m");
            }

            return text.ToString();
        }

        /// <summary>Green above half, yellow above a quarter, red below.</summary>
        public static Color HpColor(float share) => share > 0.5f ? HpHigh : share > 0.25f ? HpMid : HpLow;

        private static string Hp(float hp, float max) => $"{Mathf.CeilToInt(hp)}/{Mathf.CeilToInt(max)}";

        private static string Number(float value) => value.ToString("0.##", Invariant);
    }
}
