using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// A part of the body on its bone: its center from the bone and its half sizes, both along the avatar
    /// root's axes in the reference pose, so the bone's rotation turns it. The head is an ellipsoid; a part
    /// of the torso is an upright elliptic cylinder, its half height in <see cref="Radii"/>.y.
    /// </summary>
    public readonly struct PartShape
    {
        public PartShape(Vector3 center, Vector3 radii)
        {
            Center = center;
            Radii = radii;
        }

        public Vector3 Center { get; }

        public Vector3 Radii { get; }
    }

    /// <summary>How thick an arm is, as the radii of the capsules around its bones, and how far the hand reaches past the wrist.</summary>
    public readonly struct ArmShape
    {
        public ArmShape(float upperRadius, float lowerRadius, float handLength, float handRadius)
        {
            UpperRadius = upperRadius;
            LowerRadius = lowerRadius;
            HandLength = handLength;
            HandRadius = handRadius;
        }

        public float UpperRadius { get; }

        public float LowerRadius { get; }

        public float HandLength { get; }

        public float HandRadius { get; }
    }

    /// <summary>
    /// A model's body in the reference pose, measured once when it loads (avatar detailed design 7.6): where
    /// its upper-body bones are, how big its head and torso are, and how thick its arms are, so the arms can
    /// be kept out of them (<see cref="ArmClearance"/>). Positions are in the avatar root's space, in meters.
    /// </summary>
    public sealed class AvatarBodyShape
    {
        // When an arm's mesh is not found, its thickness as a share of the upper arm's length.
        private const float FallbackUpperRadius = 0.18f;
        private const float FallbackLowerRadius = 0.15f;
        private const float FallbackHandLength = 0.70f;
        private const float FallbackHandRadius = 0.12f;

        // Fewer points than this on a part of the torso say nothing of its size.
        private const int MinTorsoPoints = 20;

        // Shares of the points left out on each side, so ears and tufts that stick out do not set the head's
        // size: on the samples (2026-10-24) the top 5% of one head's points reached 20 cm above its crown.
        private const float Outliers = 0.05f;

        private readonly Vector3[] _rest;
        private readonly bool[] _has;
        private readonly ArmShape _left;
        private readonly ArmShape _right;
        private readonly PartShape?[] _torso;
        private readonly PartShape?[] _hips;

        /// <param name="rest">Per <see cref="AvatarBone"/>, where the bone is in the reference pose; read only where <paramref name="has"/> is true.</param>
        /// <param name="torso">The parts of the torso on Spine, Chest, and UpperChest, in that order; null for one not measured.</param>
        /// <param name="top">
        /// The highest point of the head and what hangs from it (hair tufts, ears, a hat), in the root's space;
        /// 0 when not measured. The head's box leaves such outliers out, but the avatar is that tall.
        /// </param>
        /// <param name="hips">The <see cref="HipsBands"/> bands around the hips, the thighs, and what hangs from them, from the top; null for one not measured.</param>
        /// <param name="face">The head without the hair that sways (<see cref="Face"/>); the whole head when null.</param>
        /// <param name="front">How far forward the face reaches across it (<see cref="FaceFront"/>); not measured when null.</param>
        public AvatarBodyShape(Vector3[] rest, bool[] has, PartShape head, ArmShape left, ArmShape right, PartShape?[] torso = null, float top = 0f, PartShape?[] hips = null, PartShape? face = null, FaceFront front = null)
        {
            if (rest == null || rest.Length < AvatarBones.Count || has == null || has.Length < AvatarBones.Count)
            {
                throw new ArgumentException("One position and one flag per bone are needed.");
            }

            _rest = (Vector3[])rest.Clone();
            _has = (bool[])has.Clone();
            Head = head;
            Face = face ?? head;
            FaceFront = front;
            _left = left;
            _right = right;
            Top = top;
            _torso = new PartShape?[TorsoBones.Count];
            if (torso != null)
            {
                Array.Copy(torso, _torso, Math.Min(torso.Length, _torso.Length));
            }

            _hips = new PartShape?[HipsBands];
            if (hips != null)
            {
                Array.Copy(hips, _hips, Math.Min(hips.Length, _hips.Length));
            }
        }

        /// <summary>
        /// How many bands, one above the other, the hips and thighs and what hangs from them (a skirt) are
        /// measured in: a skirt flares, and one box would be as wide at the waist as at the hem.
        /// </summary>
        public const int HipsBands = 4;

        /// <summary>The bones the torso's parts are on, from the bottom.</summary>
        public static IReadOnlyList<AvatarBone> TorsoBones { get; } = new[] { AvatarBone.Spine, AvatarBone.Chest, AvatarBone.UpperChest };

        public PartShape Head { get; }

        /// <summary>
        /// The head without the hair that sways (spring bones), around the head bone as <see cref="Head"/>:
        /// the face and the skull, for where the face is and how big (<see cref="AvatarFace"/>). With the hair,
        /// one model's head was 34 cm across with its braids and 27 cm high, and hands put by such a face went
        /// below the mouth (2026-12-25). The whole head when too few points do not sway.
        /// </summary>
        public PartShape Face { get; }

        /// <summary>
        /// How far forward the head reaches across the face (<see cref="Avatar.FaceFront"/>), for a hand put on
        /// it; null when not measured.
        /// </summary>
        public FaceFront FaceFront { get; }

        /// <summary>The highest point of the head and what hangs from it, in the root's space; 0 when not measured.</summary>
        public float Top { get; }

        /// <summary>The height used for a model whose body could not be measured: a typical avatar's.</summary>
        public const float TypicalHeight = 1.6f;

        /// <summary>
        /// The height from the root, at the feet, to the top of the head in the reference pose, in meters, including
        /// what sticks up from it (tall ears, a hat), so a frame built on it holds the whole avatar; for a model not
        /// measured, <see cref="TypicalHeight"/>. Pure.
        /// </summary>
        public static float HeightOf(AvatarBodyShape shape)
        {
            if (shape == null || !shape.Has(AvatarBone.Head))
            {
                return TypicalHeight;
            }

            float top = Mathf.Max(shape.Rest(AvatarBone.Head).y + shape.Head.Center.y + shape.Head.Radii.y, shape.Top);
            return top > 0f ? top : TypicalHeight;
        }

        /// <summary>The part of the torso on the <paramref name="index"/>th of <see cref="TorsoBones"/>; null when not measured.</summary>
        public PartShape? Torso(int index)
        {
            return _torso[index];
        }

        /// <summary>
        /// The <paramref name="band"/>th band, from the top, of the hips, the thighs, and what hangs from them,
        /// as a part on the hips bone; null when not measured.
        /// </summary>
        public PartShape? Hips(int band)
        {
            return _hips[band];
        }

        public bool Has(AvatarBone bone)
        {
            return _has[(int)bone];
        }

        public Vector3 Rest(AvatarBone bone)
        {
            return _rest[(int)bone];
        }

        public ArmShape Arm(bool left)
        {
            return left ? _left : _right;
        }

        /// <summary>
        /// The shape from the bones' rest positions and the mesh's points in the reference pose, grouped by
        /// the humanoid bone that the bone moving them most is or hangs from: <see cref="AvatarBone.Head"/>
        /// (with the hair and ears on it), the torso's bones, and each upper arm, forearm, and hand (with its
        /// fingers). Null without the head, arms, or hands. Pure.
        /// </summary>
        /// <param name="still">The head's points that no swaying bone moves, for <see cref="Face"/>; none when null.</param>
        public static AvatarBodyShape Measure(Vector3[] rest, bool[] has, IReadOnlyDictionary<AvatarBone, IReadOnlyList<Vector3>> points, IReadOnlyList<Vector3> still = null)
        {
            foreach (AvatarBone bone in AvatarBones.Required)
            {
                if (!has[(int)bone])
                {
                    return null;
                }
            }

            IReadOnlyList<Vector3> head = Points(points, AvatarBone.Head);
            if (head.Count == 0)
            {
                return null;
            }

            // Hair that hangs below the neck would make the head reach the chest; only the head itself counts.
            Vector3 headBone = rest[(int)AvatarBone.Head];
            float floor = has[(int)AvatarBone.Neck] ? rest[(int)AvatarBone.Neck].y : headBone.y;
            var above = new List<Vector3>(head.Count);
            foreach (Vector3 point in head)
            {
                if (point.y >= floor)
                {
                    above.Add(point);
                }
            }

            if (above.Count == 0)
            {
                return null;
            }

            var stillAbove = new List<Vector3>(still?.Count ?? 0);
            if (still != null)
            {
                foreach (Vector3 point in still)
                {
                    if (point.y >= floor)
                    {
                        stillAbove.Add(point);
                    }
                }
            }

            var torso = new PartShape?[TorsoBones.Count];
            for (int i = 0; i < torso.Length; i++)
            {
                AvatarBone bone = TorsoBones[i];
                IReadOnlyList<Vector3> found = Points(points, bone);
                torso[i] = has[(int)bone] && found.Count >= MinTorsoPoints ? Box(found, rest[(int)bone]) : (PartShape?)null;
            }

            float highest = float.MinValue;
            foreach (Vector3 point in above)
            {
                highest = Mathf.Max(highest, point.y);
            }

            // A skirt hangs from the hips or is skinned to the thighs; both go in the bands.
            var lower = new List<Vector3>(Points(points, AvatarBone.Hips));
            lower.AddRange(Points(points, AvatarBone.LeftUpperLeg));
            lower.AddRange(Points(points, AvatarBone.RightUpperLeg));
            PartShape?[] hips = has[(int)AvatarBone.Hips] ? MeasureHips(lower, rest[(int)AvatarBone.Hips]) : null;
            PartShape? face = stillAbove.Count >= MinTorsoPoints ? Box(stillAbove, headBone) : (PartShape?)null;
            PartShape headBox = Box(above, headBone);
            FaceFront front = face is PartShape stillBox ? FaceFront.Measure(stillAbove, headBone, stillBox) : FaceFront.Measure(above, headBone, headBox);
            return new AvatarBodyShape(rest, has, headBox, MeasureArm(rest, points, left: true), MeasureArm(rest, points, left: false), torso, highest, hips, face, front);
        }

        /// <summary>
        /// The points of the hips and thighs, from the highest to the lowest once the outliers are left out, in
        /// <see cref="HipsBands"/> bands of the same height, each a box around its own points that fills its
        /// band's height, so the bands stack without gaps; a band with too few points is left out.
        /// </summary>
        private static PartShape?[] MeasureHips(IReadOnlyList<Vector3> points, Vector3 origin)
        {
            var bands = new PartShape?[HipsBands];
            if (points.Count < MinTorsoPoints)
            {
                return bands;
            }

            var ys = new List<float>(points.Count);
            foreach (Vector3 point in points)
            {
                ys.Add(point.y);
            }

            (float bottom, float top) = Range(ys);
            float height = (top - bottom) / HipsBands;
            if (height <= 0f)
            {
                return bands;
            }

            var found = new List<Vector3>(points.Count);
            for (int band = 0; band < HipsBands; band++)
            {
                float upper = top - (band * height);
                float lower = upper - height;
                found.Clear();
                foreach (Vector3 point in points)
                {
                    if (point.y <= upper && point.y >= lower)
                    {
                        found.Add(point);
                    }
                }

                if (found.Count >= MinTorsoPoints)
                {
                    PartShape box = Box(found, origin);
                    bands[band] = new PartShape(
                        new Vector3(box.Center.x, ((upper + lower) * 0.5f) - origin.y, box.Center.z),
                        new Vector3(box.Radii.x, height * 0.5f, box.Radii.z));
                }
            }

            return bands;
        }

        /// <summary>The box around most of <paramref name="points"/>, as a center from <paramref name="origin"/> and half sizes. Needs a point.</summary>
        private static PartShape Box(IReadOnlyList<Vector3> points, Vector3 origin)
        {
            var xs = new List<float>(points.Count);
            var ys = new List<float>(points.Count);
            var zs = new List<float>(points.Count);
            foreach (Vector3 point in points)
            {
                xs.Add(point.x);
                ys.Add(point.y);
                zs.Add(point.z);
            }

            (float minX, float maxX) = Range(xs);
            (float minY, float maxY) = Range(ys);
            (float minZ, float maxZ) = Range(zs);
            return new PartShape(
                new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f) - origin,
                new Vector3((maxX - minX) * 0.5f, (maxY - minY) * 0.5f, (maxZ - minZ) * 0.5f));
        }

        private static ArmShape MeasureArm(Vector3[] rest, IReadOnlyDictionary<AvatarBone, IReadOnlyList<Vector3>> points, bool left)
        {
            ArmSide side = ArmSide.Of(left);
            AvatarBone upper = side.UpperArmBone;
            AvatarBone lower = side.LowerArmBone;
            AvatarBone hand = side.HandBone;
            Vector3 shoulderAt = rest[(int)upper];
            Vector3 elbowAt = rest[(int)lower];
            Vector3 wristAt = rest[(int)hand];
            float length = Vector3.Distance(shoulderAt, elbowAt);

            float upperRadius = Thickness(Points(points, upper), shoulderAt, elbowAt);
            float lowerRadius = Thickness(Points(points, lower), elbowAt, wristAt);
            float handRadius = Thickness(Points(points, hand), wristAt, wristAt + (wristAt - elbowAt));
            float handLength = Reach(Points(points, hand), wristAt, (wristAt - elbowAt).normalized);
            return new ArmShape(
                upperRadius > 0f ? upperRadius : length * FallbackUpperRadius,
                lowerRadius > 0f ? lowerRadius : length * FallbackLowerRadius,
                handLength > 0f ? handLength : length * FallbackHandLength,
                handRadius > 0f ? handRadius : length * FallbackHandRadius);
        }

        /// <summary>
        /// How far most points lie from the line through a bone: the median distance of those along its
        /// middle, so the joints' bulges at either end do not count. 0 without points or a bone.
        /// </summary>
        public static float Thickness(IReadOnlyList<Vector3> points, Vector3 from, Vector3 to)
        {
            Vector3 axis = to - from;
            float length = axis.magnitude;
            if (length < 1e-6f)
            {
                return 0f;
            }

            axis /= length;
            var distances = new List<float>();
            foreach (Vector3 point in points)
            {
                float along = Vector3.Dot(point - from, axis) / length;
                if (along >= 0.2f && along <= 0.8f)
                {
                    distances.Add(Vector3.ProjectOnPlane(point - from, axis).magnitude);
                }
            }

            if (distances.Count == 0)
            {
                return 0f;
            }

            distances.Sort();
            return distances[distances.Count / 2];
        }

        /// <summary>How far the points reach past <paramref name="from"/> along <paramref name="direction"/>, leaving out the farthest few. 0 without points.</summary>
        public static float Reach(IReadOnlyList<Vector3> points, Vector3 from, Vector3 direction)
        {
            if (points.Count == 0)
            {
                return 0f;
            }

            var along = new List<float>(points.Count);
            foreach (Vector3 point in points)
            {
                along.Add(Vector3.Dot(point - from, direction));
            }

            return Math.Max(0f, Range(along).Max);
        }

        private static IReadOnlyList<Vector3> Points(IReadOnlyDictionary<AvatarBone, IReadOnlyList<Vector3>> points, AvatarBone bone)
        {
            return points != null && points.TryGetValue(bone, out IReadOnlyList<Vector3> found) && found != null ? found : Array.Empty<Vector3>();
        }

        /// <summary>The smallest and largest values once the outliers on each side are left out. Sorts the list.</summary>
        private static (float Min, float Max) Range(List<float> values)
        {
            values.Sort();
            int skip = (int)(values.Count * Outliers);
            return (values[skip], values[values.Count - 1 - skip]);
        }
    }
}
