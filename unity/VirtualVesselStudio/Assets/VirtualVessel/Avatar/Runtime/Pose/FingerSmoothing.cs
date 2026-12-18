using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Steadies the fingers' measured angles where they hold still and lets them through where they move
    /// (avatar detailed design 7.5): an adaptive low-pass whose cutoff rises with how fast the angle changes,
    /// the idea of the One Euro filter (tracking detailed design 8.2), on each observation's angles.
    /// </summary>
    /// <remarks>
    /// Tracking smooths each hand's joints no steadier than 2 Hz while still, so a hand's shape keeps up
    /// (tracking detailed design 8.2); the angles measured from them still shook. In a heart the user held
    /// still, a finger angle went back and forth by 3–5° every 0.1–0.2 s while the arms and the hand's turn
    /// moved by under 0.2 mm a frame (recording "1215", 2026-12-18), and the user wanted it steadied only
    /// while still.
    /// </remarks>
    public static class FingerSmoothing
    {
        /// <summary>The cutoff while an angle holds still, in Hz.</summary>
        public const float MinCutoff = 0.7f;

        /// <summary>How much the cutoff rises per degree a second of change, in Hz.</summary>
        public const float Beta = 0.02f;

        /// <summary>The cutoff of the change's own estimate, in Hz.</summary>
        public const float SpeedCutoff = 1f;

        // The thumb's direction is a unit vector; its components are weighed as degrees by this, about the
        // angle a small change of them turns it.
        private const float DirectionDegrees = Mathf.Rad2Deg;

        /// <summary>
        /// One step: the angle shown from <paramref name="shown"/> toward <paramref name="measured"/> after
        /// <paramref name="elapsed"/> seconds, with <paramref name="speed"/> the change's estimate (degrees a
        /// second) before and after. Pure.
        /// </summary>
        public static float Step(float shown, float measured, float elapsed, ref float speed, float scale = 1f)
        {
            if (elapsed <= 0f)
            {
                return shown;
            }

            float raw = (measured - shown) * scale / elapsed;
            speed = Mathf.Lerp(speed, raw, Share(SpeedCutoff, elapsed));
            float cutoff = MinCutoff + (Beta * Mathf.Abs(speed));
            return Mathf.Lerp(shown, measured, Share(cutoff, elapsed));
        }

        /// <summary>
        /// <see cref="Step(float, float, float, ref float, float)"/> for each axis of a point, such as the
        /// person's thumb from their index fingertip in palms, <paramref name="scale"/> weighing its units as
        /// degrees. Pure.
        /// </summary>
        public static Vector2 Step(Vector2 shown, Vector2 measured, float elapsed, ref Vector2 speed, float scale)
        {
            float x = Step(shown.x, measured.x, elapsed, ref speed.x, scale);
            float y = Step(shown.y, measured.y, elapsed, ref speed.y, scale);
            return new Vector2(x, y);
        }

        /// <summary>
        /// About how many degrees a thumb turns as its tip moves by a palm: about a radian, the thumb being
        /// about as long as the palm. Weighs <see cref="Step(Vector2, Vector2, float, ref Vector2, float)"/> in palms.
        /// </summary>
        public const float DegreesPerPalm = Mathf.Rad2Deg;

        /// <summary>
        /// Writes into <paramref name="shown"/> each value stepped toward <paramref name="measured"/>, with
        /// <paramref name="speeds"/> the changes' estimates before and after; the thumb's follow share is taken
        /// as measured. Pure apart from writing the caller's buffers.
        /// </summary>
        public static void Step(FingerPose shown, FingerPose measured, float elapsed, FingerPose speeds)
        {
            float[] values = shown.Values;
            float[] targets = measured.Values;
            float[] changes = speeds.Values;
            for (int i = 0; i < values.Length; i++)
            {
                if (i == FingerPose.AimAt)
                {
                    values[i] = targets[i];
                    continue;
                }

                float scale = i < FingerPose.AngleCount ? 1f : DirectionDegrees;
                values[i] = Step(values[i], targets[i], elapsed, ref changes[i], scale);
            }
        }

        // The share of the way a first-order low-pass at cutoff Hz moves in elapsed seconds.
        private static float Share(float cutoff, float elapsed)
        {
            float tau = 1f / (2f * Mathf.PI * cutoff);
            return 1f / (1f + (tau / elapsed));
        }
    }
}
