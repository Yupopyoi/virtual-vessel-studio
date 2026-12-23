using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Steadies the fingers' measured angles where they hold still and lets them through at once where they
    /// move (avatar detailed design 7.5): each shown angle stays put while its measurement keeps within a
    /// band of it, drifting toward it slowly, and moves with the measurement as far as it goes past the band.
    /// The band is as wide as the measurement's own recent noise, so a finger read steadily follows closely
    /// and one read erratically, such as a thumb hidden in a fist, holds still.
    /// </summary>
    /// <remarks>
    /// Tracking smooths each hand's joints only lightly, so a hand's shape keeps up (tracking detailed
    /// design 8.2); the angles measured from them still shake. In a heart the user held still, a finger angle
    /// went back and forth by 3–5° every 0.1–0.2 s while the arms and the hand's turn moved by under 0.2 mm a
    /// frame (recording "1215", 2026-12-18), and the user wanted it steadied only while still. A low-pass whose
    /// cutoff rose with the change (the One Euro idea) steadied that, but with tracking's smoothing the fingers
    /// lagged their observations by about 0.14 s on the user's 10 recordings, and the user asked for the hands to
    /// keep up (2026-12-24). With the band, a move past it is not slowed at all: the fingers lagged 0.08 s, and
    /// moved about their 0.5 s mean by 0.97° where the person held them still, against 1.30°.
    /// </remarks>
    public static class FingerSmoothing
    {
        /// <summary>The narrowest band, in degrees: what a finger read steadily still shakes by.</summary>
        public const float MinBand = 3f;

        /// <summary>The widest band, in degrees: a finger read erratically holds still within this.</summary>
        public const float MaxBand = 20f;

        /// <summary>How many times its recent noise a value's band is.</summary>
        public const float NoiseBands = 1.5f;

        /// <summary>The cutoff of the noise's own estimate, in Hz: it settles over about half a second.</summary>
        public const float NoiseCutoff = 1f;

        /// <summary>How fast a shown value drifts toward a measurement within its band, in Hz (a time constant of about half a second).</summary>
        public const float DriftCutoff = 0.3f;

        // The thumb's direction is a unit vector; its components are weighed as degrees by this, about the
        // angle a small change of them turns it.
        private const float DirectionDegrees = Mathf.Rad2Deg;

        /// <summary>
        /// About how many degrees a thumb turns as its tip moves by a palm: about a radian, the thumb being
        /// about as long as the palm. Weighs <see cref="Step(Vector2, Vector2, float, ref Track, ref Track, float)"/> in palms.
        /// </summary>
        public const float DegreesPerPalm = Mathf.Rad2Deg;

        /// <summary>What steadying one value remembers between its measurements.</summary>
        public struct Track
        {
            /// <summary>The last measurement and the one before it, in the value's own units.</summary>
            public float Last;

            public float BeforeLast;

            /// <summary>How many measurements there are to go by, at most 2.</summary>
            public int Count;

            /// <summary>The measurement's recent noise in degrees: half its second difference, low-passed.</summary>
            public float Noise;

            /// <summary>A track that starts from <paramref name="measured"/>, with no noise known yet.</summary>
            public static Track From(float measured)
            {
                return new Track { Last = measured, Count = 1 };
            }
        }

        /// <summary>
        /// One step: the value shown from <paramref name="shown"/> toward <paramref name="measured"/> after
        /// <paramref name="elapsed"/> seconds, with <paramref name="track"/> before and after; <paramref name="scale"/>
        /// weighs the value's units as degrees. A measurement the same as the last, such as one observation read
        /// again on the next frame, tells nothing new of the noise. Pure apart from the track.
        /// </summary>
        public static float Step(float shown, float measured, float elapsed, ref Track track, float scale = 1f)
        {
            if (elapsed <= 0f)
            {
                return shown;
            }

            if (track.Count == 0 || measured != track.Last)
            {
                track = Next(track, measured, elapsed, scale);
            }

            return Follow(shown, measured, Band(track.Noise) / scale, elapsed);
        }

        /// <summary>
        /// <see cref="Step(float, float, float, ref Track, float)"/> for each axis of a point, such as the
        /// person's thumb from their index fingertip in palms, <paramref name="scale"/> weighing its units as
        /// degrees. Pure apart from the tracks.
        /// </summary>
        public static Vector2 Step(Vector2 shown, Vector2 measured, float elapsed, ref Track x, ref Track y, float scale)
        {
            return new Vector2(Step(shown.x, measured.x, elapsed, ref x, scale), Step(shown.y, measured.y, elapsed, ref y, scale));
        }

        /// <summary>
        /// Writes into <paramref name="shown"/> each value stepped toward <paramref name="measured"/>, with
        /// <paramref name="tracks"/> before and after; the thumb's follow share is taken as measured. Pure apart
        /// from writing the caller's buffers.
        /// </summary>
        public static void Step(FingerPose shown, FingerPose measured, float elapsed, Tracks tracks)
        {
            float[] values = shown.Values;
            float[] targets = measured.Values;
            for (int i = 0; i < values.Length; i++)
            {
                if (i == FingerPose.AimAt)
                {
                    values[i] = targets[i];
                    continue;
                }

                values[i] = Step(values[i], targets[i], elapsed, ref tracks.Values[i], ScaleOf(i));
            }
        }

        /// <summary>The band a value with <paramref name="noise"/> degrees of recent noise holds still within, in degrees. Pure.</summary>
        public static float Band(float noise)
        {
            return Mathf.Clamp(NoiseBands * noise, MinBand, MaxBand);
        }

        /// <summary>
        /// The value shown after <paramref name="elapsed"/> seconds: <paramref name="shown"/> moved with
        /// <paramref name="measured"/> as far as it is past <paramref name="band"/> of it, and toward it within the
        /// band at <see cref="DriftCutoff"/>. Pure.
        /// </summary>
        public static float Follow(float shown, float measured, float band, float elapsed)
        {
            float gap = measured - shown;
            float drift = Share(DriftCutoff, elapsed);
            float past = Mathf.Abs(gap) - band;
            return past <= 0f ? shown + (gap * drift) : shown + (Mathf.Sign(gap) * (past + (band * drift)));
        }

        /// <summary>
        /// The track after <paramref name="measured"/>, <paramref name="elapsed"/> seconds after the last: its noise
        /// moved toward half the second difference of the last three measurements, in degrees. Pure.
        /// </summary>
        public static Track Next(Track track, float measured, float elapsed, float scale = 1f)
        {
            float noise = track.Noise;
            if (track.Count >= 2)
            {
                float jolt = Mathf.Abs(measured - (2f * track.Last) + track.BeforeLast) * 0.5f * scale;
                noise = Mathf.Lerp(noise, jolt, Share(NoiseCutoff, elapsed));
            }

            return new Track { Last = measured, BeforeLast = track.Last, Count = Mathf.Min(track.Count + 1, 2), Noise = noise };
        }

        /// <summary>How a value of a <see cref="FingerPose"/> is weighed as degrees: the angles as they are, the thumb's direction by <see cref="DirectionDegrees"/>.</summary>
        public static float ScaleOf(int index)
        {
            return index < FingerPose.AngleCount ? 1f : DirectionDegrees;
        }

        // The share of the way a first-order low-pass at cutoff Hz moves in elapsed seconds.
        private static float Share(float cutoff, float elapsed)
        {
            float tau = 1f / (2f * Mathf.PI * cutoff);
            return 1f / (1f + (tau / elapsed));
        }

        /// <summary>The tracks of one hand's values (<see cref="FingerPose.Values"/>). Reused (CLAUDE.md 23).</summary>
        public sealed class Tracks
        {
            public Track[] Values { get; } = new Track[FingerPose.AimAt + 1];

            /// <summary>Starts every value's track again from <paramref name="measured"/>.</summary>
            public void StartFrom(FingerPose measured)
            {
                for (int i = 0; i < Values.Length; i++)
                {
                    Values[i] = Track.From(measured.Values[i]);
                }
            }
        }
    }
}
