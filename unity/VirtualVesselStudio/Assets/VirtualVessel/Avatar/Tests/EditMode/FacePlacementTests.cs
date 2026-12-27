using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Putting a hand seen by the face by the avatar's face (avatar detailed design 7.10).</summary>
    public sealed class FacePlacementTests
    {
        [Test]
        public void APalmByTheFace_GoesAsManyOfTheAvatarsFaceWidthsFromItsNose_InFrontOfItsHead()
        {
            // A head part 0.2 m wide (a face 0.17 m between the ears), its middle at 1.6 m, the nose below it.
            var face = new AvatarFace(new Vector3(0f, 1.53f, 0.1f), new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(0.1f, 0.12f, 0.1f));
            Assert.That(face.Width, Is.EqualTo(0.17f).Within(1e-5f));
            var cheek = new NearFace(new Vector2(0.3f, 0.1f), 0.7f, 1f);
            (Vector3 placed, float share) = FacePlacement.FacePalm(cheek, face, new Vector3(0.1f, 1.4f, -0.02f), 0.015f);
            float inside = 1f - ((0.051f / 0.1f) * (0.051f / 0.1f)) - ((0.053f / 0.12f) * (0.053f / 0.12f));
            Assert.That(Vector3.Distance(placed, new Vector3(0.051f, 1.547f, (0.1f * Mathf.Sqrt(inside)) + 0.015f)), Is.LessThan(1e-4f), "On the head's front, a hand's half thickness off it.");
            Assert.That(share, Is.EqualTo(1f));
            Assert.That(FacePlacement.FacePalm(cheek, face, new Vector3(0.1f, 1.4f, 0.2f), 0.015f).Part.z, Is.EqualTo(0.2f).Within(1e-5f), "Already in front, as deep.");

            // Seen behind the ears: in the head at the arms' depth, it is left to the arms; behind the head, put by the face.
            var behind = new NearFace(new Vector2(0.3f, 0.1f), -0.2f, 1f);
            (Vector3 inHead, float inHeadShare) = FacePlacement.FacePalm(behind, face, new Vector3(0.1f, 1.4f, -0.02f), 0.015f);
            Assert.That(inHead.z, Is.EqualTo(-0.02f).Within(1e-5f));
            Assert.That(inHeadShare, Is.EqualTo(0f).Within(1e-5f), "Deep in the head, not put by the face.");
            (Vector3 back, float backShare) = FacePlacement.FacePalm(behind, face, new Vector3(0.1f, 1.4f, -0.15f), 0.015f);
            Assert.That(back.z, Is.EqualTo(-0.15f).Within(1e-5f));
            Assert.That(backShare, Is.EqualTo(1f), "Behind the head, by the face.");
            var beside = new NearFace(new Vector2(1f, 0f), 0.7f, 1f);
            Assert.That(Vector3.Distance(FacePlacement.FacePalm(beside, face, new Vector3(0.1f, 1.4f, -0.02f), 0.015f).Part, new Vector3(0.17f, 1.53f, -0.02f)), Is.LessThan(1e-5f), "Out of the head's outline, as deep.");

            // A head turned 90 degrees to its left, its nose along +X: across and up stay where the face puts
            // the part, and only its depth changes, to the head's side seen from the camera.
            var turned = new AvatarFace(new Vector3(0.1f, 1.53f, 0f), new Vector3(0f, 1.6f, 0f), Quaternion.AngleAxis(90f, Vector3.up), new Vector3(0.1f, 0.12f, 0.1f));
            Vector3 onTurned = FacePlacement.FacePalm(new NearFace(new Vector2(-0.5f, 0.1f), 0.7f, 1f), turned, new Vector3(0f, 1.4f, 0f), 0.015f).Part;
            float side = 1f - ((0.015f / 0.1f) * (0.015f / 0.1f)) - ((0.053f / 0.12f) * (0.053f / 0.12f));
            Assert.That(Vector3.Distance(onTurned, new Vector3(0.015f, 1.547f, (0.1f * Mathf.Sqrt(side)) + 0.015f)), Is.LessThan(1e-4f), $"{onTurned}");
        }

        [Test]
        public void APartOnTheMouth_OfAHeadBentDown_StaysAtTheMouthsHeight_InFrontOfTheFace()
        {
            // Moved along the head's own front, a hand on the mouth of a head bent down went up to the eyes.
            Quaternion bent = Quaternion.AngleAxis(30f, Vector3.right);
            var face = new AvatarFace(new Vector3(0f, 1.56f, 0.09f), new Vector3(0f, 1.6f, 0f), bent, new Vector3(0.1f, 0.12f, 0.1f));
            var mouth = new NearFace(new Vector2(0f, -0.2f), 1.5f, 1f);
            const float margin = 0.015f;

            (Vector3 part, float share) = FacePlacement.FacePalm(mouth, face, new Vector3(0f, 1.4f, 0f), margin, touching: 1f);

            Assert.That(part.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(part.y, Is.EqualTo(1.56f - (0.2f * face.Width)).Within(1e-5f), "As far below the nose as the person's, in face widths.");
            Assert.That(OnHead(face, part - new Vector3(0f, 0f, margin)), Is.EqualTo(1f).Within(1e-3f), "On the head's part, the margin in front of it along the camera's axis.");
            Assert.That(OnHead(face, part - new Vector3(0f, 0f, margin + 0.002f)), Is.LessThan(1f), "On its front, not its back.");
            Assert.That(share, Is.EqualTo(1f));
        }

        [Test]
        public void APartTouchingTheFace_GoesOntoIt_FromAheadOfIt_AsFarAsItTouches()
        {
            var face = new AvatarFace(new Vector3(0f, 1.53f, 0.1f), new Vector3(0f, 1.6f, 0f), Quaternion.identity, new Vector3(0.1f, 0.12f, 0.1f));
            var cheek = new NearFace(new Vector2(0.3f, 0.1f), 1.5f, 1f);
            var ahead = new Vector3(0.1f, 1.4f, 0.3f);
            float surface = (0.1f * Mathf.Sqrt(1f - ((0.051f / 0.1f) * (0.051f / 0.1f)) - ((0.053f / 0.12f) * (0.053f / 0.12f)))) + 0.015f;

            // The arms put the hand ahead of the face; a hand on the face is put on it, one not touching left as deep.
            Assert.That(FacePlacement.FacePalm(cheek, face, ahead, 0.015f, touching: 1f).Part.z, Is.EqualTo(surface).Within(1e-4f));
            Assert.That(FacePlacement.FacePalm(cheek, face, ahead, 0.015f, touching: 0f).Part.z, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(FacePlacement.FacePalm(cheek, face, ahead, 0.015f, touching: 0.5f).Part.z, Is.EqualTo((0.3f + surface) * 0.5f).Within(1e-4f));

            // Near the outline it goes on less, so the depth does not jump as the hand crosses it: 0.15 in from
            // it (1 less the outline's squared share there), half way.
            float across = Mathf.Sqrt(1f - 0.15f) * 0.1f / face.Width;
            Vector3 rim = FacePlacement.FacePalm(new NearFace(new Vector2(across, 0.07f / face.Width), 1.5f, 1f), face, ahead, 0.015f, touching: 1f).Part;
            float rimSurface = (0.1f * Mathf.Sqrt(0.15f)) + 0.015f;
            Assert.That(rim.z, Is.EqualTo((0.3f + rimSurface) * 0.5f).Within(1e-3f));
        }

        [Test]
        public void Touching_IsInFrontOfTheEars_NotFarOut_OnABentArm()
        {
            Vector3 upper = Vector3.down;
            Vector3 bentUp = Vector3.up;
            Assert.That(FacePlacement.Touching(1.5f, upper, bentUp), Is.EqualTo(1f).Within(1e-5f), "Hands on the mouth read 1.1-1.9 face widths in front of the ears.");
            Assert.That(FacePlacement.Touching(2.6f, upper, bentUp), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(FacePlacement.Touching(3.2f, upper, bentUp), Is.EqualTo(0f), "Reached out toward the camera.");
            Assert.That(FacePlacement.Touching(0.15f, upper, bentUp), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(FacePlacement.Touching(-0.1f, upper, bentUp), Is.EqualTo(0f), "Behind the ears.");
            Assert.That(FacePlacement.Touching(1.5f, upper, upper), Is.EqualTo(0f), "A straight arm reaches out.");
        }

        [Test]
        public void TheChord_AlongTheCamerasAxis_ThroughTheHeadsPart()
        {
            var face = new AvatarFace(Vector3.zero, new Vector3(0f, 1.6f, 0.02f), Quaternion.identity, new Vector3(0.08f, 0.12f, 0.1f));
            (float middle, float half, float inside, float depth) = FacePlacement.Chord(face, new Vector3(0f, 1.6f, 5f)).Value;
            Assert.That(middle, Is.EqualTo(0.02f).Within(1e-5f), "Through the middle, whatever the depth asked at.");
            Assert.That(half, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(inside, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(depth, Is.EqualTo(0.1f).Within(1e-5f));

            var (_, offHalf, offInside, _) = FacePlacement.Chord(face, new Vector3(0.04f, 1.6f, 0f)).Value;
            Assert.That(offInside, Is.EqualTo(0.75f).Within(1e-5f), "Half way out across.");
            Assert.That(offHalf, Is.EqualTo(0.1f * Mathf.Sqrt(0.75f)).Within(1e-5f));
            Assert.That(FacePlacement.Chord(face, new Vector3(0.09f, 1.6f, 0f)).HasValue, Is.False, "Beside the head.");

            // Turned side on, the part is as deep as it was wide.
            var turned = new AvatarFace(Vector3.zero, new Vector3(0f, 1.6f, 0.02f), Quaternion.AngleAxis(90f, Vector3.up), new Vector3(0.08f, 0.12f, 0.1f));
            Assert.That(FacePlacement.Chord(turned, new Vector3(0f, 1.6f, 0f)).Value.Depth, Is.EqualTo(0.08f).Within(1e-5f));
        }

        [Test]
        public void TouchingHands_AreHeldByTheFace_AsOne_AsFarAsTheyTouch()
        {
            // A heart before the face: held each on its own, the fingertips met before were put apart again.
            var left = new Vector3(0.02f, 0.01f, 0f);
            var right = new Vector3(-0.04f, 0.01f, 0.02f);
            (Vector3 apartLeft, Vector3 apartRight) = FacePlacement.Together(left, right, true, true, 0f);
            Assert.That(apartLeft, Is.EqualTo(left), "Not touching, each as its own part needs.");
            Assert.That(apartRight, Is.EqualTo(right));

            (Vector3 bothLeft, Vector3 bothRight) = FacePlacement.Together(left, right, true, true, 1f);
            Assert.That(Vector3.Distance(bothLeft, bothRight), Is.LessThan(1e-6f), "Touching, both alike, so the met fingertips stay met.");
            Assert.That(Vector3.Distance(bothLeft, (left + right) * 0.5f), Is.LessThan(1e-6f), "By the middle of the two moves.");

            (Vector3 halfLeft, Vector3 halfRight) = FacePlacement.Together(left, right, true, true, 0.5f);
            Assert.That(Vector3.Distance(halfLeft, Vector3.Lerp(left, (left + right) * 0.5f, 0.5f)), Is.LessThan(1e-6f), "As far as they touch.");
            Assert.That(Vector3.Distance(halfRight, Vector3.Lerp(right, (left + right) * 0.5f, 0.5f)), Is.LessThan(1e-6f));

            (Vector3 oneLeft, Vector3 oneRight) = FacePlacement.Together(left, Vector3.zero, true, false, 1f);
            Assert.That(Vector3.Distance(oneLeft, left) + Vector3.Distance(oneRight, left), Is.LessThan(1e-6f), "One held, the other goes with it.");
        }

        [Test]
        public void AHandNearerTheShouldersThanTheFace_IsPlacedByTheBody()
        {
            // The person's right shoulder 1.16 face widths out and 0.85 below the nose, as on the recordings.
            var shoulder = new Vector2(1.16f, -0.85f);

            // Both hands of a heart held just above the shoulder (the user's recording "164225" at 5.5 s).
            Assert.That(FacePlacement.ByShoulder(new Vector2(1.08f, -0.54f), shoulder), Is.EqualTo(1f).Within(1e-4f), "The hand over the shoulder.");
            Assert.That(FacePlacement.ByShoulder(new Vector2(1.57f, -0.49f), shoulder), Is.EqualTo(1f).Within(1e-4f), "The hand beside it.");

            // Hands on the face stay with it.
            Assert.That(FacePlacement.ByShoulder(new Vector2(0.6f, -0.2f), shoulder), Is.EqualTo(0f), "On the cheek.");
            Assert.That(FacePlacement.ByShoulder(new Vector2(0.6f, -0.6f), shoulder), Is.EqualTo(0f), "At the jaw, nearer the face than the shoulder.");
            Assert.That(FacePlacement.ByShoulder(new Vector2(0.55f, 0f), shoulder), Is.EqualTo(0f), "At the ear.");
            Assert.That(FacePlacement.ByShoulder(new Vector2(1.08f, -0.54f), null), Is.EqualTo(0f), "Without the shoulders seen, by the face as before.");

            // On the line from the face's middle (0.1 below the nose, 0.5 round) to a shoulder 2 face widths
            // out (0.25 round): as near both at 1.125, half the full share nearer the shoulder at 1.225.
            var far = new Vector2(2f, -0.1f);
            Assert.That(FacePlacement.ByShoulder(new Vector2(1.125f, -0.1f), far), Is.EqualTo(0f).Within(1e-4f), "As near both.");
            Assert.That(FacePlacement.ByShoulder(new Vector2(1.125f + (FacePlacement.ShoulderNearerShare * 0.25f), -0.1f), far), Is.EqualTo(0.5f).Within(1e-4f), "Eased.");

            var near = new NearFace(new Vector2(1.08f, -0.54f), 1f, 1f, Vector3.zero, shoulder: shoulder);
            Assert.That(FacePlacement.NearFaceShare(near.Offset), Is.GreaterThan(0.5f), "By its distance from the nose alone, mostly by the face.");
            Assert.That(FacePlacement.NearFaceShare(near), Is.EqualTo(0f).Within(1e-4f), "Nearer the shoulder, by the body.");
            var cheek = new NearFace(new Vector2(0.6f, -0.2f), 1f, 1f, Vector3.zero, shoulder: shoulder);
            Assert.That(FacePlacement.NearFaceShare(cheek), Is.EqualTo(FacePlacement.NearFaceShare(cheek.Offset)), "On the cheek, as before.");
        }

        // How far out from the middle of the face's head part a point is, as a share of the way to its surface.
        private static float OnHead(AvatarFace face, Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(face.Head) * (point - face.Center);
            return new Vector3(local.x / face.Radii.x, local.y / face.Radii.y, local.z / face.Radii.z).magnitude;
        }
    }
}
