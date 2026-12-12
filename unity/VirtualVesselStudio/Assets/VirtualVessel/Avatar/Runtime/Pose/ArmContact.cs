using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Folded arms and hands on the hips, told from the tracked arms (avatar detailed design 7.10). MediaPipe
    /// guesses the wrists it cannot see in both: on the user's recording (2026-12-09) folded wrists met in
    /// the middle of the belly instead of reaching the other elbow, and hands on the hips were 15 to 20 cm
    /// behind the body, while the hands themselves were found on 0 to 60% of the frames. So the wrists go
    /// where these poses put them, and a hand not seen takes the shape of one resting there. Pure.
    /// </summary>
    public static class ArmContact
    {
        /// <summary>How far past the middle a folded wrist reaches, as a share of the shoulder width.</summary>
        public const float CrossShare = 0.3f;

        /// <summary>
        /// How much the arm of <paramref name="left"/> is folded across the front, from its upper arm and
        /// forearm in the torso's frame and its wrist (<see cref="ArmPlacement.PersonWrist"/>): bent, the
        /// forearm pointing in toward the middle, the wrist in front, below the shoulders and above the hips.
        /// Folded arms are both arms; the caller takes the lesser of the two.
        /// </summary>
        public static float Folding(bool left, Vector3 upperArm, Vector3 forearm, Vector3 wrist)
        {
            float inward = (left ? forearm.x : -forearm.x) / Mathf.Max(forearm.magnitude, 1e-6f);
            return ArmPlacement.Bent(upperArm, forearm)
                * Ease(inward, 0.1f, 0.3f)
                * Ease(wrist.z, 0.1f, 0.3f)
                * Ease(-wrist.y, 0.1f, 0.25f)
                * (1f - Ease(-wrist.y, 1.2f, 1.4f))
                * (1f - Ease(left ? -wrist.x : wrist.x, 0.5f, 0.7f));
        }

        /// <summary>
        /// How much the hand of <paramref name="left"/> rests on the hips: the elbow bent well and out to the
        /// side, the wrist beside the body at the waist, not in front.
        /// </summary>
        public static float OnHips(bool left, Vector3 upperArm, Vector3 forearm, Vector3 wrist)
        {
            float bend = Vector3.Angle(upperArm, forearm);
            float outward = (left ? -upperArm.x : upperArm.x) / Mathf.Max(upperArm.magnitude, 1e-6f);
            float across = Mathf.Abs(wrist.x);
            return Ease(bend, 45f, 75f)
                * Ease(outward, 0.1f, 0.3f)
                * Ease(across, 0.25f, 0.4f)
                * (1f - Ease(across, 1.5f, 1.8f))
                * (1f - Ease(wrist.z, 0.15f, 0.35f))
                * Ease(-wrist.y, 0.5f, 0.7f)
                * (1f - Ease(-wrist.y, 1.5f, 1.7f));
        }

        /// <summary>
        /// The palm (fingers forward, back of the hand up, as <see cref="HandRetargeting.TryPalm"/> gives) of a
        /// hand resting on the hips: on its side, the fingers forward and down, the palm toward the body.
        /// </summary>
        public static Quaternion HipsPalm(bool left, Quaternion torso)
        {
            Vector3 fingers = new Vector3(0f, -0.5f, 1f).normalized;
            Vector3 back = left ? Vector3.left : Vector3.right;
            return torso * Quaternion.LookRotation(fingers, back);
        }

        /// <summary>
        /// The palm of a folded hand holding the other arm: the fingers across toward the other side and
        /// around the arm, down and back, the palm toward the body.
        /// </summary>
        public static Quaternion FoldedPalm(bool left, Quaternion torso)
        {
            Vector3 fingers = new Vector3(left ? 1f : -1f, -0.3f, -0.5f).normalized;
            Vector3 back = Vector3.ProjectOnPlane(new Vector3(0f, 0.3f, 1f), fingers);
            return torso * Quaternion.LookRotation(fingers, back);
        }

        /// <summary>
        /// Turns each hand in <paramref name="into"/> toward resting where its arm is, as far as the arm is
        /// folded or on the hips and the hand is not seen (<paramref name="leftHandPresence"/>: 1 seen).
        /// </summary>
        public static void ApplyHands(ArmContacts contacts, float leftHandPresence, float rightHandPresence, BodyTarget into)
        {
            ApplyHand(ArmSide.Left, contacts.LeftFolded, contacts.LeftHips, leftHandPresence, into);
            ApplyHand(ArmSide.Right, contacts.RightFolded, contacts.RightHips, rightHandPresence, into);
        }

        /// <summary>
        /// Writes into <paramref name="into"/> the fingers of the hand of <paramref name="left"/>: as
        /// <paramref name="shown"/> gives them, turned toward holding the other arm (<see cref="Holding"/>) or
        /// lying flat on the hips (<see cref="Flat"/>) as far as the arm rests there and the hand is not seen.
        /// An arm moving from one to the other, from folded to a hand on the hip, blends the two by their
        /// shares, rather than switching where they are equal. <paramref name="into"/> must not be
        /// <paramref name="shown"/>.
        /// </summary>
        public static void Fingers(ArmContacts contacts, bool left, float handPresence, FingerPose shown, FingerPose into)
        {
            float folded = left ? contacts.LeftFolded : contacts.RightFolded;
            float hips = left ? contacts.LeftHips : contacts.RightHips;
            float weight = Mathf.Max(folded, hips) * (1f - Mathf.Clamp01(handPresence));
            float flat = folded + hips > 0f ? hips / (folded + hips) : 0f;
            FingerPose.Lerp(Holding, Flat, flat, into);
            FingerPose.Lerp(shown, into, weight, into);
        }

        /// <summary>Fingers curled around the other arm.</summary>
        public static readonly FingerPose Holding = Curled(15f, 20f, 15f, 35f, 45f, 25f);

        /// <summary>Fingers nearly straight, lying on the hips.</summary>
        public static readonly FingerPose Flat = Curled(5f, 5f, 5f, 8f, 8f, 5f);

        private static FingerPose Curled(float thumbBase, float thumbMiddle, float thumbEnd, float fingerBase, float fingerMiddle, float fingerEnd)
        {
            var pose = new FingerPose();
            pose.CopyFrom(FingerPose.Relaxed);
            pose.SetBend(Finger.Thumb, 0, thumbBase);
            pose.SetBend(Finger.Thumb, 1, thumbMiddle);
            pose.SetBend(Finger.Thumb, 2, thumbEnd);
            for (Finger finger = Finger.Index; finger <= Finger.Little; finger++)
            {
                pose.SetBend(finger, 0, fingerBase);
                pose.SetBend(finger, 1, fingerMiddle);
                pose.SetBend(finger, 2, fingerEnd);
            }

            return pose;
        }

        private static void ApplyHand(ArmSide side, float folded, float hips, float presence, BodyTarget into)
        {
            float unseen = 1f - Mathf.Clamp01(presence);
            float weight = Mathf.Max(folded, hips) * unseen;
            if (weight <= 0f)
            {
                return;
            }

            bool left = side.IsLeft;
            Quaternion torso = into.TorsoTop;
            Quaternion palm = folded >= hips ? FoldedPalm(left, torso) : HipsPalm(left, torso);
            Quaternion hand = palm * Quaternion.Inverse(Quaternion.LookRotation(PoseRetargeting.RestDirection(left), Vector3.up));
            into[side.Hand] = Quaternion.Slerp(into[side.Hand], hand, weight);
        }

        private static float Ease(float value, float from, float to)
        {
            float share = Mathf.Clamp01((value - from) / (to - from));
            return share * share * (3f - (2f * share));
        }
    }

    /// <summary>How much each arm is folded or on the hips (<see cref="ArmContact"/>), 0 to 1.</summary>
    public readonly struct ArmContacts
    {
        public ArmContacts(float leftFolded, float rightFolded, float leftHips, float rightHips)
        {
            LeftFolded = leftFolded;
            RightFolded = rightFolded;
            LeftHips = leftHips;
            RightHips = rightHips;
        }

        public float LeftFolded { get; }

        public float RightFolded { get; }

        public float LeftHips { get; }

        public float RightHips { get; }
    }
}
