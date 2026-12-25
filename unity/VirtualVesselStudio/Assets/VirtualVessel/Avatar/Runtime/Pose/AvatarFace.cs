using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The avatar's face where its head is turned, for putting a hand by it as the person's is by theirs
    /// (avatar detailed design 7.10): the nose, the face's part (<see cref="AvatarBodyShape.Face"/>, the
    /// head's without the hair that sways) turned with the head, and how wide the face is between where a
    /// person's ears would be. In the root's space.
    /// </summary>
    public readonly struct AvatarFace
    {
        /// <summary>
        /// The share of the head's size, its hair included, that lies between a person's ears: a head is
        /// about 0.155 m wide and its ears' openings about 0.14 m apart, and hair adds to the size the head's
        /// part is measured with.
        /// </summary>
        public const float EarShare = 0.85f;

        public AvatarFace(Vector3 nose, Vector3 center, Quaternion head, Vector3 radii)
        {
            Nose = nose;
            Center = center;
            Head = head;
            Radii = radii;
        }

        public Vector3 Nose { get; }

        /// <summary>The middle of the face's part.</summary>
        public Vector3 Center { get; }

        /// <summary>The head's rotation, which turns the face's part.</summary>
        public Quaternion Head { get; }

        /// <summary>The face's part's half sizes along the head's own axes.</summary>
        public Vector3 Radii { get; }

        /// <summary>
        /// The face's width between where a person's ears would be, the unit <see cref="NearFace"/> measures
        /// in: of the face's part's width, or its height where that is less. Hair that hangs out to the sides,
        /// as twin braids, widened one model's head part to 1.3 times its height, and put a palm seen on the
        /// cheek beside the face (2026-12-25); the face's part leaves out hair that sways, and the height
        /// still bounds hair that does not.
        /// </summary>
        public float Width => 2f * Mathf.Min(Radii.x, Radii.y) * EarShare;

        /// <summary>
        /// The face of an avatar of <paramref name="shape"/> in <paramref name="pose"/> with its head turned
        /// to <paramref name="head"/> (the root's space), the neck between as the rig turns it
        /// (<see cref="HeadPose.Neck"/>); null without the hips, the head, or the face's part measured. Pure.
        /// </summary>
        public static AvatarFace? Of(AvatarBodyShape shape, BodyTarget pose, Quaternion head)
        {
            if (shape == null || !shape.Has(AvatarBone.Hips) || !shape.Has(AvatarBone.Head) || shape.Face.Radii.x <= 0f || shape.Face.Radii.y <= 0f)
            {
                return null;
            }

            var chain = new PoseChain(shape.Rest(AvatarBone.Hips));
            chain = chain.Then(shape, AvatarBone.Spine, pose[UpperBodyBone.Spine]);
            chain = chain.Then(shape, AvatarBone.Chest, pose[UpperBodyBone.Chest]);
            chain = chain.Then(shape, AvatarBone.UpperChest, pose[UpperBodyBone.UpperChest]);
            chain = chain.Then(shape, AvatarBone.Neck, HeadPose.Neck(pose.TorsoTop, head));
            chain = chain.Then(shape, AvatarBone.Head, head);
            Vector3 rest = shape.Rest(AvatarBone.Head);
            PartShape part = shape.Face;
            var nose = new Vector3(0f, NoseHeight(shape) - rest.y, part.Center.z + part.Radii.z);
            return new AvatarFace(chain.At + (head * nose), chain.At + (head * part.Center), head, part.Radii);
        }

        /// <summary>
        /// The nose's height in the reference pose: a third of the way from the eyes down to the head's bone,
        /// as on the user's model (eyes 1.33 m, head bone 1.25 m, nose about 1.30 m); without eyes, a bit over
        /// half the head's part down from its middle; 0 without the head. Pure.
        /// </summary>
        public static float NoseHeight(AvatarBodyShape shape)
        {
            if (shape.Has(AvatarBone.LeftEye) && shape.Has(AvatarBone.RightEye) && shape.Has(AvatarBone.Head))
            {
                float eyes = (shape.Rest(AvatarBone.LeftEye).y + shape.Rest(AvatarBone.RightEye).y) * 0.5f;
                return eyes - ((eyes - shape.Rest(AvatarBone.Head).y) / 3f);
            }

            return shape.Has(AvatarBone.Head)
                ? shape.Rest(AvatarBone.Head).y + shape.Head.Center.y - (shape.Head.Radii.y * 0.6f)
                : 0f;
        }
    }
}
