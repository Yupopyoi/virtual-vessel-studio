using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// One arm of a pose in the root's space: where it starts at the shoulder joint, and the vectors along its
    /// upper arm, forearm, and hand.
    /// </summary>
    internal readonly struct ArmLimb
    {
        private ArmLimb(Vector3 shoulder, Vector3 upperArm, Vector3 forearm, Vector3 hand)
        {
            Shoulder = shoulder;
            UpperArm = upperArm;
            Forearm = forearm;
            Hand = hand;
        }

        public Vector3 Shoulder { get; }

        public Vector3 UpperArm { get; }

        public Vector3 Forearm { get; }

        public Vector3 Hand { get; }

        /// <summary><paramref name="side"/>'s arm of <paramref name="pose"/>, hanging from <paramref name="top"/>, the top of the torso.</summary>
        public static ArmLimb Of(AvatarBodyShape shape, PoseChain top, ArmSide side, BodyTarget pose)
        {
            Quaternion upper = pose[side.UpperArm];
            Quaternion lower = pose[side.LowerArm];
            PoseChain shoulder = top.Then(shape, side.ShoulderBone, pose[side.Shoulder]);
            Vector3 forearmRest = shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone);

            return new ArmLimb(
                shoulder.Then(shape, side.UpperArmBone, upper).At,
                upper * (shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone)),
                lower * forearmRest,
                pose[side.Hand] * (forearmRest.normalized * shape.Arm(side.IsLeft).HandLength));
        }
    }
}
