using UnityEngine;

namespace VirtualVessel.Tracking.Processing
{
    /// <summary>
    /// Takes the line across a palm from the camera image when the hand points toward or away from the
    /// camera (tracking detailed design 8.4). Then the line across the palm lies in the image, where it is
    /// seen clearly, and the hand's own depth guess fails: with a wrist turned down, the fingers pointing at
    /// the camera, the base of the index finger was guessed nearer the camera than the little finger's
    /// with the line across the palm turned within 20° of the fingers, and its turn about the fingers
    /// swung up to 90° in a frame and turned 180° over half a second while the image showed it level (the
    /// user's recording, 2026-12-16). The fingers' direction is kept.
    /// </summary>
    public sealed class PalmAcrossFromImage : IObservationCorrection
    {
        /// <summary>
        /// How far the fingers point toward or away from the camera (the cosine to its axis) before the image
        /// starts to decide the line across the palm, and from where it decides fully.
        /// </summary>
        public const float AlongFrom = 0.6f;
        public const float AlongFully = 0.85f;

        /// <summary>
        /// The camera image's width over its height. Image positions are shares of each, and the observation
        /// does not carry the image's size; on the user's recordings a hand's shape fitted 1.7 at the median,
        /// near 16:9. A 4:3 image would tilt a line across the palm at 45° in the image by 8°.
        /// </summary>
        public const float ImageAspect = 16f / 9f;

        public ObservationTraits Requires => ObservationTraits.MonocularDepth;

        public void Apply(TrackingFrame observation)
        {
            Correct(observation.LeftHand, true);
            Correct(observation.RightHand, false);
        }

        /// <summary>
        /// The line across the palm, from the little finger's base to the index finger's, as seen in the image
        /// in person space across and up (+X the person's right, the image's left; +Y up, the image's down).
        /// Pure.
        /// </summary>
        public static Vector2 SeenAcross(Vector2 indexBase, Vector2 littleBase, float aspect)
        {
            Vector2 across = indexBase - littleBase;
            return new Vector2(-across.x * aspect, -across.y);
        }

        /// <summary>
        /// <paramref name="palm"/> turned about its fingers so the line across it lies along
        /// <paramref name="seenAcross"/> as seen from the camera, as far as the fingers point along the camera's
        /// axis (<see cref="AlongFrom"/>, <see cref="AlongFully"/>); its back follows the hand's side as
        /// <see cref="MediaPipe.MediaPipeConversion.PalmRotation"/> takes it. Pure.
        /// </summary>
        public static Quaternion Corrected(Quaternion palm, Vector2 seenAcross, bool left)
        {
            Vector3 fingers = palm * Vector3.forward;
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(AlongFrom, AlongFully, Mathf.Abs(fingers.z)));
            if (weight <= 0f || seenAcross.sqrMagnitude < 1e-10f)
            {
                return palm;
            }

            // The line across the palm is at right angles to the fingers; that gives its depth.
            var across = new Vector3(seenAcross.x, seenAcross.y, -((fingers.x * seenAcross.x) + (fingers.y * seenAcross.y)) / fingers.z);

            // The back of the hand as the palm's rotation takes it from the bases of the index and little
            // fingers: across the palm, then along the fingers.
            Vector3 back = Vector3.Cross(across, fingers);
            if (left)
            {
                back = -back;
            }

            return back.sqrMagnitude < 1e-12f ? palm : Quaternion.Slerp(palm, Quaternion.LookRotation(fingers, back), weight);
        }

        private static void Correct(HandPose hand, bool left)
        {
            if (!hand.IsUsable)
            {
                return;
            }

            Vector2 seen = SeenAcross(hand.ImagePositions[(int)HandJoint.IndexMcp], hand.ImagePositions[(int)HandJoint.LittleMcp], ImageAspect);
            hand.PalmRotation = Corrected(hand.PalmRotation, seen, left);
        }
    }
}
