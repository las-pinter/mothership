using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>
    /// The parade's slots around the mothership, measured from the bounding box of its outline (the footprint,
    /// which already includes the skirt margin) on the plane. The bow is +x. Fighters stand in rows ahead of the
    /// bow; frigates alternate between the starboard (+z) and port (-z) flanks from the bow aft; miners and then
    /// tankers stand in rows behind the stern. Every block starts <see cref="HubConfig.ParadeGap"/> outside the
    /// outline, and every ship in the parade faces the bow.
    /// </summary>
    public sealed class ParadeLayout
    {
        /// <summary>The way every parade ship faces: the bow.</summary>
        public static readonly Vector3 Facing = Vector3.UnitX;

        private readonly HubConfig _config;
        private readonly float _minX;
        private readonly float _maxX;
        private readonly float _minZ;
        private readonly float _maxZ;

        public ParadeLayout(IReadOnlyList<Vector2> footprint, HubConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            if (footprint == null || footprint.Count == 0)
            {
                return; // no outline: blocks stand around the origin
            }

            _minX = _maxX = footprint[0].X;
            _minZ = _maxZ = footprint[0].Y;
            foreach (var point in footprint)
            {
                _minX = Math.Min(_minX, point.X);
                _maxX = Math.Max(_maxX, point.X);
                _minZ = Math.Min(_minZ, point.Y);
                _maxZ = Math.Max(_maxZ, point.Y);
            }
        }

        /// <summary>The slot of the <paramref name="index"/>-th ship of a role's block. Tankers stand in the rows
        /// after the miners, so their slots need the number of miners in the parade.</summary>
        public Vector3 Slot(ShipRole role, int index, int minersInParade = 0)
        {
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "Slots start at 0.");
            }

            var columns = _config.ParadeColumns;
            switch (role)
            {
                case ShipRole.Fighter:
                    return Row(_maxX + _config.ParadeGap, +1f, index, _config.FighterParadeSpacing);
                case ShipRole.Frigate:
                    var x = _maxX - _config.FrigateParadeSpacing * (0.5f + index / 2);
                    var z = index % 2 == 0 ? _maxZ + _config.ParadeGap : _minZ - _config.ParadeGap;
                    return new Vector3(x, 0f, z);
                case ShipRole.Miner:
                    return Row(_minX - _config.ParadeGap, -1f, index, _config.UtilityParadeSpacing);
                case ShipRole.Tanker:
                    var minerRows = (Math.Max(0, minersInParade) + columns - 1) / columns;
                    return Row(_minX - _config.ParadeGap, -1f, index + minerRows * columns, _config.UtilityParadeSpacing);
                default:
                    throw new ArgumentOutOfRangeException(nameof(role), role, "No parade block for this role.");
            }
        }

        /// <summary>Rows of <see cref="HubConfig.ParadeColumns"/> across z, centred on the ship's axis; the first
        /// row at <paramref name="firstRowX"/>, later rows further out in <paramref name="outward"/> x.</summary>
        private Vector3 Row(float firstRowX, float outward, int index, float spacing)
        {
            var columns = _config.ParadeColumns;
            var row = index / columns;
            var column = index % columns;
            var x = firstRowX + outward * row * spacing;
            var z = (column - (columns - 1) * 0.5f) * spacing;
            return new Vector3(x, 0f, z);
        }
    }
}
