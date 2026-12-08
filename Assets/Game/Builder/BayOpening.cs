using Mothership.Sim;
using UnityEngine;

namespace Mothership.Game.Builder
{
    /// <summary>The drawn opening of a bay door: its width and height (the door frame's), used for the frame and for
    /// the tunnel cut into the hull behind it.</summary>
    public static class BayOpening
    {
        public const float CivilianWidth = 30f;
        public const float MilitaryWidth = 44f;

        public static Vector2 Size(BayClass bayClass)
        {
            var width = bayClass == BayClass.Civilian ? CivilianWidth : MilitaryWidth;
            return new Vector2(width, width * 0.5f);
        }
    }
}
