using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Reading the hand's part nearest the nose from the camera's image (avatar detailed design 7.10).</summary>
    public sealed class NearFaceTests
    {
        // The camera sees the person with 0.8 image heights to a meter, the image's middle at the origin of
        // person space's across and up (raised by Lift so every point is in the image).
        private const float PerMeter = 0.8f;
        private const float Lift = 1.3f;

        private static readonly Vector3 s_nose = new Vector3(0f, 1.6f, 0.1f);
        private static readonly Vector3 s_leftEar = new Vector3(-0.07f, 1.6f, 0f);
        private static readonly Vector3 s_rightEar = new Vector3(0.07f, 1.6f, 0f);

        [Test]
        public void ThePartNearestTheNose_IsTheJointsMean_WeightedByNearness()
        {
            Vector2 nose = Vector2.zero;
            Vector2[] images = { Image(new Vector2(0.5f, 0f)), Image(new Vector2(0.2f, 0f)), Image(new Vector2(2f, 0f)) };
            Vector3[] joints = { new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(3f, 0f, 0f) };

            (Vector2 seen, Vector3 joint) = NearFace.Nearest(images, joints, nose, 1f);

            // Weights fall by e for every 0.15 face widths further than the nearest.
            float next = Mathf.Exp(-0.3f / 0.15f);
            float far = Mathf.Exp(-1.8f / 0.15f);
            float sum = 1f + next + far;
            Assert.That(seen.x, Is.EqualTo(((0.2f * 1f) + (0.5f * next) + (2f * far)) / sum).Within(1e-4f));
            Assert.That(joint.x, Is.EqualTo(((2f * 1f) + (1f * next) + (3f * far)) / sum).Within(1e-4f));
            Assert.That(NearFace.Nearest(new Vector2[0], new Vector3[0], nose, 1f).Joint, Is.EqualTo(Vector3.zero), "No joints.");
        }

        [Test]
        public void AnImagePosition_IsAcrossAndUpInImageHeights_ThePersonsRightPositive()
        {
            Vector2 at = NearFace.InImage(new Vector2(0.25f, 0.75f));
            Assert.That(at.x, Is.EqualTo(-0.25f * HandPose.ImageAspect).Within(1e-6f), "The image's left is the person's right.");
            Assert.That(at.y, Is.EqualTo(-0.75f).Within(1e-6f), "Down the image is down.");
        }

        [Test]
        public void TheImagesScale_IsReadFromTheEarsAndShoulders_NotFromAPersonSideOn()
        {
            BodyPose body = Body(new Vector3(0.2f, 1.2f, 0.2f));
            Assert.That(NearFace.ImagePerMeter(body), Is.EqualTo(PerMeter).Within(1e-4f));

            body.JointConfidence[(int)BodyJoint.LeftShoulder] = 0f;
            Assert.That(NearFace.ImagePerMeter(body), Is.EqualTo(PerMeter).Within(1e-4f), "From the ears alone.");

            Set(body, BodyJoint.LeftEar, new Vector3(0f, 1.6f, -0.07f));
            Set(body, BodyJoint.RightEar, new Vector3(0f, 1.6f, 0.07f));
            Assert.That(NearFace.ImagePerMeter(body), Is.EqualTo(0f), "Side on, the ears on one line.");
        }

        [Test]
        public void AHandFoundFarFromTheBodysWrist_IsMovedOntoIt()
        {
            var hand = new Vector2(0f, 0f);
            Assert.That(NearFace.OntoWrist(hand, new Vector2(0.07f, 0f), 0.1f), Is.EqualTo(Vector2.zero), "0.7 face widths apart, as found.");
            Assert.That(Vector2.Distance(NearFace.OntoWrist(hand, new Vector2(0.15f, 0f), 0.1f), new Vector2(0.15f, 0f)), Is.LessThan(1e-6f), "1.5 apart, fully onto it.");
            Assert.That(NearFace.OntoWrist(hand, new Vector2(0.1f, 0f), 0.1f).x, Is.EqualTo(0.05f).Within(1e-5f), "1 apart, half way.");
            Assert.That(NearFace.OntoWrist(hand, new Vector2(1f, 0f), 0f), Is.EqualTo(Vector2.zero), "No face width.");
        }

        [Test]
        public void ThePartNearestTheNose_IsReadInTheImage_ItsDepthAndPlaceOnTheHandFromTheHandsJoints()
        {
            // The index fingertip at the right of the mouth, the rest of the hand far below the face. The hand's
            // joints in person space hang 5 cm lower, as on the body's wrist; across and up come from the image.
            var tip = new Vector3(0.02f, 1.58f, 0.15f);
            var low = new Vector3(0.2f, 1.2f, 0.2f);
            TrackingFrame frame = Frame(low, tip, new Vector3(0f, -0.05f, 0f), Vector2.zero);

            NearFace near = NearFace.Of(frame, ArmSide.Right, mirror: false);

            Assert.That(near.Weight, Is.EqualTo(1f));
            Assert.That(near.Offset.x, Is.EqualTo(0.02f / 0.14f).Within(1e-3f));
            Assert.That(near.Offset.y, Is.EqualTo(-0.02f / 0.14f).Within(1e-3f), "Where the image shows it, not 5 cm lower.");
            Assert.That(near.Front, Is.EqualTo(0.15f / 0.14f).Within(1e-3f), "In front of the ears, as the joint is.");
            Vector3 reach = (tip + new Vector3(0f, -0.05f, 0f) - (new Vector3(0.2f, 1.2f, 0.2f) + new Vector3(0f, -0.05f, 0f))) / 0.09f;
            Assert.That(Vector3.Distance(near.Reach, reach), Is.LessThan(1e-3f), "From the palm's middle, in palms.");
            Assert.That(near.HandSeen, Is.True, "Read from the hand's joints.");

            // In a mirror the avatar's left hand is the person's right one, reflected.
            NearFace mirrored = NearFace.Of(frame, ArmSide.Left, mirror: true);
            Assert.That(mirrored.Offset.x, Is.EqualTo(-near.Offset.x).Within(1e-5f));
            Assert.That(mirrored.Offset.y, Is.EqualTo(near.Offset.y).Within(1e-5f));
            Assert.That(mirrored.Reach.x, Is.EqualTo(-near.Reach.x).Within(1e-5f));

            // The hand found 2 face widths off the body's wrist in the image, as the other hand taken for it,
            // is read as on the body's wrist.
            TrackingFrame off = Frame(low, tip, new Vector3(0f, -0.05f, 0f), new Vector2(0.28f, 0f));
            Assert.That(Vector2.Distance(NearFace.Of(off, ArmSide.Right, mirror: false).Offset, near.Offset), Is.LessThan(1e-3f));
        }

        [Test]
        public void WithoutTheHand_ThePalmIsAlongTheForearm()
        {
            var wrist = new Vector3(0.07f, 1.4f, 0.1f);
            TrackingFrame frame = Frame(wrist, wrist, Vector3.zero, Vector2.zero);
            frame.RightHand.Status = TrackingStatus.Lost;

            NearFace near = NearFace.Of(frame, ArmSide.Right, mirror: false);

            // The forearm points straight up from the elbow 0.2 m below; the palm 0.65 face widths along it.
            Assert.That(near.Offset.x, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(near.Offset.y, Is.EqualTo(((1.4f + (0.65f * 0.14f)) - 1.6f) / 0.14f).Within(1e-4f));
            Assert.That(near.Reach, Is.EqualTo(Vector3.zero));
            Assert.That(near.HandSeen, Is.False, "Without the hand's joints, which the avatar's hand then lacks too.");
        }

        [Test]
        public void TheShoulderNearerThePart_IsReadInFaceWidthsFromTheNose()
        {
            var tip = new Vector3(0.02f, 1.58f, 0.15f);
            TrackingFrame frame = Frame(new Vector3(0.2f, 1.2f, 0.2f), tip, Vector3.zero, Vector2.zero);
            var right = new Vector2(0.18f / 0.14f, -0.2f / 0.14f);

            Vector2? shoulder = NearFace.Of(frame, ArmSide.Right, mirror: false).Shoulder;
            Assert.That(shoulder.HasValue, Is.True);
            Assert.That(Vector2.Distance(shoulder.Value, right), Is.LessThan(1e-3f), "The person's right one, nearer the fingertip, read in the image.");
            Vector2? mirrored = NearFace.Of(frame, ArmSide.Left, mirror: true).Shoulder;
            Assert.That(Vector2.Distance(mirrored.Value, new Vector2(-right.x, right.y)), Is.LessThan(1e-3f), "Reflected in a mirror, as the part is.");

            frame.RightHand.Status = TrackingStatus.Lost;
            Assert.That(Vector2.Distance(NearFace.Of(frame, ArmSide.Right, mirror: false).Shoulder.Value, right), Is.LessThan(1e-3f), "Without the hand, from person space.");

            frame.Body.JointConfidence[(int)BodyJoint.LeftShoulder] = 0f;
            Assert.That(NearFace.Of(frame, ArmSide.Right, mirror: false).Shoulder.HasValue, Is.False, "Without both shoulders seen.");
            Assert.That(NearFace.NearerShoulder(new Vector2(-1f, 0f), new Vector2(-1.2f, -1f), new Vector2(1.2f, -1f)).x, Is.EqualTo(-1.2f), "The nearer of the two.");
        }

        // A frame of the person with the right wrist at wrist (the elbow 0.2 m straight below it) and a right
        // hand whose index fingertip is at tip and other joints at the wrist, its middle finger's base 0.09 m
        // above its own wrist; the hand's joints moved by jointsBy in person space and its image by imageBy
        // (meters across and up).
        private static TrackingFrame Frame(Vector3 wrist, Vector3 tip, Vector3 jointsBy, Vector2 imageBy)
        {
            var frame = new TrackingFrame();
            BodyPose body = frame.Body;
            body.Status = TrackingStatus.Tracked;
            body.Confidence = 1f;
            Set(body, BodyJoint.Nose, s_nose);
            Set(body, BodyJoint.LeftEar, s_leftEar);
            Set(body, BodyJoint.RightEar, s_rightEar);
            Set(body, BodyJoint.LeftShoulder, new Vector3(-0.18f, 1.4f, 0f));
            Set(body, BodyJoint.RightShoulder, new Vector3(0.18f, 1.4f, 0f));
            Set(body, BodyJoint.RightElbow, wrist + new Vector3(0f, -0.2f, 0f));
            Set(body, BodyJoint.RightWrist, wrist);

            HandPose hand = frame.RightHand;
            hand.Status = TrackingStatus.Tracked;
            hand.Confidence = 1f;
            var shift = new Vector3(imageBy.x, imageBy.y, 0f);
            for (int i = 0; i < HandPose.JointCount; i++)
            {
                Vector3 at = i == (int)HandJoint.IndexTip ? tip : wrist;
                hand.Positions[i] = at + jointsBy;
                hand.ImagePositions[i] = ImageOf(at + shift);
            }

            hand[HandJoint.Wrist] = wrist + new Vector3(0f, -0.09f, 0f) + jointsBy;
            hand.ImagePositions[(int)HandJoint.Wrist] = ImageOf(wrist + shift);
            return frame;
        }

        private static BodyPose Body(Vector3 wrist)
        {
            return Frame(wrist, wrist, Vector3.zero, Vector2.zero).Body;
        }

        private static void Set(BodyPose body, BodyJoint joint, Vector3 at)
        {
            body[joint] = at;
            body.JointConfidence[(int)joint] = 1f;
            body.ImagePositions[(int)joint] = ImageOf(at);
        }

        // Where the camera shows a point in person space: the image's left is the person's right.
        private static Vector2 ImageOf(Vector3 at)
        {
            return new Vector2(0.5f - (at.x * PerMeter / HandPose.ImageAspect), 0.5f - ((at.y - Lift) * PerMeter));
        }

        // An image position for a point across and up from the nose in image heights, as InImage reads it.
        private static Vector2 Image(Vector2 fromNose)
        {
            return new Vector2(-fromNose.x / HandPose.ImageAspect, -fromNose.y);
        }
    }
}
