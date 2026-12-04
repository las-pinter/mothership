using System.Numerics;

namespace Mothership.Sim
{
    /// <summary>A position and rotation. A slot's +Z points away from its owner.</summary>
    public readonly struct Pose
    {
        public static readonly Pose Identity = new Pose(Vector3.Zero, Quaternion.Identity);

        public Pose(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        public Vector3 Position { get; }
        public Quaternion Rotation { get; }

        /// <summary>The pose of <paramref name="local"/>, given in this pose's space, in this pose's parent space.</summary>
        public Pose Compose(Pose local)
        {
            return new Pose(Position + Vector3.Transform(local.Position, Rotation), Quaternion.Normalize(Rotation * local.Rotation));
        }
    }
}
