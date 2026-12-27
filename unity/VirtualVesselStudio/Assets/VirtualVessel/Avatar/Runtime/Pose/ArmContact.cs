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
            return torso * Quaternion.LookRotation(s_hipsFingers, left ? Vector3.left : Vector3.right);
        }

        /// <summary>
        /// A seen <paramref name="palm"/> laid flat on the hips: the palm toward the body, the fingers as
        /// tracked across the side of the hips but not up (a wrist bent so far up does not rest there), and
        /// toward <see cref="HipsPalm"/>'s as they point into or out of the body, where the tracking says
        /// nothing about them. The hand at the hip is mostly hidden or at the edge of the image, and its palm
        /// read there faced anywhere. Pure.
        /// </summary>
        public static Quaternion OnHipsPalm(bool left, Quaternion palm, Quaternion torso)
        {
            Vector3 fingers = Quaternion.Inverse(torso) * (palm * Vector3.forward);
            fingers.x = 0f;
            fingers.y = Mathf.Min(fingers.y, 0f);
            float sure = Ease(fingers.magnitude, 0.2f, 0.5f);
            fingers = (s_hipsFingers * (1f - sure)) + (fingers.normalized * sure);
            if (fingers.sqrMagnitude < 1e-6f)
            {
                fingers = s_hipsFingers;
            }

            return torso * Quaternion.LookRotation(fingers, left ? Vector3.left : Vector3.right);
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
        /// The palm and its presence (as <see cref="HandRetargeting.Apply"/> takes them) of the hand of
        /// <paramref name="left"/>, from the <paramref name="shown"/> one: resting where its arm is. A folded
        /// hand not seen holds the other arm (<see cref="FoldedPalm"/>) as far as the arm is folded. A hand on
        /// the hips lies on them as far as the arm rests there, seen or not: a seen one laid flat
        /// (<see cref="OnHipsPalm"/>), one not seen as <see cref="HipsPalm"/> puts it. An arm going from one
        /// to the other blends the two by their shares, as <see cref="Fingers"/> does. The forearm then
        /// twists for the palm as for a tracked one, so the wrist is not wrung. Pure.
        /// </summary>
        public static (Quaternion Palm, float Presence) RestingPalm(ArmContacts contacts, bool left, Quaternion shown, float presence, Quaternion torso)
        {
            float folded = left ? contacts.LeftFolded : contacts.RightFolded;
            float hips = left ? contacts.LeftHips : contacts.RightHips;
            float unseen = 1f - Mathf.Clamp01(presence);
            float holding = folded * unseen;
            float weight = Mathf.Max(holding, hips);
            if (weight <= 0f)
            {
                return (shown, presence);
            }

            // Blended by their shares, so an arm going from one to the other turns its hand without a jump.
            Quaternion onHips = Quaternion.Slerp(OnHipsPalm(left, shown, torso), HipsPalm(left, torso), unseen);
            Quaternion resting = Quaternion.Slerp(FoldedPalm(left, torso), onHips, hips / (holding + hips));
            return (Quaternion.Slerp(shown, resting, weight), Mathf.Lerp(presence, 1f, weight));
        }

        /// <summary>
        /// Writes into <paramref name="into"/> the fingers of the hand of <paramref name="left"/>: as
        /// <paramref name="shown"/> gives them, turned toward holding the other arm (<see cref="Holding"/>) or
        /// lying flat on the hips (<see cref="Flat"/>) as far as the arm rests there: holding only when the
        /// hand is not seen, flat on the hips seen or not, as <see cref="RestingPalm"/> lays the palm.
        /// An arm moving from one to the other, from folded to a hand on the hip, blends the two by their
        /// shares, rather than switching where they are equal. <paramref name="into"/> must not be
        /// <paramref name="shown"/>.
        /// </summary>
        public static void Fingers(ArmContacts contacts, bool left, float handPresence, FingerPose shown, FingerPose into)
        {
            float folded = left ? contacts.LeftFolded : contacts.RightFolded;
            float hips = left ? contacts.LeftHips : contacts.RightHips;
            float weight = Mathf.Max(folded * (1f - Mathf.Clamp01(handPresence)), hips);
            float flat = folded + hips > 0f ? hips / (folded + hips) : 0f;
            FingerPose.Lerp(Holding, Flat, flat, into);
            FingerPose.Lerp(shown, into, weight, into);
        }

        /// <summary>Fingers curled around the other arm.</summary>
        public static readonly FingerPose Holding = Curled(15f, 20f, 15f, 35f, 45f, 25f);

        /// <summary>Fingers nearly straight, lying on the hips.</summary>
        public static readonly FingerPose Flat = Curled(5f, 5f, 5f, 8f, 8f, 5f);

        // Where the fingers of a hand on the hips point, in the torso's frame: forward and down.
        private static readonly Vector3 s_hipsFingers = new Vector3(0f, -0.5f, 1f).normalized;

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

        private static float Ease(float value, float from, float to)
        {
            float share = Mathf.Clamp01((value - from) / (to - from));
            return share * share * (3f - (2f * share));
        }
    }

    /// <summary>
    /// How much each arm is folded or on the hips (<see cref="ArmContact"/>), 0 to 1, and which folded arm
    /// is in front.
    /// </summary>
    public readonly struct ArmContacts
    {
        public ArmContacts(float leftFolded, float rightFolded, float leftHips, float rightHips, FoldFront front = default)
        {
            LeftFolded = leftFolded;
            RightFolded = rightFolded;
            LeftHips = leftHips;
            RightHips = rightHips;
            Front = front;
        }

        /// <summary>Which forearm lies in front in folded arms (<see cref="ArmPlacement.Front"/>).</summary>
        public FoldFront Front { get; }

        public float LeftFolded { get; }

        public float RightFolded { get; }

        public float LeftHips { get; }

        public float RightHips { get; }
    }

    /// <summary>
    /// What placing the arms reads besides the pose (<see cref="ArmPlacement.Place"/>): how much of each arm is
    /// tracked, the wrists the camera saw, the forearm chosen in front the frame before, and whether the body
    /// was tracked with depth.
    /// </summary>
    public readonly struct ArmInput
    {
        /// <param name="leftWeight">How much of the left arm is tracked: its presence, the arm's times the forearm's.</param>
        /// <param name="depthTracked">False for a body tracked without depth (2D, tracking detailed design 8.6).</param>
        public ArmInput(float leftWeight, float rightWeight, SeenWrists seen = default, FoldFront last = default, bool depthTracked = true)
        {
            LeftWeight = leftWeight;
            RightWeight = rightWeight;
            Seen = seen;
            Last = last;
            DepthTracked = depthTracked;
        }

        public float LeftWeight { get; }

        public float RightWeight { get; }

        /// <summary>Where the camera saw the wrists, and the hands by the face; none by default.</summary>
        public SeenWrists Seen { get; }

        /// <summary>The forearm in front the frame before (<see cref="ArmPlacement.Front"/>).</summary>
        public FoldFront Last { get; }

        /// <summary>
        /// Whether the body was tracked with depth. Without it (2D), every joint is at the hips' depth but the
        /// elbows and wrists, a little in front (tracking detailed design 8.6), so how far a hand is in front
        /// of the body is a guess: folds and hands on the hips, told by it, are not told, and hands together
        /// are put at the depth hands together are held at (<see cref="ArmPlacement.Place"/>).
        /// </summary>
        public bool DepthTracked { get; }
    }

    /// <summary>
    /// Where each hand's part nearest the nose goes by the avatar's face (the root's space), and how much it
    /// is put there (avatar detailed design 7.10), for <see cref="FacePlacement.Hold"/> to keep it there after
    /// the hands turn, and for the clearance to let the hand lie on the face (7.6).
    /// </summary>
    public readonly struct FaceHold
    {
        public FaceHold(Vector3 left, float leftShare, Vector3 right, float rightShare)
        {
            Left = left;
            LeftShare = leftShare;
            Right = right;
            RightShare = rightShare;
        }

        public Vector3 Left { get; }

        public float LeftShare { get; }

        public Vector3 Right { get; }

        public float RightShare { get; }
    }

    /// <summary>Which forearm lies in front in folded arms, and whether it stays there until they unfold.</summary>
    public readonly struct FoldFront
    {
        public FoldFront(int arm, bool held)
        {
            Arm = arm;
            Held = held;
        }

        /// <summary>1 left, -1 right, 0 not folded.</summary>
        public int Arm { get; }

        /// <summary>Whether <see cref="Arm"/> stays until the arms unfold: they have been folded fully.</summary>
        public bool Held { get; }
    }
}
