using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Where a walk along the bones from the hips has reached: a bone's position, its rest position, and its
    /// rotation, in the avatar root's space. Each next bone is where its parent's rotation carries the rest
    /// offset between them. Pure.
    /// </summary>
    internal readonly struct PoseChain
    {
        private readonly Vector3 _rest;

        public PoseChain(Vector3 hips)
            : this(hips, hips, Quaternion.identity)
        {
        }

        private PoseChain(Vector3 at, Vector3 rest, Quaternion rotation)
        {
            At = at;
            _rest = rest;
            Rotation = rotation;
        }

        public Vector3 At { get; }

        public Quaternion Rotation { get; }

        /// <summary>The next bone on <paramref name="rotation"/>; the same place when the model lacks it.</summary>
        public PoseChain Then(AvatarBodyShape shape, AvatarBone bone, Quaternion rotation)
        {
            if (!shape.Has(bone))
            {
                return this;
            }

            Vector3 rest = shape.Rest(bone);
            return new PoseChain(At + (Rotation * (rest - _rest)), rest, rotation);
        }
    }
}
