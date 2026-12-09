using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>Where each player ship faces on the plane: where it last moved, the bow while it holds its parade slot,
    /// or its target while it fights with a forward gun; on an attack run the run steers it. Forward guns point this
    /// way.</summary>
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
                else if (_state[ship] == PlayerShipState.Engaging && _class[ship].AimsWithHull)
                {
                    if (!FliesRuns(ship)) // a run already turned it
                    {
                        Headings.Face(ref _heading[ship], Positions[ship], _world.Enemies.Positions[_engaged[ship]]);
                    }
                }
                else if (IsVisible(ship))
                {
                    Headings.Follow(ref _heading[ship], PreviousPositions[ship], Positions[ship]);
                }
            }
        }
    }
}
