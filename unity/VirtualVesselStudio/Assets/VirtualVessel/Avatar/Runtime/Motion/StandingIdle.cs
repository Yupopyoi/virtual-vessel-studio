using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The app's own standing idle for the automatic motion (avatar detailed design 7.12): a person standing and
    /// waiting, with the weight resting on one foot and moving to the other, the hips tilting over the standing
    /// leg and the torso balancing over them, breathing, the head looking about now and then, and the arms
    /// hanging loose and swaying with the body. Larger than the tracking idle (<see cref="IdlePose"/>), which only
    /// adds to a tracked body. Every value is a function of the time alone, varied by smooth noise, so the same
    /// time always gives the same pose and idles that follow one another join without a seam. Pure.
    /// </summary>
    public static class StandingIdle
    {
        /// <summary>How far the hips move onto the standing foot, meters for a typical avatar.</summary>
        public const float ShiftMeters = 0.035f;

        /// <summary>How far the hips drop when the weight is all on one foot, meters, so the free knee bends.</summary>
        public const float DropMeters = 0.012f;

        /// <summary>How far the hips tilt up over the standing leg, degrees.</summary>
        public const float TiltDegrees = 4f;

        /// <summary>How far the hips turn toward the standing side, degrees.</summary>
        public const float TurnDegrees = 3f;

        /// <summary>How far the head turns, nods and tilts at most when it looks about, degrees.</summary>
        public const float LookYawDegrees = 16f;

        public const float LookPitchDegrees = 6f;

        public const float LookTiltDegrees = 6f;

        /// <summary>How far the arms are lowered from the T pose, degrees, and how far the elbows bend.</summary>
        public const float ArmDownDegrees = 74f;

        public const float ElbowDegrees = 14f;

        // The head looks somewhere new about every 3.5 seconds, at a varying point in each slot; in a third of the
        // slots it looks back to the front, so it faces the viewer most of the time.
        private const double LookSlotSeconds = 3.5;
        private const double LookLatestStart = 2.0;
        private const double LookTurnSeconds = 0.8;

        // The torso drifts slowly, on periods that do not divide one another, so it never repeats visibly.
        private const double SwayYawSeconds = 11.3;
        private const double SwayLeanSeconds = 7.9;

        private static readonly AvatarBone[] s_bones =
        {
            AvatarBone.Hips, AvatarBone.Spine, AvatarBone.Chest, AvatarBone.UpperChest, AvatarBone.Neck, AvatarBone.Head,
            AvatarBone.LeftShoulder, AvatarBone.RightShoulder,
            AvatarBone.LeftUpperArm, AvatarBone.RightUpperArm, AvatarBone.LeftLowerArm, AvatarBone.RightLowerArm,
            AvatarBone.LeftHand, AvatarBone.RightHand,
            AvatarBone.LeftUpperLeg, AvatarBone.RightUpperLeg, AvatarBone.LeftLowerLeg, AvatarBone.RightLowerLeg,
            AvatarBone.LeftFoot, AvatarBone.RightFoot,
        };

        /// <summary>The bones the idle moves: the body, the arms down to the hands, and the legs; the fingers keep their rest.</summary>
        public static IReadOnlyList<AvatarBone> Bones => s_bones;

        /// <summary>
        /// The idle from <paramref name="start"/> on the app's clock for <paramref name="seconds"/>; it samples the
        /// same time line, so one idle that follows another continues it.
        /// </summary>
        public static HumanMotion Motion(double start, float seconds)
        {
            return HumanMotion.Live((at, into) => Sample(start + at, into), seconds, s_bones, AvatarBodyShape.TypicalHeight);
        }

        /// <summary>Writes the idle's pose at <paramref name="seconds"/> into <paramref name="into"/>, for a body of the typical height.</summary>
        public static void Sample(double seconds, HumanPose into)
        {
            float weight = IdlePose.Weight(seconds);
            float breath = IdlePose.Breath(seconds);
            Vector3 look = Look(seconds);

            // The hips rise and turn over the standing leg (turning about +Z raises +X, the avatar's own right),
            // and drop a little so the free knee bends.
            Quaternion hips = Quaternion.AngleAxis(TurnDegrees * weight, Vector3.up) * Quaternion.AngleAxis(TiltDegrees * weight, Vector3.forward);
            into.RootPosition = Vector3.zero;
            into.RootRotation = Quaternion.identity;
            into.Hips = new Vector3(ShiftMeters * weight, -DropMeters * Mathf.Abs(weight), 0f);

            // The torso leans back against the hips' tilt so the head stays over the feet, drifts a little, and
            // leans back on the breath in (turning about +X leans a bone forward).
            float swayYaw = 2.5f * (float)Math.Sin(2.0 * Math.PI * seconds / SwayYawSeconds);
            float swayLean = 1.2f * (float)Math.Sin(2.0 * Math.PI * seconds / SwayLeanSeconds);
            Quaternion spine = hips * Quaternion.AngleAxis(-TiltDegrees * weight * 0.55f, Vector3.forward) * Quaternion.AngleAxis(swayYaw * 0.5f, Vector3.up);
            Quaternion chest = spine * Quaternion.AngleAxis(-TiltDegrees * weight * 0.35f, Vector3.forward)
                * Quaternion.AngleAxis(swayYaw * 0.5f, Vector3.up) * Quaternion.AngleAxis(swayLean - (1.5f * breath), Vector3.right);
            Quaternion upperChest = chest * Quaternion.AngleAxis(-0.8f * breath, Vector3.right);

            // The head takes most of the look, the neck the rest, and both undo what is left of the torso's tilt.
            Quaternion lookTurn = Quaternion.AngleAxis(look.x, Vector3.up) * Quaternion.AngleAxis(look.y, Vector3.right) * Quaternion.AngleAxis(look.z, Vector3.forward);
            Quaternion level = Quaternion.AngleAxis(-TiltDegrees * weight * 0.1f, Vector3.forward);
            Quaternion neck = upperChest * level * Quaternion.Slerp(Quaternion.identity, lookTurn, 0.3f);
            Quaternion head = upperChest * level * lookTurn;

            Quaternion[] r = into.Rotations;
            r[(int)AvatarBone.Hips] = hips;
            r[(int)AvatarBone.Spine] = spine;
            r[(int)AvatarBone.Chest] = chest;
            r[(int)AvatarBone.UpperChest] = upperChest;
            r[(int)AvatarBone.Neck] = neck;
            r[(int)AvatarBone.Head] = head;
            Arm(true, upperChest, weight, breath, seconds, r);
            Arm(false, upperChest, weight, breath, seconds, r);

            // The feet stand where they rest, flat; the legs reach for them from wherever the hips are.
            r[(int)AvatarBone.LeftFoot] = Quaternion.identity;
            r[(int)AvatarBone.RightFoot] = Quaternion.identity;
            into.LeftAnkle = Vector3.zero;
            into.RightAnkle = Vector3.zero;
            into.LeftFoot = Quaternion.identity;
            into.RightFoot = Quaternion.identity;
            into.LeftReaches = true;
            into.RightReaches = true;
            Array.Clear(into.Face, 0, into.Face.Length);
        }

        /// <summary>
        /// Where the head looks at <paramref name="seconds"/>: turn, nod (positive is down) and tilt, degrees. It holds
        /// a look and turns to the next over <see cref="LookTurnSeconds"/>.
        /// </summary>
        public static Vector3 Look(double seconds)
        {
            long slot = (long)Math.Floor(seconds / LookSlotSeconds);
            double start = (slot * LookSlotSeconds) + (LookLatestStart * IdlePose.Noise(slot, 11));
            double progress = Math.Min(1.0, Math.Max(0.0, (seconds - start) / LookTurnSeconds));
            float eased = (float)(progress * progress * (3.0 - (2.0 * progress)));
            return Vector3.Lerp(LookOf(slot - 1), LookOf(slot), eased);
        }

        private static Vector3 LookOf(long slot)
        {
            if (IdlePose.Noise(slot, 12) < 0.34)
            {
                return Vector3.zero;
            }

            return new Vector3(
                LookYawDegrees * (float)((2.0 * IdlePose.Noise(slot, 13)) - 1.0),
                LookPitchDegrees * (float)((2.0 * IdlePose.Noise(slot, 14)) - 1.0),
                LookTiltDegrees * (float)((2.0 * IdlePose.Noise(slot, 15)) - 1.0));
        }

        // An arm hangs from the shoulder, a little in front of the body with the elbow soft, and swings a little as
        // the body moves. The left arm points to -X in the T pose: lowering it turns about +Z, and bending the elbow
        // forward turns the forearm about +Y; the right arm mirrors both. Turning a hanging arm about -X brings it
        // forward.
        private static void Arm(bool left, Quaternion upperChest, float weight, float breath, double seconds, Quaternion[] into)
        {
            float side = left ? 1f : -1f;
            float shoulderRise = 1.2f * breath;
            Quaternion shoulder = upperChest * Quaternion.AngleAxis(-side * shoulderRise, Vector3.forward);

            // The arm on the raised hip's side is pushed out a touch; the swing lags the body's drift.
            float spread = 2f * weight * (left ? -1f : 1f);
            float swing = 2.5f * (float)Math.Sin((2.0 * Math.PI * seconds / SwayLeanSeconds) - 0.9 + (left ? 0.0 : 0.4));
            Quaternion upper = shoulder * Quaternion.AngleAxis(-(4f + swing), Vector3.right) * AvatarRestPose.UpperArm(left, ArmDownDegrees - spread);
            Quaternion lower = upper * Quaternion.AngleAxis(side * (ElbowDegrees + swing), Vector3.up);
            Quaternion hand = lower * Quaternion.AngleAxis(side * 6f, Vector3.up);

            into[(int)(left ? AvatarBone.LeftShoulder : AvatarBone.RightShoulder)] = shoulder;
            into[(int)(left ? AvatarBone.LeftUpperArm : AvatarBone.RightUpperArm)] = upper;
            into[(int)(left ? AvatarBone.LeftLowerArm : AvatarBone.RightLowerArm)] = lower;
            into[(int)(left ? AvatarBone.LeftHand : AvatarBone.RightHand)] = hand;
        }
    }
}
