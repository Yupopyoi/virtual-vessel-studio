using System;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// From the tracked face values (<see cref="FaceShape"/>, 0 to 1) to the avatar's expressions and
    /// gaze (avatar detailed design 7.4). The defaults hold what the Voom prototype learned: both eyes
    /// blink together unless one clearly winks, the mouth shapes never add up past fully open, and the
    /// feelings stay weak so they do not take over the face.
    /// </summary>
    /// <remarks>
    /// Settings, set when built and not changed while in use; <see cref="For"/> builds one from the
    /// user's <see cref="FaceTuning"/>. MediaPipe's face values rarely reach 1, so the curves end well
    /// below it. The defaults come from camera checks: raised after the first (2026-10-20), where the
    /// eyes, brows, and mouth moved too little, then set to what the user tuned on later checks
    /// (2026-10-21): eyes 111% (70%, then 110%, 120%, and 120% of that), brows 144% (120%, then 120%),
    /// mouth 70%, and gaze 70% of the raised curves (avatar detailed design 7.4).
    /// </remarks>
    public sealed class ExpressionMapping
    {
        public static readonly ExpressionMapping Default = new ExpressionMapping();

        /// <summary>
        /// The mapping for the automatic motion's made-up face: the user's tuning is for their own face and does not
        /// apply, and a smile goes all the way. Tracking stops short of a full smile so a real face held part way
        /// stays natural, but a whole-face smile that closes the eyes, held short of full, looked half-lidded
        /// (user's remark, 2026-12-20). The whole-face smile comes from raised cheeks alone, never from the mouth's
        /// corners (a lower end of 1 is never passed), so a soft smile of the mouth stays a smile of the mouth.
        /// </summary>
        public static readonly ExpressionMapping Motion = new ExpressionMapping
        {
            Happy = new ExpressionCurve(1f, 2f),
            CheekSquint = new ExpressionCurve(0.15f, 0.5f),
            CenterGaze = false,
        };

        /// <summary>Eye closing: below the lower end the eye is open, above the upper end closed.</summary>
        public ExpressionCurve Blink { get; set; } = new ExpressionCurve(0.23f, 0.54f);

        /// <summary>Close both eyes alike unless one eye is closed this much more than the other (a wink).</summary>
        public bool SyncBlink { get; set; } = true;

        /// <summary>
        /// Closing one eye squints the other, so a wink shows as a difference rather than one eye alone; this
        /// is the difference in the tracked values that counts as one. On the
        /// user's recording (2026-12-30) a closed eye read only about 0.65 and the open one about 0.4: 0.3 told
        /// 0-2% of the frames of a wink, 0.15 told 82% and none of the blinks. Once a wink is told, half of
        /// this keeps it (<see cref="Eyes(float, float, float, float, bool, float, int, out int)"/>).
        /// </summary>
        public float WinkDifference { get; set; } = 0.15f;

        public ExpressionCurve JawOpen { get; set; } = new ExpressionCurve(0.03f, 0.57f);

        /// <summary>
        /// How far the lips are apart, from the jaw: the rounded and wide mouths (u, e, i) show only
        /// as far as the mouth is open. Pucker and smile values stay well above 0 with the lips at
        /// rest, which otherwise showed a small open "u" on a closed mouth (2026-10-21).
        /// </summary>
        public ExpressionCurve LipsApart { get; set; } = new ExpressionCurve(0.04f, 0.12f);

        public ExpressionCurve Funnel { get; set; } = new ExpressionCurve(0.07f, 0.57f);

        public ExpressionCurve Pucker { get; set; } = new ExpressionCurve(0.14f, 0.86f);

        public ExpressionCurve Stretch { get; set; } = new ExpressionCurve(0.07f, 0.5f);

        public ExpressionCurve Smile { get; set; } = new ExpressionCurve(0.21f, 0.86f);

        /// <summary>How much a closed-mouth smile shows as the "i" mouth.</summary>
        public float IhFromSmile { get; set; } = 0.5f;

        public ExpressionCurve Happy { get; set; } = new ExpressionCurve(0.15f, 0.6f, 0.8f);

        public ExpressionCurve CheekSquint { get; set; } = new ExpressionCurve(0.15f, 0.5f, 0.8f);

        public ExpressionCurve BrowInnerUp { get; set; } = new ExpressionCurve(0.104f, 0.35f);

        public ExpressionCurve EyeWide { get; set; } = new ExpressionCurve(0.014f, 0.175f);

        public ExpressionCurve MouthFrown { get; set; } = new ExpressionCurve(0.035f, 0.242f);

        public ExpressionCurve BrowDown { get; set; } = new ExpressionCurve(0.069f, 0.275f);

        /// <summary>The outer brows raised, for raised brows on a face moved part by part.</summary>
        public ExpressionCurve BrowOuterUp { get; set; } = new ExpressionCurve(0.104f, 0.35f);

        /// <summary>The mouth's corners raised, on a face moved part by part.</summary>
        public ExpressionCurve SmileMouth { get; set; } = new ExpressionCurve(0.15f, 0.6f);

        /// <summary>How far drawn-down brows narrow the eyes on a face moved part by part.</summary>
        public float EyeAngryFromBrows { get; set; } = 0.5f;

        /// <summary>The weight of the feelings Surprised, Sad, and Angry at their strongest.</summary>
        public float FeelingGain { get; set; } = 0.8f;

        /// <summary>The look value (in minus out, up minus down) at which the eyes reach their range.</summary>
        public float GazeFullScale { get; set; } = 0.5f;

        /// <summary>How far the eyes turn at most, as a share of the model's eye range.</summary>
        public float MaxLook { get; set; } = 1f;

        /// <summary>
        /// Whether the gaze is taken from where the person usually looks (<see cref="NextGazeCenter"/>) rather
        /// than from the tracked values' zero. Off for the automatic motion, whose made-up gaze has no offset.
        /// </summary>
        public bool CenterGaze { get; set; } = true;

        /// <summary>
        /// Where the gaze's center starts when tracking starts: on the user's camera the tracked values read about
        /// 0.45 down looking at the screen (MediaPipe takes the upper lid over the eye for looking down), and
        /// little aside. Starting here, nobody has to look at the screen first (user's remark, 2026-12-30).
        /// </summary>
        public static readonly Vector2 GazeCenterStart = new Vector2(0f, -0.45f);

        /// <summary>
        /// How fast the center moves when tracking starts, in tracked units a second; it slows as
        /// 1 / sqrt(1 + seconds learned) down to <see cref="GazeCenterRate"/>.
        /// </summary>
        public const float GazeCenterStepStart = 0.15f;

        /// <summary>
        /// How fast the center moves at least, in tracked units a second, toward where the person looks; a step
        /// of fixed size either way tends to the median, so a glance away moves it little. Tried on the user's
        /// recording (2026-12-30): 0.015 left the center off for long after a start that looked aside, 0.03
        /// followed a glance almost all the way.
        /// </summary>
        public const float GazeCenterRate = 0.02f;

        /// <summary>
        /// How far the center may be from the tracked values' zero: aside, and down and up. Only the tracker's
        /// offset belongs in the center, so a long look away at the start moves it this far at most; on the
        /// user's recording, 9 s looking aside first left it 0.12 off at most afterward, instead of 0.23.
        /// </summary>
        public const float GazeCenterMaxYaw = 0.25f;

        /// <inheritdoc cref="GazeCenterMaxYaw"/>
        public const float GazeCenterMinPitch = -0.8f;

        /// <inheritdoc cref="GazeCenterMaxYaw"/>
        public const float GazeCenterMaxPitch = 0f;

        /// <summary>
        /// The mapping for the user's <paramref name="tuning"/>: each part's curves made that many times
        /// as sensitive, and a wink told apart by a difference that many times smaller, or never when
        /// the user does not allow winks. Pure.
        /// </summary>
        public static ExpressionMapping For(FaceTuning tuning)
        {
            ExpressionMapping d = Default;
            if (tuning == null)
            {
                return d;
            }

            float eyes = tuning.Get(FaceTuningPart.Eyes);
            float brows = tuning.Get(FaceTuningPart.Brows);
            float mouth = tuning.Get(FaceTuningPart.Mouth);
            float smile = tuning.Get(FaceTuningPart.Smile);
            return new ExpressionMapping
            {
                Blink = d.Blink.Sensitive(eyes),
                SyncBlink = d.SyncBlink,
                WinkDifference = tuning.Winks ? d.WinkDifference / tuning.Get(FaceTuningPart.Wink) : float.PositiveInfinity,
                CenterGaze = d.CenterGaze,
                JawOpen = d.JawOpen.Sensitive(mouth),
                LipsApart = d.LipsApart.Sensitive(mouth),
                Funnel = d.Funnel.Sensitive(mouth),
                Pucker = d.Pucker.Sensitive(mouth),
                Stretch = d.Stretch.Sensitive(mouth),
                Smile = d.Smile.Sensitive(mouth),
                IhFromSmile = d.IhFromSmile,
                Happy = d.Happy.Sensitive(smile),
                CheekSquint = d.CheekSquint.Sensitive(smile),
                BrowInnerUp = d.BrowInnerUp.Sensitive(brows),
                EyeWide = d.EyeWide.Sensitive(brows),
                MouthFrown = d.MouthFrown.Sensitive(brows),
                BrowDown = d.BrowDown.Sensitive(brows),
                BrowOuterUp = d.BrowOuterUp.Sensitive(brows),
                SmileMouth = d.SmileMouth.Sensitive(smile),
                EyeAngryFromBrows = d.EyeAngryFromBrows,
                FeelingGain = d.FeelingGain,
                GazeFullScale = d.GazeFullScale / tuning.Get(FaceTuningPart.Gaze),
                MaxLook = d.MaxLook,
            };
        }

        /// <summary>
        /// Writes the expressions, the face parts, the Expression Signal, and the gaze for
        /// <paramref name="face"/> into <paramref name="into"/>; the head is left as it is. Both the
        /// whole-face expressions and the parts are written; the model in use takes one of them
        /// (<see cref="ExpressionController"/>). With <paramref name="mirror"/>, the person's left drives
        /// the avatar's right (avatar detailed design 6.6). Pure apart from writing the caller's buffer,
        /// which is reused per observation (CLAUDE.md 15.1, 23).
        /// </summary>
        public void Evaluate(FacePose face, bool mirror, FaceTarget into)
        {
            Evaluate(face, mirror, FaceMemory.None, 0f, into);
        }

        /// <summary>
        /// As <see cref="Evaluate(FacePose, bool, FaceTarget)"/>, from what earlier observations left
        /// (<paramref name="memory"/>, <paramref name="elapsed"/> seconds ago): the gaze's center and a wink
        /// being held. Returns what this observation leaves for the next. Pure apart from writing the caller's buffer.
        /// </summary>
        public FaceMemory Evaluate(FacePose face, bool mirror, FaceMemory memory, float elapsed, FaceTarget into)
        {
            if (face == null)
            {
                throw new ArgumentNullException(nameof(face));
            }

            FaceFeatures features = Read(face, mirror, memory, elapsed, out FaceMemory next);
            Array.Clear(into.Weights, 0, into.Weights.Length);
            Array.Clear(into.Parts, 0, into.Parts.Length);
            WriteExpressions(features, IhFromSmile, into);
            WriteParts(features, EyeAngryFromBrows, into);
            WriteSignals(features, into);
            into.LookYaw = features.LookYaw;
            into.LookPitch = features.LookPitch;
            return next;
        }

        /// <summary>
        /// The tracked face through this mapping's curves, each value read once, in the avatar's own
        /// sides. Pure.
        /// </summary>
        internal FaceFeatures Read(FacePose face, bool mirror)
        {
            return Read(face, mirror, FaceMemory.None, 0f, out _);
        }

        /// <summary>As <see cref="Read(FacePose, bool)"/>, from what earlier observations left; <paramref name="next"/> is what this one leaves. Pure.</summary>
        internal FaceFeatures Read(FacePose face, bool mirror, FaceMemory memory, float elapsed, out FaceMemory next)
        {
            // The avatar's own side: the person's same side, or the other side when mirrored.
            float Side(FaceShape personLeft, FaceShape personRight, bool avatarLeft)
            {
                return face[avatarLeft != mirror ? personLeft : personRight];
            }

            float rawLeft = Side(FaceShape.EyeBlinkLeft, FaceShape.EyeBlinkRight, avatarLeft: true);
            float rawRight = Side(FaceShape.EyeBlinkLeft, FaceShape.EyeBlinkRight, avatarLeft: false);
            float lidLeft = Blink.Evaluate(rawLeft);
            float lidRight = Blink.Evaluate(rawRight);
            (float left, float right, bool together) = Eyes(lidLeft, lidRight, rawLeft, rawRight, SyncBlink, WinkDifference, memory.WinkSide, out int winkSide);
            float smile = Mean(face, FaceShape.MouthSmileLeft, FaceShape.MouthSmileRight);
            float stretch = Mean(face, FaceShape.MouthStretchLeft, FaceShape.MouthStretchRight);
            float browUp = BrowInnerUp.Evaluate(face[FaceShape.BrowInnerUp]);
            float eyeWide = EyeWide.Evaluate(Mean(face, FaceShape.EyeWideLeft, FaceShape.EyeWideRight));
            float frown = MouthFrown.Evaluate(Mean(face, FaceShape.MouthFrownLeft, FaceShape.MouthFrownRight));
            float browDown = BrowDown.Evaluate(Mean(face, FaceShape.BrowDownLeft, FaceShape.BrowDownRight));

            // Gaze: both eyes together. Looking in is toward the nose, the person's right for the left eye.
            float yaw = ((face[FaceShape.EyeLookInLeft] - face[FaceShape.EyeLookOutLeft]) + (face[FaceShape.EyeLookOutRight] - face[FaceShape.EyeLookInRight])) * 0.5f;
            float pitch = ((face[FaceShape.EyeLookUpLeft] - face[FaceShape.EyeLookDownLeft]) + (face[FaceShape.EyeLookUpRight] - face[FaceShape.EyeLookDownRight])) * 0.5f;

            // The gaze is taken from where the person usually looks: on the user's camera the values read about
            // 0.5 down and 0.15 aside looking at the screen, which the gaze setting made larger along with the
            // gaze, moving the eyes at rest (user's remark, 2026-12-30). Closing eyes read as looking down, so the
            // center learns only while they are open.
            Vector2 center = memory.GazeCenter;
            float learned = memory.GazeCenterSeconds;
            if (CenterGaze && Mathf.Max(lidLeft, lidRight) < 0.5f)
            {
                (center, learned) = NextGazeCenter(center, learned, new Vector2(yaw, pitch), elapsed);
            }

            if (CenterGaze)
            {
                yaw -= center.x;
                pitch -= center.y;
            }

            next = new FaceMemory(center, learned, winkSide);

            return new FaceFeatures
            {
                CloseLeft = left,
                CloseRight = right,
                Together = together,
                Jaw = JawOpen.Evaluate(face[FaceShape.JawOpen]),
                Apart = LipsApart.Evaluate(face[FaceShape.JawOpen]),
                Funnel = Funnel.Evaluate(face[FaceShape.MouthFunnel]),
                Pucker = Pucker.Evaluate(face[FaceShape.MouthPucker]),
                Stretch = Stretch.Evaluate(stretch),
                Smile = Smile.Evaluate(smile),
                Corners = SmileMouth.Evaluate(smile),
                BrowUp = browUp,
                BrowRaised = Mathf.Max(browUp, BrowOuterUp.Evaluate(Mean(face, FaceShape.BrowOuterUpLeft, FaceShape.BrowOuterUpRight))),
                BrowDown = browDown,
                Frown = frown,
                EyeWide = eyeWide,

                // VRM has no brow expressions, so the brows show through the feelings: raised brows alone
                // give half a surprise and wide eyes the rest, while sadness also needs the frown.
                Happy = Mathf.Max(Happy.Evaluate(SmileBeyondStretch(smile, stretch)), CheekSquint.Evaluate(Mean(face, FaceShape.CheekSquintLeft, FaceShape.CheekSquintRight))),
                Surprised = FeelingGain * browUp * (0.5f + (0.5f * eyeWide)),
                Sad = FeelingGain * Mathf.Min(browUp, frown),
                Angry = FeelingGain * browDown,
                LookYaw = (mirror ? -1f : 1f) * Mathf.Clamp(yaw / GazeFullScale, -1f, 1f) * MaxLook,

                // A closing lid reads as looking down, so the eyes look up and down only as far as they are open.
                LookPitch = Mathf.Clamp(pitch / GazeFullScale, -1f, 1f) * MaxLook * (1f - Mathf.Max(lidLeft, lidRight)),
            };
        }

        /// <summary>
        /// The whole-face expressions (VRM's standard ones) from <paramref name="f"/>. Pure apart from
        /// writing the caller's buffer.
        /// </summary>
        internal static void WriteExpressions(in FaceFeatures f, float ihFromSmile, FaceTarget into)
        {
            if (f.Together)
            {
                into[AvatarExpression.Blink] = f.CloseLeft;
            }
            else
            {
                into[AvatarExpression.BlinkLeft] = f.CloseLeft;
                into[AvatarExpression.BlinkRight] = f.CloseRight;
            }

            // Mouth: the five shapes share one opening, and a closed mouth shows none of them.
            float aa = f.Jaw * (1f - f.Funnel);
            float oh = f.Jaw * f.Funnel;
            float ou = Mathf.Max(f.Pucker, f.Funnel) * (1f - f.Jaw) * f.Apart;
            float ee = f.Stretch * f.Apart;
            float ih = f.Smile * ihFromSmile * (1f - f.Jaw) * f.Apart;
            float scale = MouthScale(aa + oh + ou + ee + ih);
            into[AvatarExpression.Aa] = aa * scale;
            into[AvatarExpression.Oh] = oh * scale;
            into[AvatarExpression.Ou] = ou * scale;
            into[AvatarExpression.Ee] = ee * scale;
            into[AvatarExpression.Ih] = ih * scale;

            into[AvatarExpression.Happy] = f.Happy;
            into[AvatarExpression.Surprised] = f.Surprised;
            into[AvatarExpression.Sad] = f.Sad;
            into[AvatarExpression.Angry] = f.Angry;
        }

        /// <summary>
        /// The parts, each on its own (avatar detailed design 7.4), as the Voom prototype moved VRoid's
        /// face: the eyes open and close on their own, the mouth smiles closed or open, the brows rise
        /// or fall alone. Pure apart from writing the caller's buffer.
        /// </summary>
        internal static void WriteParts(in FaceFeatures f, float eyeAngryFromBrows, FaceTarget into)
        {
            // The eyes follow only their own closing; a smile does not close them.
            into[FacePart.EyeCloseLeft] = f.CloseLeft;
            into[FacePart.EyeCloseRight] = f.CloseRight;
            into[FacePart.EyeWide] = f.EyeWide;
            into[FacePart.EyeAngry] = f.BrowDown * eyeAngryFromBrows;

            // Brows: raised inner brows with a frown are sad; raised brows otherwise are raised.
            float sad = Mathf.Min(f.BrowUp, f.Frown);
            into[FacePart.BrowSad] = sad;
            into[FacePart.BrowUp] = Mathf.Max(0f, f.BrowRaised - sad);
            into[FacePart.BrowDown] = f.BrowDown;

            // Mouth: raised corners are a smile, closed or open with the jaw; the vowels share the rest
            // of the opening. "i" is lips pulled sideways a little apart, "e" the same more open.
            float a = f.Jaw * (1f - f.Funnel) * (1f - f.Corners);
            float o = f.Jaw * f.Funnel;
            float u = Mathf.Max(f.Pucker, f.Funnel) * (1f - f.Jaw) * f.Apart;
            float e = f.Stretch * f.Jaw;
            float i = f.Stretch * f.Apart * (1f - f.Jaw);
            float openSmile = f.Corners * f.Jaw;
            float scale = MouthScale(a + o + u + e + i + openSmile);
            into[FacePart.MouthA] = a * scale;
            into[FacePart.MouthO] = o * scale;
            into[FacePart.MouthU] = u * scale;
            into[FacePart.MouthE] = e * scale;
            into[FacePart.MouthI] = i * scale;
            into[FacePart.MouthOpenSmile] = openSmile * scale;
            into[FacePart.MouthSmile] = f.Corners * (1f - f.Jaw);
            into[FacePart.MouthFrown] = f.Frown;
        }

        /// <summary>
        /// The Expression Signal: the feelings and the eyes and jaw as shown, before anything is fitted
        /// to the model. Pure apart from writing the caller's buffer.
        /// </summary>
        internal static void WriteSignals(in FaceFeatures f, FaceTarget into)
        {
            into[ExpressionSignal.Smile] = f.Happy;
            into[ExpressionSignal.Angry] = f.Angry;
            into[ExpressionSignal.Sad] = f.Sad;
            into[ExpressionSignal.Surprised] = f.Surprised;
            into[ExpressionSignal.EyeOpenLeft] = 1f - f.CloseLeft;
            into[ExpressionSignal.EyeOpenRight] = 1f - f.CloseRight;
            into[ExpressionSignal.MouthOpen] = f.Jaw;
        }

        /// <summary>
        /// The eyes' closing: alike (the mean of both) unless one is closed at least
        /// <paramref name="winkDifference"/> more, which keeps a wink. Pure.
        /// </summary>
        public static (float Left, float Right, bool Together) Eyes(float left, float right, bool sync, float winkDifference)
        {
            return Eyes(left, right, left, right, sync, winkDifference);
        }

        /// <summary>
        /// The eyes' closing from their shown values (<paramref name="left"/>, <paramref name="right"/>) and the
        /// tracked ones before the blink curve, which tell a wink: the curve tops out early, so a wink, which
        /// squints the other eye too, showed both eyes fully closed and read as a blink (2026-12-30). In a wink
        /// the other eye opens as far as the winking one closes, hiding that squint. Pure.
        /// </summary>
        public static (float Left, float Right, bool Together) Eyes(float left, float right, float rawLeft, float rawRight, bool sync, float winkDifference)
        {
            return Eyes(left, right, rawLeft, rawRight, sync, winkDifference, 0, out _);
        }

        /// <summary>
        /// As <see cref="Eyes(float, float, float, float, bool, float)"/>, holding a wink told before
        /// (<paramref name="heldSide"/>: -1 the left eye, 1 the right, 0 none) while the same eye stays closed by
        /// at least half the difference: the tracked values flicker around the difference during a wink, which
        /// otherwise showed a blink of both eyes for a frame. <paramref name="side"/> is the wink now. Pure.
        /// </summary>
        public static (float Left, float Right, bool Together) Eyes(float left, float right, float rawLeft, float rawRight, bool sync, float winkDifference, int heldSide, out int side)
        {
            side = 0;
            if (!sync)
            {
                return (left, right, false);
            }

            // Told from the tracked values only: after the curve, a blink with the eyes a little apart (0.45 and
            // 0.55) differed by 0.3 and read as a wink.
            bool told = Mathf.Abs(rawLeft - rawRight) >= winkDifference;
            bool held = heldSide != 0
                && (heldSide < 0 ? rawLeft > rawRight : rawRight > rawLeft)
                && Mathf.Abs(rawLeft - rawRight) >= winkDifference * 0.5f;
            if (!told && !held)
            {
                float both = (left + right) * 0.5f;
                return (both, both, true);
            }

            bool leftWinks = told
                ? rawLeft > rawRight || (rawLeft == rawRight && left >= right)
                : heldSide < 0;
            side = leftWinks ? -1 : 1;
            return leftWinks ? (left, right * (1f - left), false) : (left * (1f - right), right, false);
        }

        /// <summary>
        /// The gaze's center after an observation of <paramref name="gaze"/> (yaw and pitch as tracked) with the eyes
        /// open, <paramref name="elapsed"/> seconds after the last; <paramref name="learned"/> counts the seconds
        /// learned so far. It steps toward the gaze by a fixed amount either way, which tends to where the person
        /// looks most and lets a glance away move it little: quickly at first, then at <see cref="GazeCenterRate"/>,
        /// and never beyond the tracker's possible offset (<see cref="GazeCenterMaxYaw"/>). Pure.
        /// </summary>
        public static (Vector2 Center, float Learned) NextGazeCenter(Vector2 center, float learned, Vector2 gaze, float elapsed)
        {
            if (!(elapsed > 0f) || float.IsNaN(gaze.x) || float.IsNaN(gaze.y))
            {
                return (center, learned);
            }

            float step = Mathf.Max(GazeCenterRate, GazeCenterStepStart / Mathf.Sqrt(1f + learned)) * elapsed;
            var next = new Vector2(
                Mathf.Clamp(center.x + Mathf.Clamp(gaze.x - center.x, -step, step), -GazeCenterMaxYaw, GazeCenterMaxYaw),
                Mathf.Clamp(center.y + Mathf.Clamp(gaze.y - center.y, -step, step), GazeCenterMinPitch, GazeCenterMaxPitch));
            return (next, learned + elapsed);
        }

        /// <summary>
        /// How much of a smile is a smile and not the "i" mouth: the corners raised beyond the lips
        /// pulled sideways. Saying "i" pulls the lips sideways and raises the corners a little, which
        /// showed a smile, and many models close the eyes in their smile (2026-10-21). Raised cheeks
        /// still show a smile on their own. Pure.
        /// </summary>
        public static float SmileBeyondStretch(float smile, float stretch)
        {
            return Mathf.Max(0f, smile - stretch);
        }

        /// <summary>The mean of a value's left and right. Pure.</summary>
        private static float Mean(FacePose face, FaceShape left, FaceShape right)
        {
            return (face[left] + face[right]) * 0.5f;
        }

        /// <summary>The factor that keeps the mouth shapes at most fully open together: 1, or less above it. Pure.</summary>
        public static float MouthScale(float total)
        {
            return total > 1f ? 1f / total : 1f;
        }
    }
}
