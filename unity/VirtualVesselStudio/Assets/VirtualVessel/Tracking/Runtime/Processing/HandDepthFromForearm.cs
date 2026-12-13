using UnityEngine;

namespace VirtualVessel.Tracking.Processing
{
    /// <summary>
    /// Gives each hand the forearm's depth (tracking detailed design 8.4): the hand keeps the turn from the
    /// forearm it shows across and up, and leans toward or away from the camera as the forearm does. The
    /// hands and the body are inferred apart, each guessing its own depth, and they disagree: on the user's
    /// recordings the hand's direction was 24-63° off the forearm's in 3D, but only 4-26° as seen from the
    /// front, so the avatar's wrists bent where the person's did not (2026-10-24). Hands whose fingertips
    /// meet as seen from the front take their own depth instead, leaned alike: a two-handed heart bends the
    /// wrists back far from the forearms, which the forearms' depth tipped 28° forward, and held to one side
    /// the two hands guessed their fingers 2 palms apart in depth where they touched (2026-12-13).
    /// </summary>
    public sealed class HandDepthFromForearm : IObservationCorrection
    {
        /// <summary>
        /// How much of the hand must show across and up (its length there over its whole length) for its turn
        /// there to count fully; a hand pointing at the camera shows little and turns by chance.
        /// </summary>
        public const float SeenFrom = 0.1f;
        public const float SeenFully = 0.3f;

        /// <summary>
        /// How near across and up, in palms (wrist to the middle finger's base), the hands' nearest fingertips
        /// are for the hands to take their own depth fully, and from where not at all.
        /// </summary>
        public const float TouchingPalms = 1f;
        public const float ApartPalms = 1.5f;

        public ObservationTraits Requires => ObservationTraits.MonocularDepth;

        public void Apply(TrackingFrame observation)
        {
            BodyPose body = observation.Body;
            if (!body.IsUsable)
            {
                return;
            }

            float touching = Touching(observation.LeftHand, observation.RightHand);
            Quaternion left = observation.LeftHand.PalmRotation;
            Quaternion right = observation.RightHand.PalmRotation;
            Align(body, BodyJoint.LeftElbow, BodyJoint.LeftWrist, observation.LeftHand);
            Align(body, BodyJoint.RightElbow, BodyJoint.RightWrist, observation.RightHand);
            if (touching > 0f)
            {
                (left, right) = LeanAlike(left, right);
                observation.LeftHand.PalmRotation = Quaternion.Slerp(observation.LeftHand.PalmRotation, left, touching);
                observation.RightHand.PalmRotation = Quaternion.Slerp(observation.RightHand.PalmRotation, right, touching);
            }
        }

        /// <summary>
        /// Two palms turned so their fingers lean toward or away from the camera alike, by the mean of the
        /// two, each keeping its direction across and up and its turn about the fingers: hands touching each
        /// other meet at the same depth. Pure.
        /// </summary>
        public static (Quaternion Left, Quaternion Right) LeanAlike(Quaternion left, Quaternion right)
        {
            Vector3 leftFingers = left * Vector3.forward;
            Vector3 rightFingers = right * Vector3.forward;
            float z = (leftFingers.z + rightFingers.z) * 0.5f;
            return (Lean(left, leftFingers, z), Lean(right, rightFingers, z));
        }

        private static Quaternion Lean(Quaternion palm, Vector3 fingers, float z)
        {
            var seen = new Vector2(fingers.x, fingers.y);
            if (seen.sqrMagnitude < 1e-12f)
            {
                return palm;
            }

            Vector2 across = seen.normalized * Mathf.Sqrt(Mathf.Max(0f, 1f - (z * z)));
            return Quaternion.FromToRotation(fingers, new Vector3(across.x, across.y, z)) * palm;
        }

        /// <summary>
        /// How much two hands touch: 1 with the nearest of their thumb, index, and middle fingertips within
        /// <see cref="TouchingPalms"/> of a palm of each other across and up, 0 from <see cref="ApartPalms"/>, eased
        /// between; 0 unless both are usable. Pure.
        /// </summary>
        public static float Touching(HandPose left, HandPose right)
        {
            if (left == null || right == null || !left.IsUsable || !right.IsUsable)
            {
                return 0f;
            }

            float palm = (Vector3.Distance(left[HandJoint.Wrist], left[HandJoint.MiddleMcp]) + Vector3.Distance(right[HandJoint.Wrist], right[HandJoint.MiddleMcp])) * 0.5f;
            if (palm <= 1e-6f)
            {
                return 0f;
            }

            float nearest = Mathf.Min(Across(left, right, HandJoint.ThumbTip), Mathf.Min(Across(left, right, HandJoint.IndexTip), Across(left, right, HandJoint.MiddleTip)));
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ApartPalms, TouchingPalms, nearest / palm));
        }

        /// <summary>
        /// The palm with its fingers along <paramref name="forearm"/> turned about the camera's axis (Z) as
        /// the hand turns from it across and up, and its back the palm's back at right angles to that. A
        /// hand that shows little across and up turns less, toward lying along the forearm. Pure.
        /// </summary>
        public static Quaternion Aligned(Vector3 forearm, Quaternion palm)
        {
            Vector3 fingers = palm * Vector3.forward;
            var forearmSeen = new Vector2(forearm.x, forearm.y);
            var handSeen = new Vector2(fingers.x, fingers.y);
            if (forearm.sqrMagnitude < 1e-12f || forearmSeen.sqrMagnitude < 1e-12f || handSeen.sqrMagnitude < 1e-12f)
            {
                return palm;
            }

            float seen = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SeenFrom, SeenFully, handSeen.magnitude));
            float turn = Vector2.SignedAngle(forearmSeen, handSeen) * seen;
            Vector3 aligned = Quaternion.AngleAxis(turn, Vector3.forward) * forearm.normalized;
            Vector3 back = Vector3.ProjectOnPlane(palm * Vector3.up, aligned);
            return back.sqrMagnitude < 1e-12f ? palm : Quaternion.LookRotation(aligned, back);
        }

        // How far apart one fingertip of the two hands is across and up: the depth is the poorly seen part.
        private static float Across(HandPose left, HandPose right, HandJoint joint)
        {
            Vector3 apart = left[joint] - right[joint];
            return new Vector2(apart.x, apart.y).magnitude;
        }

        private static void Align(BodyPose body, BodyJoint elbow, BodyJoint wrist, HandPose hand)
        {
            if (!hand.IsUsable || !body.IsSeen(elbow) || !body.IsSeen(wrist))
            {
                return;
            }

            hand.PalmRotation = Aligned(body[wrist] - body[elbow], hand.PalmRotation);
        }
    }
}
