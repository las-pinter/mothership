using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Where each player ship faces on the plane: where it last moved, or the bow while it holds its parade slot.
    /// Forward guns point this way.</summary>
    public sealed partial class Fleet
    {
        private readonly Vector3[] _heading;

        public Vector3 HeadingOf(int ship) => _heading[ship];

        private void UpdateHeadings()
        {
            for (var ship = 0; ship < Count; ship++)
            {
                if (HoldsParade(ship))
                {
                    _heading[ship] = ParadeLayout.Facing;
                }
                else if (IsVisible(ship))
                {
                    Headings.Follow(ref _heading[ship], PreviousPositions[ship], Positions[ship]);
                }
            }
        }
    }
}
