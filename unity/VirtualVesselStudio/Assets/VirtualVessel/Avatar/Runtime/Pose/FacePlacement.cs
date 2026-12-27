using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Where a hand seen by the face goes by the avatar's face (avatar detailed design 7.10), for
    /// <see cref="ArmPlacement"/>: how much it is by the face (<see cref="NearFaceShare(NearFace)"/>), where its part
    /// nearest the nose goes there and how deep (<see cref="FacePalm"/>), and keeping that part there after
    /// the hands turn (<see cref="Hold"/>). The person's hand is read in face widths from the nose
    /// (<see cref="NearFace"/>), and the same widths of the avatar's face (<see cref="AvatarFace"/>) give
    /// where it goes. Pure: only the caller's buffer is written.
    /// </summary>
    public static class FacePlacement
    {
        /// <summary>
        /// How near the nose, in the person's face widths (<see cref="NearFace"/>), a hand's part nearest it is
        /// put by the face fully, and from where not at all: a palm on a cheek is 0.5-0.7 of them from the nose,
        /// one beside the face holding a sign up about 1.
        /// </summary>
        public const float FaceNearShare = 1.2f;
        public const float FaceFarShare = 2f;

        /// <summary>
        /// How far below the nose, in face widths, a hand's part nearest it is put by the face fully, and from
        /// where not at all: the chin is about 0.5 below it and the shoulders 0.7-1.0, where the body places the
        /// hand. Down to 1.0, hands at the neck went by the face, which put those of avatars with large heads on
        /// the chest (the user's recordings, 2026-12-25).
        /// </summary>
        public const float FaceLowShare = 0.5f;
        public const float FaceBelowShare = 0.8f;

        // A person's face and shoulder as the camera sees them, in face widths, for which of the two a hand's
        // part is nearer (ByShoulder): the face a circle reaching the ears and the chin, its middle a little
        // below the nose; the shoulder joint inside the shoulder's round, a quarter of a face width under it.
        private const float FaceMiddleBelowShare = 0.1f;
        private const float FaceRadiusShare = 0.5f;
        private const float ShoulderRadiusShare = 0.25f;

        /// <summary>
        /// How much nearer the person's shoulder than their face, in face widths, a hand's part is put by the
        /// body fully rather than by the face (<see cref="ByShoulder"/>).
        /// </summary>
        public const float ShoulderNearerShare = 0.4f;

        // How far in front of the ears, in face widths, a hand's part is put in front of the face fully, from
        // none at the ears: behind them it is behind the head, as hands held behind it, and is left to the arms.
        private const float FaceFrontShare = 0.3f;

        /// <summary>
        /// How far in front of the ears, in face widths, a hand's part seen within the face's outline is on
        /// the face fully, and from where not at all. The camera reads depth poorly: hands on the mouth were
        /// 1.1-1.9 face widths in front of the ears on the user's recordings, 2.1 at most, where the face is
        /// 0.75 in front of them, and a hand reached out toward the camera in front of the face 2.2-2.5.
        /// </summary>
        public const float TouchNearShare = 2.2f;
        public const float TouchFarShare = 3f;

        // How far in from the head's outline, as 1 less the outline's squared share there (0 on it, 1 at the
        // middle), a hand's part is put on the face fully: easing from the outline keeps the depth from
        // jumping as the hand crosses it.
        private const float FaceRimShare = 0.3f;

        // How deep in the head's part, as a share of its depth, a palm not seen in front of the face is for it
        // not to be put by the face at all.
        private const float InHeadShare = 0.3f;

        // Half a finger's thickness, as a share of the palm's length, kept between a fingertip and the face.
        private const float FingerThicknessShare = 0.1f;

        // How far in front of the head's middle, as a share of its part's depth, a point of a hand held by the
        // face is brought in front of the face fully (InFront), from none at the middle: a hand there is beside
        // the head or behind it, as fingers round the ear, and bringing it out to the face's front would carry
        // it off to the front by the head's depth.
        private const float AheadShare = 0.3f;

        // Where along the forearm, from the elbow, it is kept in front of the face with the hand: the sleeve by
        // the wrist went into the cheek of a hand held over the eyes.
        private static readonly float[] s_forearmShares = { 0.5f, 0.75f };

        // How many times the hands are brought forward: the elbow bends again as a wrist moves, and the forearm
        // moves less than the wrist.
        private const int InFrontSteps = 2;

        /// <summary>
        /// How much a palm <paramref name="offset"/> from the nose (face widths, as <see cref="NearFace.Offset"/>)
        /// is put by the face: fully within <see cref="FaceNearShare"/> of the nose and down to
        /// <see cref="FaceLowShare"/> below it, not from <see cref="FaceFarShare"/> or
        /// <see cref="FaceBelowShare"/> below, eased between. Pure.
        /// </summary>
        public static float NearFaceShare(Vector2 offset)
        {
            float near = Mathf.Clamp01((FaceFarShare - offset.magnitude) / (FaceFarShare - FaceNearShare));
            float above = Mathf.Clamp01((offset.y + FaceBelowShare) / (FaceBelowShare - FaceLowShare));
            return Smooth(near) * Smooth(above);
        }

        /// <summary>
        /// How much the hand's part <paramref name="near"/> is put by the face: by its place from the nose
        /// (<see cref="NearFaceShare(Vector2)"/>), less as far as it is nearer the person's shoulder than their
        /// face (<see cref="ByShoulder"/>). Pure.
        /// </summary>
        public static float NearFaceShare(NearFace near)
        {
            return NearFaceShare(near.Offset) * (1f - ByShoulder(near.Offset, near.Shoulder));
        }

        /// <summary>
        /// How much a hand's part <paramref name="offset"/> from the nose is by the person's
        /// <paramref name="shoulder"/> rather than their face (both from the nose in face widths, as
        /// <see cref="NearFace"/>): none while it is nearer the face, fully from
        /// <see cref="ShoulderNearerShare"/> nearer the shoulder, eased between; none without the shoulder. The
        /// nearer part decides (the user's decision, 2026-12-24): an avatar's face is two to five times as wide
        /// for its shoulders as a person's, so a heart held just above the shoulder, 1.1 to 1.7 face widths
        /// from the nose, put by the face went out beside the avatar's arm at the collar, past its shoulder
        /// (the user's recording "164225"; the user chose the shoulder to place it, 2026-12-27). A hand at the
        /// jaw, the cheek, or the ear is nearer the face. Pure.
        /// </summary>
        public static float ByShoulder(Vector2 offset, Vector2? shoulder)
        {
            if (!(shoulder is Vector2 joint))
            {
                return 0f;
            }

            float toFace = Mathf.Max(0f, Vector2.Distance(offset, new Vector2(0f, -FaceMiddleBelowShare)) - FaceRadiusShare);
            float toShoulder = Mathf.Max(0f, Vector2.Distance(offset, joint) - ShoulderRadiusShare);
            return Smooth(Mathf.Clamp01((toFace - toShoulder) / ShoulderNearerShare));
        }

        /// <summary>
        /// How much a hand's part seen by the face <paramref name="front"/> face widths in front of the ears
        /// (as <see cref="NearFace.Front"/>), on an arm bent between <paramref name="upperArm"/> and
        /// <paramref name="forearm"/>, is on the face where it is within its outline: fully in front of the
        /// ears up to <see cref="TouchNearShare"/>, not from <see cref="TouchFarShare"/>, nor on a straight
        /// arm (<see cref="ArmPlacement.Bent"/>), which reaches out toward the camera. Pure.
        /// </summary>
        public static float Touching(float front, Vector3 upperArm, Vector3 forearm)
        {
            float near = Mathf.Clamp01((TouchFarShare - front) / (TouchFarShare - TouchNearShare));
            return Smooth(near) * Smooth(Mathf.Clamp01(front / FaceFrontShare)) * ArmPlacement.Bent(upperArm, forearm);
        }

        /// <summary>
        /// Where a hand's part seen <paramref name="near"/> the person's face goes by the avatar's
        /// <paramref name="face"/> (the root's space, +Z toward the camera), and how much it is put there:
        /// across and up from its nose by as many of its face's widths, at the depth of <paramref name="part"/>,
        /// where the part is now. Where the line along the camera's axis there passes through the head's part
        /// as the head faces, it is put on the face's front (<see cref="AvatarFace.FrontZ"/>, or the part's
        /// without it), as far as it is <paramref name="touching"/>
        /// (<see cref="Touching"/>), eased in from the outline, and pushed out in front of it as far as the
        /// person's hand is in front of their ears; <paramref name="margin"/> off the part either way. Only
        /// the depth changes, so the part stays where the camera saw it: moved along the head's own front, a
        /// hand on the mouth of a head bent down went up to the eyes. The camera saw hands on the mouth in
        /// front of the face (the user's recording "135925", 2026-12-25), and the avatar's hands stayed at the
        /// depth the arms gave. A part that would still be in the head's part, not seen in front of the face,
        /// is not put there, as far as it is in: the arms and the clearance (7.6) take a hand above or behind
        /// the head out of it, and a hand by the face at the ears' depth went into the head and stayed there.
        /// Pure.
        /// </summary>
        public static (Vector3 Part, float Share) FacePalm(NearFace near, AvatarFace face, Vector3 part, float margin, float touching = 0f)
        {
            var target = new Vector3(face.Nose.x + (near.Offset.x * face.Width), face.Nose.y + (near.Offset.y * face.Width), part.z);
            if (!(Chord(face, target) is (float middle, float half, float inside, float depth)))
            {
                return (target, 1f);
            }

            // On the face's front as measured where it was (FaceFront): the part's front lay inside the skin.
            float surface = (face.FrontZ(target.x, target.y) ?? (middle + half)) + margin;
            float on = Mathf.Clamp01(touching) * Smooth(Mathf.Clamp01(inside / FaceRimShare));
            if (on <= 0f && (target.z >= surface || target.z <= middle - half - margin))
            {
                return (target, 1f);
            }

            float front = Smooth(Mathf.Clamp01(near.Front / FaceFrontShare));
            target.z = Mathf.Lerp(target.z, Mathf.Max(target.z, surface), front);
            target.z = Mathf.Lerp(target.z, surface, on);
            float kept = 1f - Smooth(Mathf.Clamp01((half - Mathf.Abs(target.z - middle)) / (InHeadShare * depth)));
            return (target, Mathf.Lerp(kept, 1f, front));
        }

        /// <summary>
        /// Where the line along the root's Z through <paramref name="at"/> passes through the head's part of
        /// <paramref name="face"/>: the middle of the chord there and half its length (meters along Z), how
        /// far within the part's outline as seen along Z the line is (1 at the middle, 0 at the edge, as
        /// 1 less the squared share of the way out), and half the part's depth along Z through its middle.
        /// Null when the line misses it or the part has no size. Pure.
        /// </summary>
        public static (float Middle, float Half, float Inside, float Depth)? Chord(AvatarFace face, Vector3 at)
        {
            Vector3 radii = face.Radii;
            if (radii.x <= 0f || radii.y <= 0f || radii.z <= 0f)
            {
                return null;
            }

            // In the part's own space scaled to a unit sphere, the line is q0 + t qd for t along the root's Z:
            // a t^2 + 2 b t + c = 0 where it meets the sphere.
            Quaternion toPart = Quaternion.Inverse(face.Head);
            Vector3 q0 = Divide(toPart * (new Vector3(at.x, at.y, 0f) - face.Center), radii);
            Vector3 qd = Divide(toPart * Vector3.forward, radii);
            float a = Vector3.Dot(qd, qd);
            float b = Vector3.Dot(q0, qd);
            float c = Vector3.Dot(q0, q0) - 1f;
            float inside = ((b * b) - (a * c)) / a;
            if (inside <= 0f)
            {
                return null;
            }

            return (-b / a, Mathf.Sqrt(inside / a), inside, 1f / Mathf.Sqrt(a));
        }

        private static Vector3 Divide(Vector3 v, Vector3 by)
        {
            return new Vector3(v.x / by.x, v.y / by.y, v.z / by.z);
        }

        private static float Smooth(float share)
        {
            return share * share * (3f - (2f * share));
        }

        /// <summary>
        /// Writes into <paramref name="into"/> <paramref name="pose"/> (which may be it) with each hand moved,
        /// as far as it is held by the face (<paramref name="hold"/>, from <see cref="ArmPlacement.Place"/>), so its part
        /// nearest the nose is where <see cref="ArmPlacement.Place"/> put it: the hands, turned afterwards for their
        /// fingertips to meet (7.10) and back to their tracked turn, took that part a third of the face's
        /// width off it (the user's recording "135925", 2026-12-25). Hands that touch each other
        /// (<paramref name="together"/>, 0 to 1) move as one as far as they touch (<see cref="Together"/>). The arms
        /// reach as <see cref="ArmPlacement.WristsMoved"/> does. Pure but for <paramref name="into"/>.
        /// </summary>
        public static void Hold(AvatarBodyShape shape, BodyTarget pose, SeenWrists seen, FaceHold hold, float together, BodyTarget into)
        {
            if (shape == null || (hold.LeftShare <= 0f && hold.RightShare <= 0f))
            {
                into.CopyFrom(pose);
                return;
            }

            float palm = ArmPlacement.Palm(shape);
            Vector3 leftBy = HoldBy(shape, pose, ArmSide.Left, seen.LeftFace.Reach * palm, hold.Left, hold.LeftShare);
            Vector3 rightBy = HoldBy(shape, pose, ArmSide.Right, seen.RightFace.Reach * palm, hold.Right, hold.RightShare);
            (leftBy, rightBy) = Together(leftBy, rightBy, hold.LeftShare > 0f, hold.RightShare > 0f, together);
            (leftBy, rightBy) = ArmPlacement.BothReach(shape, pose, leftBy, rightBy, together);
            ArmPlacement.WristsMoved(shape, pose, leftBy, rightBy, into);
        }

        /// <summary>
        /// Writes into <paramref name="into"/> <paramref name="pose"/> (which may be it) with each hand moved
        /// toward the camera until none of its points, the wrist, the palm, each finger's base and tip, and the
        /// forearm by the wrist, is behind the <paramref name="face"/>'s front (<see cref="AvatarFace.FrontZ"/>)
        /// by less than its thickness. A hand's part nearest the nose is put on the face (<see cref="FacePalm"/>),
        /// and the rest of a hand turned as tracked went into it: on the registered avatars a hand's joints were
        /// over 5 mm in the face on 9% of the frames a hand was by it, against 2% before hands were put by the
        /// face (the user's report and the probe of 2026-12-27). Only the depth changes, so the hand stays where
        /// the camera saw it, and points behind the head's middle are left to the arms and the clearance (7.6).
        /// Hands that touch each other (<paramref name="together"/>, 0 to 1) move as one, as far as the one that
        /// moves more. The arms reach as <see cref="ArmPlacement.WristsMoved"/> does. Pure but for
        /// <paramref name="into"/>.
        /// </summary>
        public static void InFront(AvatarBodyShape shape, BodyTarget pose, AvatarFace face, HandFingers left, HandFingers right, float together, BodyTarget into)
        {
            into.CopyFrom(pose);
            if (shape == null || face.Front == null)
            {
                return;
            }

            float palm = ArmPlacement.Palm(shape);
            for (int step = 0; step < InFrontSteps; step++)
            {
                float leftNeed = Behind(shape, into, ArmSide.Left, face, left, palm);
                float rightNeed = Behind(shape, into, ArmSide.Right, face, right, palm);
                if (leftNeed <= 0f && rightNeed <= 0f)
                {
                    return;
                }

                float both = Mathf.Max(leftNeed, rightNeed);
                float share = Mathf.Clamp01(together);
                Vector3 leftBy = Vector3.forward * Mathf.Lerp(leftNeed, both, share);
                Vector3 rightBy = Vector3.forward * Mathf.Lerp(rightNeed, both, share);
                (leftBy, rightBy) = ArmPlacement.BothReach(shape, into, leftBy, rightBy, together);
                ArmPlacement.WristsMoved(shape, into, leftBy, rightBy, into);
            }
        }

        /// <summary>
        /// How far toward the camera <paramref name="side"/>'s wrist must move for the hand's points and its
        /// forearm by the wrist to be in front of the <paramref name="face"/>'s front, each by its thickness;
        /// 0 when they are, or the model lacks the hand. A point of the forearm moves less than the wrist, as
        /// far as it is from the elbow. Pure.
        /// </summary>
        private static float Behind(AvatarBodyShape shape, BodyTarget pose, ArmSide side, AvatarFace face, HandFingers fingers, float palm)
        {
            if (!(HandRetargeting.WristAt(shape, pose, side) is Vector3 wrist))
            {
                return 0f;
            }

            Quaternion hand = pose[side.Hand];
            float palmMargin = ArmPlacement.HandThicknessShare * palm;
            float tipMargin = FingerThicknessShare * palm;
            float need = Behind(face, wrist, palmMargin);
            need = Mathf.Max(need, Behind(face, wrist + (hand * PalmRest(shape, side)), palmMargin));
            for (Finger finger = Finger.Thumb; finger <= Finger.Little; finger++)
            {
                AvatarBone bone = FingerRetargeting.Bone(side, finger, 0);
                if (shape.Has(bone))
                {
                    need = Mathf.Max(need, Behind(face, wrist + (hand * (shape.Rest(bone) - shape.Rest(side.HandBone))), palmMargin));
                }

                if (FingerRetargeting.Tip(shape, fingers.Rest, side, wrist, hand, fingers.Pose, finger) is Vector3 tip)
                {
                    need = Mathf.Max(need, Behind(face, tip, tipMargin));
                }
            }

            if (shape.Has(side.LowerArmBone))
            {
                Vector3 elbow = wrist - (pose[side.LowerArm] * (shape.Rest(side.HandBone) - shape.Rest(side.LowerArmBone)));
                float radius = shape.Arm(side.IsLeft).LowerRadius;
                foreach (float share in s_forearmShares)
                {
                    need = Mathf.Max(need, Behind(face, Vector3.Lerp(elbow, wrist, share), radius) / share);
                }
            }

            return need;
        }

        // How far behind the face's front a point is, by its thickness, as far as it is in front of the head's
        // middle (AheadShare); 0 in front of the face or where the line along the camera's axis misses it.
        private static float Behind(AvatarFace face, Vector3 point, float margin)
        {
            if (!(face.FrontZ(point.x, point.y) is float front))
            {
                return 0f;
            }

            float depth = (face.Head * Vector3.forward).z * face.Radii.z;
            float ahead = depth > 1e-5f ? Smooth(Mathf.Clamp01((point.z - face.Center.z) / (AheadShare * depth))) : 0f;
            return Mathf.Max(0f, front + margin - point.z) * ahead;
        }

        /// <summary>
        /// How far each wrist moves to hold hands by the face (<paramref name="left"/>, <paramref name="right"/>,
        /// each as its own part needs; <paramref name="leftHeld"/> and <paramref name="rightHeld"/> say which are
        /// held) when the hands touch each other <paramref name="together"/> (0 to 1): as far as they touch, both
        /// move alike, by the middle of the held hands' moves, so the fingertips met before stay met. The
        /// relation nearest the hands decides first (user's decision, 2026-12-24): held each on its own, the
        /// fingertips of a heart before the face, met where the person's were, were put half a palm apart again
        /// at the median, and 12% of those frames over a palm (the user's recordings "1215", "1216" and "1218",
        /// 2026-12-26). Pure.
        /// </summary>
        public static (Vector3 Left, Vector3 Right) Together(Vector3 left, Vector3 right, bool leftHeld, bool rightHeld, float together)
        {
            int held = (leftHeld ? 1 : 0) + (rightHeld ? 1 : 0);
            if (together <= 0f || held == 0)
            {
                return (left, right);
            }

            Vector3 both = (left + right) / held;
            float share = Mathf.Clamp01(together);
            return (Vector3.Lerp(left, both, share), Vector3.Lerp(right, both, share));
        }

        private static Vector3 HoldBy(AvatarBodyShape shape, BodyTarget pose, ArmSide side, Vector3 reach, Vector3 target, float share)
        {
            if (share <= 0f || !(HandRetargeting.WristAt(shape, pose, side) is Vector3 wrist))
            {
                return Vector3.zero;
            }

            Vector3 part = wrist + (pose[side.Hand] * PalmRest(shape, side)) + reach;
            return (target - part) * Mathf.Clamp01(share);
        }

        // From the wrist to the middle finger's base in the reference pose; none without the finger.
        internal static Vector3 PalmRest(AvatarBodyShape shape, ArmSide side)
        {
            AvatarBone finger = side.IsLeft ? AvatarBone.LeftMiddleProximal : AvatarBone.RightMiddleProximal;
            return shape.Has(finger) ? shape.Rest(finger) - shape.Rest(side.HandBone) : Vector3.zero;
        }
    }

    /// <summary>A hand's fingers: the model's hand in the reference pose and how its fingers are posed, for where its points are.</summary>
    public readonly struct HandFingers
    {
        public HandFingers(FingerRest rest, FingerPose pose)
        {
            Rest = rest;
            Pose = pose;
        }

        public FingerRest Rest { get; }

        public FingerPose Pose { get; }
    }
}
