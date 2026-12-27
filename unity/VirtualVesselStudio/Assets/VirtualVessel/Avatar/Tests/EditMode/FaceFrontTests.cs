using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The face's front as measured, and hands kept in front of it (avatar detailed design 7.10).</summary>
    public sealed class FaceFrontTests
    {
        private const float Tolerance = 1e-4f;

        // A head bone at 1.5 m and a face part 16 cm across and 20 cm high on it, 0.1 m up.
        private static readonly Vector3 s_bone = new Vector3(0f, 1.5f, 0f);
        private static readonly PartShape s_face = new PartShape(new Vector3(0f, 0.1f, 0f), new Vector3(0.08f, 0.1f, 0.09f));

        [Test]
        public void TheFront_IsTheFrontMostPointAcrossTheFace_AndNoneBeyondIt()
        {
            // A face flat 8 cm in front of the bone, with points behind it, and a nose 11 cm out at the middle.
            List<Vector3> points = Flat(0.08f, 0.005f);
            points.AddRange(Flat(-0.05f, 0.005f));
            points.Add(s_bone + new Vector3(0f, 0.1f, 0.11f));

            FaceFront front = FaceFront.Measure(points, s_bone, s_face);

            Assert.That(front.At(0.05f, 0.15f), Is.EqualTo(0.08f).Within(Tolerance), "The front-most point, not the ones behind.");
            Assert.That(front.At(0f, 0.1f), Is.GreaterThan(0.085f).And.LessThan(0.11f), "The nose reaches out past the flat face, eased between the cells.");
            Assert.That(front.At(0.3f, 0.1f), Is.Null, "Beside the head nothing is measured.");
            Assert.That(FaceFront.Measure(new List<Vector3>(), s_bone, s_face), Is.Null);
            Assert.That(FaceFront.Measure(points, s_bone, new PartShape(Vector3.zero, Vector3.zero)), Is.Null, "A face with no size.");
        }

        [Test]
        public void AGapBetweenTheMeshsPoints_IsFilledFromAroundIt_ButTheGridDoesNotGrowPastTheHead()
        {
            // Points two cells apart: every other cell has none.
            float cellAcross = 2f * s_face.Radii.x * 1.1f / FaceFront.Cells;
            List<Vector3> sparse = Flat(0.08f, 2f * cellAcross, 0.06f);

            FaceFront front = FaceFront.Measure(sparse, s_bone, s_face);

            for (float x = -0.05f; x <= 0.05f; x += 0.0037f)
            {
                Assert.That(front.At(x, 0.1f), Is.EqualTo(0.08f).Within(Tolerance), $"Filled at {x}.");
            }

            Assert.That(front.At(0f, 0.1f + 0.095f), Is.Null, "Two cells past the points' edge, nothing.");
        }

        [Test]
        public void TheFront_ReachesPastTheFacesPart_WhichLeavesTheOutermostPointsOut()
        {
            // A head an ellipsoid 9 x 12 x 10 cm about 0.1 m above its bone: its part leaves out the outermost
            // points on each side, and the front at the middle is the ellipsoid's.
            (Vector3[] rest, bool[] has) = Skeleton();
            Vector3 center = rest[(int)AvatarBone.Head] + new Vector3(0f, 0.1f, 0f);
            var head = new List<Vector3>();
            var random = new System.Random(5);
            for (int i = 0; i < 8000; i++)
            {
                float z = (float)((random.NextDouble() * 2.0) - 1.0);
                float around = (float)(random.NextDouble() * 2.0 * Mathf.PI);
                float ring = Mathf.Sqrt(1f - (z * z));
                head.Add(center + Vector3.Scale(new Vector3(ring * Mathf.Cos(around), ring * Mathf.Sin(around), z), new Vector3(0.09f, 0.12f, 0.1f)));
            }

            AvatarBodyShape shape = AvatarBodyShape.Measure(rest, has, new Dictionary<AvatarBone, IReadOnlyList<Vector3>> { [AvatarBone.Head] = head }, head);

            Assert.That(shape.Face.Center.z + shape.Face.Radii.z, Is.LessThan(0.095f), "The part's front is inside the head's.");
            Assert.That(shape.FaceFront.At(0f, 0.1f), Is.EqualTo(0.1f).Within(0.003f), "The front is the head's.");
            float side = shape.FaceFront.At(0.06f, 0.1f).Value;
            Assert.That(side, Is.EqualTo(0.1f * Mathf.Sqrt(1f - (0.06f * 0.06f / (0.09f * 0.09f)))).Within(0.01f), "And curves back with it.");
        }

        [Test]
        public void TheLineAlongTheCamerasAxis_MeetsTheFront_AsTheHeadIsTurned()
        {
            FaceFront front = FaceFront.Measure(Flat(0.08f, 0.005f), s_bone, s_face);
            var bone = new Vector3(0.01f, 1.55f, 0.02f);
            var straight = new AvatarFace(Vector3.zero, bone + s_face.Center, Quaternion.identity, s_face.Radii, front, bone);
            Assert.That(straight.FrontZ(0.03f, 1.62f), Is.EqualTo(0.02f + 0.08f).Within(Tolerance));

            Quaternion turned = Quaternion.AngleAxis(25f, Vector3.up) * Quaternion.AngleAxis(-15f, Vector3.right);
            var face = new AvatarFace(Vector3.zero, bone + (turned * s_face.Center), turned, s_face.Radii, front, bone);
            float z = face.FrontZ(0.03f, 1.62f).Value;
            Vector3 local = Quaternion.Inverse(turned) * (new Vector3(0.03f, 1.62f, z) - bone);
            Assert.That(local.z, Is.EqualTo(0.08f).Within(1e-3f), "The point found is on the turned face.");

            var away = new AvatarFace(Vector3.zero, bone, Quaternion.AngleAxis(180f, Vector3.up), s_face.Radii, front, bone);
            Assert.That(away.FrontZ(0.03f, 1.62f), Is.Null, "A head turned away shows the camera no face.");
            Assert.That(straight.FrontZ(0.3f, 1.62f), Is.Null, "Beside the head.");
            Assert.That(new AvatarFace(Vector3.zero, bone, Quaternion.identity, s_face.Radii).FrontZ(0f, 1.6f), Is.Null, "Not measured.");
        }

        [Test]
        public void AHandOnTheFace_LiesOnItsFrontAsMeasured_NotOnThePartsInsideIt()
        {
            // The face flat 12 cm out, past its part's 9 cm.
            FaceFront front = FaceFront.Measure(Flat(0.12f, 0.005f), s_bone, s_face);
            var face = new AvatarFace(new Vector3(0f, 1.55f, 0.09f), s_bone + s_face.Center, Quaternion.identity, s_face.Radii, front, s_bone);
            var near = new NearFace(new Vector2(0.1f, 0.2f), 1.5f, 1f);

            (Vector3 part, float share) = FacePlacement.FacePalm(near, face, new Vector3(0f, 1.6f, 0.02f), 0.01f, touching: 1f);

            Assert.That(part.z, Is.EqualTo(0.12f + 0.01f).Within(Tolerance), "On the front, a hand's thickness off.");
            Assert.That(share, Is.EqualTo(1f));
            var partOnly = new AvatarFace(face.Nose, face.Center, face.Head, face.Radii);
            (Vector3 onPart, _) = FacePlacement.FacePalm(near, partOnly, new Vector3(0f, 1.6f, 0.02f), 0.01f, touching: 1f);
            Assert.That(onPart.z, Is.LessThan(0.1f), "Without the front, on the part's.");
        }

        /// <summary>
        /// Points across the face part's grid (and a little past it), <paramref name="z"/> in front of the head
        /// bone, every <paramref name="step"/> across and up; up to <paramref name="up"/> above and below its middle.
        /// </summary>
        private static List<Vector3> Flat(float z, float step, float up = 0.1f)
        {
            var points = new List<Vector3>();
            for (float x = -0.08f; x <= 0.0801f; x += step)
            {
                for (float y = 0.1f - up; y <= 0.1f + up + 1e-4f; y += step)
                {
                    points.Add(s_bone + new Vector3(x, y, z));
                }
            }

            return points;
        }

        private static (Vector3[] Positions, bool[] Has) Skeleton()
        {
            var rest = new Vector3[AvatarBones.Count];
            var has = new bool[AvatarBones.Count];
            foreach (AvatarBone bone in AvatarBones.Required)
            {
                has[(int)bone] = true;
            }

            rest[(int)AvatarBone.Hips] = new Vector3(0f, 1f, 0f);
            rest[(int)AvatarBone.Spine] = new Vector3(0f, 1.1f, 0f);
            rest[(int)AvatarBone.Head] = s_bone;
            rest[(int)AvatarBone.LeftUpperArm] = new Vector3(-0.1f, 1.38f, 0f);
            rest[(int)AvatarBone.RightUpperArm] = new Vector3(0.1f, 1.38f, 0f);
            rest[(int)AvatarBone.LeftLowerArm] = new Vector3(-0.35f, 1.38f, 0f);
            rest[(int)AvatarBone.RightLowerArm] = new Vector3(0.35f, 1.38f, 0f);
            rest[(int)AvatarBone.LeftHand] = new Vector3(-0.58f, 1.38f, 0f);
            rest[(int)AvatarBone.RightHand] = new Vector3(0.58f, 1.38f, 0f);
            return (rest, has);
        }
    }
}
