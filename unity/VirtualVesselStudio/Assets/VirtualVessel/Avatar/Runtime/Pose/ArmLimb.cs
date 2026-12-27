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
            (Vector3 upperRest, Vector3 forearmRest) = Rest(shape, side);
            return new ArmLimb(
                ShoulderAt(shape, top, side, pose),
                pose[side.UpperArm] * upperRest,
                pose[side.LowerArm] * forearmRest,
                pose[side.Hand] * (forearmRest.normalized * shape.Arm(side.IsLeft).HandLength));
        }

        /// <summary>
        /// The upper arm and the forearm of <paramref name="side"/> in the reference pose, from the shoulder
        /// joint to the elbow and on to the wrist.
        /// </summary>
        public static (Vector3 Upper, Vector3 Lower) Rest(AvatarBodyShape shape, ArmSide side)
        {
            return (shape.Rest(side.LowerArmBone) - shape.Rest(side.UpperArmBone), shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone));
        }

        /// <summary>Where <paramref name="side"/>'s shoulder joint (its upper arm bone) is in <paramref name="pose"/>, hanging from <paramref name="top"/>.</summary>
        public static Vector3 ShoulderAt(AvatarBodyShape shape, PoseChain top, ArmSide side, BodyTarget pose)
        {
            return top.Then(shape, side.ShoulderBone, pose[side.Shoulder]).Then(shape, side.UpperArmBone, pose[side.UpperArm]).At;
        }
    }
}
