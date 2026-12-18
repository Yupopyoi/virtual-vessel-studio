using UnityEngine;

namespace VirtualVessel.Tracking.Processing
{
    /// <summary>
    /// Gives each hand the forearm's depth (tracking detailed design 8.4): the hand keeps the turn from the
    /// forearm it shows across and up, and leans toward or away from the camera as the forearm does. The
    /// hands and the body are inferred apart, each guessing its own depth, and they disagree: on the user's
    /// recordings the hand's direction was 24-63° off the forearm's in 3D, but only 4-26° as seen from the
    /// front, so the avatar's wrists bent where the person's did not (2026-10-24). Hands whose fingertips
    /// meet as seen from the front take their own depth instead, leaned so their fingertips meet in depth
    /// too: a two-handed heart bends the wrists back far from the forearms, which the forearms' depth tipped
    /// 28° forward, and held to one side the two hands guessed their fingers 2 palms apart in depth where
    /// they touched (2026-12-13).
    /// </summary>
    public sealed class HandDepthFromForearm : IObservationCorrection
    {
        /// <summary>
        /// How much of the hand must show across and up (its length there over its whole length) for its turn
        /// there to count fully; a hand pointing at the camera shows little and turns by chance.
        /// </summary>
        public const float SeenFrom = 0.1f;
        public const float SeenFully = 0.3f;

        public ObservationTraits Requires => ObservationTraits.MonocularDepth;

        public void Apply(TrackingFrame observation)
        {
            BodyPose body = observation.Body;
            if (!body.IsUsable)
            {
                return;
            }

            HandPose leftHand = observation.LeftHand;
            HandPose rightHand = observation.RightHand;
            float touching = HandPose.Touching(leftHand, rightHand);
            Quaternion left = leftHand.PalmRotation;
            Quaternion right = rightHand.PalmRotation;
            Align(body, BodyJoint.LeftElbow, BodyJoint.LeftWrist, leftHand);
            Align(body, BodyJoint.RightElbow, BodyJoint.RightWrist, rightHand);
            if (touching > 0f)
            {
                (left, right) = MeetInDepth(left, right, leftHand[HandJoint.Wrist].z, rightHand[HandJoint.Wrist].z, Reach(leftHand), Reach(rightHand));
                observation.LeftHand.PalmRotation = Quaternion.Slerp(observation.LeftHand.PalmRotation, left, touching);
                observation.RightHand.PalmRotation = Quaternion.Slerp(observation.RightHand.PalmRotation, right, touching);
            }
        }

        /// <summary>
        /// Two palms turned so their fingertips, <paramref name="leftReach"/> and <paramref name="rightReach"/>
        /// out from wrists at depths <paramref name="leftWrist"/> and <paramref name="rightWrist"/>, come to
        /// the same depth, the mean of where each hand's own lean takes them; each keeps its direction across
        /// and up and its turn about the fingers. One camera leaves the sign of a hand's lean in doubt: in a
        /// heart held turned, the body put one wrist 7–10 cm nearer the camera, and the hands leaned their
        /// fingers the other way, 16 cm apart in depth where they touched; leaned alike, they stayed as far
        /// apart as the wrists, and the avatar's hands crossed instead of meeting (2026-12-16). Pure.
        /// </summary>
        public static (Quaternion Left, Quaternion Right) MeetInDepth(Quaternion left, Quaternion right, float leftWrist, float rightWrist, float leftReach, float rightReach)
        {
            Vector3 leftFingers = left * Vector3.forward;
            Vector3 rightFingers = right * Vector3.forward;
            if (leftReach < 1e-4f || rightReach < 1e-4f)
            {
                float alike = (leftFingers.z + rightFingers.z) * 0.5f;
                return (Lean(left, leftFingers, alike), Lean(right, rightFingers, alike));
            }

            float meet = (leftWrist + (leftReach * leftFingers.z) + rightWrist + (rightReach * rightFingers.z)) * 0.5f;
            float leftZ = Mathf.Clamp((meet - leftWrist) / leftReach, -MaxMeetingLean, MaxMeetingLean);
            float rightZ = Mathf.Clamp((meet - rightWrist) / rightReach, -MaxMeetingLean, MaxMeetingLean);
            return (Lean(left, leftFingers, leftZ), Lean(right, rightFingers, rightZ));
        }

        /// <summary>
        /// The most the fingers of touching hands lean toward or away from the camera to meet (the sine of the
        /// angle, 64°): wrists far apart in depth are more likely the body's misjudgment than hands pointing
        /// at the camera.
        /// </summary>
        public const float MaxMeetingLean = 0.9f;

        /// <summary>How far a hand reaches to where it touches the other: from the wrist to the index fingertip.</summary>
        private static float Reach(HandPose hand)
        {
            return Vector3.Distance(hand[HandJoint.Wrist], hand[HandJoint.IndexTip]);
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
