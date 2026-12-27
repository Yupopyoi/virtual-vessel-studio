using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>The avatar's body as the placement maps onto it, from the reference pose (<see cref="ArmPlacement"/>).</summary>
    internal readonly struct ArmBuild
    {
        private ArmBuild(float width, float torso, float chestDepth, float chestZ, float chestFront, bool hasHips, float hipsX, float hipsZ, float hipsHalfWidth, float palm, float forearm, float nose)
        {
            Palm = palm;
            Forearm = forearm;
            Nose = nose;
            Width = width;
            Torso = torso;
            ChestDepth = chestDepth;
            ChestZ = chestZ;
            ChestFront = chestFront;
            HasHips = hasHips;
            HipsX = hipsX;
            HipsZ = hipsZ;
            HipsHalfWidth = hipsHalfWidth;
        }

        /// <summary>The distance between the upper arms' bones.</summary>
        public float Width { get; }

        /// <summary>From the middle of the upper arms' bones down to the thighs' (the hips' without them).</summary>
        public float Torso { get; }

        /// <summary>Half the chest's depth.</summary>
        public float ChestDepth { get; }

        /// <summary>How far the chest's middle is in front of the shoulders'.</summary>
        public float ChestZ { get; }

        /// <summary>How far the most forward part of the chest is in front of the shoulders.</summary>
        public float ChestFront { get; }

        /// <summary>Whether the hips' top band was measured, for hands on the hips.</summary>
        public bool HasHips { get; }

        /// <summary>The middle of the hips' top band across, from the shoulders' middle.</summary>
        public float HipsX { get; }

        /// <summary>The middle of the hips' top band front to back, from the shoulders' middle.</summary>
        public float HipsZ { get; }

        /// <summary>Half the width of the hips' top band.</summary>
        public float HipsHalfWidth { get; }

        /// <summary>
        /// The palm, from the wrist to the middle finger's base, averaged over the hands; without the
        /// fingers, a person's share of the width (<see cref="PersonArm.PalmShare"/>). Without it, a model with no
        /// fingers had its hands by the face as far apart as its face is wide for its shoulders, up to
        /// five times the person's, and never put together again (2026-12-25).
        /// </summary>
        public float Palm { get; }

        /// <summary>The left forearm's length, from the elbow to the wrist; 0 without them.</summary>
        public float Forearm { get; }

        /// <summary>How far the nose is above the middle of the upper arms' bones; 0 when not known.</summary>
        public float Nose { get; }

        public static ArmBuild Of(AvatarBodyShape shape)
        {
            Vector3 left = shape.Rest(AvatarBone.LeftUpperArm);
            Vector3 right = shape.Rest(AvatarBone.RightUpperArm);
            Vector3 middle = (left + right) * 0.5f;
            float width = Vector3.Distance(left, right);
            float hips = shape.Has(AvatarBone.LeftUpperLeg) && shape.Has(AvatarBone.RightUpperLeg)
                ? (shape.Rest(AvatarBone.LeftUpperLeg).y + shape.Rest(AvatarBone.RightUpperLeg).y) * 0.5f
                : shape.Rest(AvatarBone.Hips).y;
            float depth = width * PersonArm.ChestDepthShare;
            float chestZ = 0f;
            for (int i = AvatarBodyShape.TorsoBones.Count - 1; i >= 1; i--)
            {
                // The upper chest, else the chest: the part the arms fold in front of.
                AvatarBone bone = AvatarBodyShape.TorsoBones[i];
                if (shape.Has(bone) && shape.Torso(i) is PartShape part)
                {
                    depth = part.Radii.z;
                    chestZ = shape.Rest(bone).z + part.Center.z - middle.z;
                    break;
                }
            }

            // The top band of the hips: the waist and hips the hands rest on.
            bool hasHips = shape.Hips(0) is PartShape;
            Vector3 band = hasHips ? shape.Rest(AvatarBone.Hips) + shape.Hips(0).Value.Center - middle : Vector3.zero;
            float halfWidth = hasHips ? shape.Hips(0).Value.Radii.x : 0f;
            // The chest's front, over the torso's parts above the spine: a bust can reach further than the
            // upper chest the depth is taken from.
            float front = chestZ + depth;
            for (int i = 1; i < AvatarBodyShape.TorsoBones.Count; i++)
            {
                AvatarBone bone = AvatarBodyShape.TorsoBones[i];
                if (shape.Has(bone) && shape.Torso(i) is PartShape part)
                {
                    front = Mathf.Max(front, shape.Rest(bone).z + part.Center.z + part.Radii.z - middle.z);
                }
            }

            return new ArmBuild(width, middle.y - hips, depth, chestZ, front, hasHips, band.x, band.z, halfWidth, PalmOf(shape, width), shape.Has(AvatarBone.LeftLowerArm) && shape.Has(AvatarBone.LeftHand) ? Vector3.Distance(shape.Rest(AvatarBone.LeftLowerArm), shape.Rest(AvatarBone.LeftHand)) : 0f, AvatarFace.NoseHeight(shape) - middle.y);
        }

        /// <summary>The avatar's palm, as placing measures it (<see cref="Palm"/>), without the rest of the build.</summary>
        public static float PalmOf(AvatarBodyShape shape)
        {
            return PalmOf(shape, Vector3.Distance(shape.Rest(AvatarBone.LeftUpperArm), shape.Rest(AvatarBone.RightUpperArm)));
        }

        private static float PalmOf(AvatarBodyShape shape, float width)
        {
            float palm = HandRetargeting.Palm(shape);
            return palm > 0f ? palm : PersonArm.PalmShare * width;
        }
    }
}
