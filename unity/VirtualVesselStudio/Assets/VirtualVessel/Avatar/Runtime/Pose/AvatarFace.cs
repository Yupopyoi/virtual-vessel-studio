using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The avatar's face where its head is turned, for putting a hand by it as the person's is by theirs
    /// (avatar detailed design 7.10): the nose, the face's part (<see cref="AvatarBodyShape.Face"/>, the
    /// head's without the hair that sways) turned with the head, and how wide the face is between where a
    /// person's ears would be, and how far forward the face reaches (<see cref="FaceFront"/>). In the root's
    /// space.
    /// </summary>
    public readonly struct AvatarFace
    {
        /// <summary>
        /// The share of the head's size, its hair included, that lies between a person's ears: a head is
        /// about 0.155 m wide and its ears' openings about 0.14 m apart, and hair adds to the size the head's
        /// part is measured with.
        /// </summary>
        public const float EarShare = 0.85f;

        // How far the head may turn from the camera for its face's front to be found: past it, the line along
        // the camera's axis runs along the face rather than into it.
        private const float FacingShare = 0.2f;

        // How many times the depth on the face's front is found again, each time where the last put it: a head
        // turned or bent meets the line along the camera's axis at another place across and up on its face.
        private const int FrontSteps = 4;

        /// <param name="front">How far forward the face reaches (<see cref="Front"/>); none when null.</param>
        /// <param name="bone">Where the head bone is, which <paramref name="front"/> is measured from.</param>
        public AvatarFace(Vector3 nose, Vector3 center, Quaternion head, Vector3 radii, FaceFront front = null, Vector3 bone = default)
        {
            Nose = nose;
            Center = center;
            Head = head;
            Radii = radii;
            Front = front;
            Bone = bone;
        }

        public Vector3 Nose { get; }

        /// <summary>The middle of the face's part.</summary>
        public Vector3 Center { get; }

        /// <summary>The head's rotation, which turns the face's part.</summary>
        public Quaternion Head { get; }

        /// <summary>The face's part's half sizes along the head's own axes.</summary>
        public Vector3 Radii { get; }

        /// <summary>How far forward the face reaches, from <see cref="Bone"/> along the head's own axes; null when not measured.</summary>
        public FaceFront Front { get; }

        /// <summary>Where the head bone is.</summary>
        public Vector3 Bone { get; }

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

            PoseChain chain = PoseChain.TorsoTop(shape, pose)
                .Then(shape, AvatarBone.Neck, HeadPose.Neck(pose.TorsoTop, head))
                .Then(shape, AvatarBone.Head, head);
            Vector3 rest = shape.Rest(AvatarBone.Head);
            PartShape part = shape.Face;
            var nose = new Vector3(0f, NoseHeight(shape) - rest.y, part.Center.z + part.Radii.z);
            return new AvatarFace(chain.At + (head * nose), chain.At + (head * part.Center), head, part.Radii, shape.FaceFront, chain.At);
        }

        /// <summary>
        /// Where, along the root's Z (+Z toward the camera), the line through <paramref name="x"/> across and
        /// <paramref name="y"/> up meets the face's front (<see cref="Front"/>) as the head is turned; null
        /// without it, where the line misses it, or with the head turned away from the camera. Pure.
        /// </summary>
        public float? FrontZ(float x, float y)
        {
            if (Front == null)
            {
                return null;
            }

            Quaternion toHead = Quaternion.Inverse(Head);

            // Along the line, the head's own depth changes by this much per meter of the root's Z.
            float perMeter = (toHead * Vector3.forward).z;
            if (perMeter < FacingShare)
            {
                return null;
            }

            float z = Bone.z;
            for (int i = 0; i < FrontSteps; i++)
            {
                Vector3 local = toHead * (new Vector3(x, y, z) - Bone);
                if (!(Front.At(local.x, local.y) is float front))
                {
                    return null;
                }

                z += (front - local.z) / perMeter;
            }

            return z;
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
