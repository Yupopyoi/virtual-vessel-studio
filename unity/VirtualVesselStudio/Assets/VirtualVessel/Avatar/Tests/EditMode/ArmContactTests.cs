using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Telling folded arms and hands on the hips, and how the unseen hands rest there (avatar detailed design 7.10).</summary>
    public sealed class ArmContactTests
    {
        // In the torso's frame (+X the avatar's right, +Y up, +Z front), for the left arm; wrists in shares
        // of the shoulder width from the shoulder middle.
        private static readonly Vector3 s_foldedUpper = new Vector3(0f, -1f, 0.2f);
        private static readonly Vector3 s_foldedForearm = new Vector3(1f, 0.1f, 0.2f);
        private static readonly Vector3 s_foldedWrist = new Vector3(0.1f, -0.6f, 0.5f);
        private static readonly Vector3 s_hipsUpper = new Vector3(-0.5f, -1f, -0.2f);
        private static readonly Vector3 s_hipsForearm = new Vector3(0.6f, -0.5f, 0f);
        private static readonly Vector3 s_hipsWrist = new Vector3(-0.6f, -1f, 0f);

        [Test]
        public void AForearmAcrossTheChest_IsFolded()
        {
            Assert.That(ArmContact.Folding(true, s_foldedUpper, s_foldedForearm, s_foldedWrist), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ArmContact.Folding(false, Mirror(s_foldedUpper), Mirror(s_foldedForearm), Mirror(s_foldedWrist)), Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void AnArmHangingDown_OrReachingOut_IsNeitherFoldedNorOnTheHips()
        {
            Vector3 down = Vector3.down;
            Vector3 hanging = new Vector3(-0.5f, -2.3f, 0f);
            Assert.That(ArmContact.Folding(true, down, down, hanging), Is.Zero);
            Assert.That(ArmContact.OnHips(true, down, down, hanging), Is.Zero);

            Vector3 forward = new Vector3(0f, -0.3f, 1f);
            Vector3 reaching = new Vector3(-0.5f, -0.5f, 2f);
            Assert.That(ArmContact.Folding(true, forward, Vector3.forward, reaching), Is.Zero);
            Assert.That(ArmContact.OnHips(true, forward, Vector3.forward, reaching), Is.Zero);
        }

        [Test]
        public void AnElbowOutWithTheWristAtTheWaist_IsOnTheHips_NotFolded()
        {
            Assert.That(ArmContact.OnHips(true, s_hipsUpper, s_hipsForearm, s_hipsWrist), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ArmContact.OnHips(false, Mirror(s_hipsUpper), Mirror(s_hipsForearm), Mirror(s_hipsWrist)), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ArmContact.Folding(true, s_hipsUpper, s_hipsForearm, s_hipsWrist), Is.Zero);
        }

        [Test]
        public void AFoldedArm_IsNotOnTheHips()
        {
            Assert.That(ArmContact.OnHips(true, s_foldedUpper, s_foldedForearm, s_foldedWrist), Is.Zero);
        }

        [Test]
        public void AHandOnTheHips_PointsForwardAndDown_WithItsBackOutward()
        {
            Quaternion left = ArmContact.HipsPalm(true, Quaternion.identity);
            Vector3 fingers = left * Vector3.forward;
            Assert.That(fingers.z, Is.GreaterThan(0.5f));
            Assert.That(fingers.y, Is.LessThan(0f));
            Assert.That((left * Vector3.up).x, Is.LessThan(-0.99f));
            Assert.That((ArmContact.HipsPalm(false, Quaternion.identity) * Vector3.up).x, Is.GreaterThan(0.99f));
        }

        [Test]
        public void AFoldedHand_PointsAcrossToTheOtherSide_AroundTheArm()
        {
            Vector3 left = ArmContact.FoldedPalm(true, Quaternion.identity) * Vector3.forward;
            Vector3 right = ArmContact.FoldedPalm(false, Quaternion.identity) * Vector3.forward;
            Assert.That(left.x, Is.GreaterThan(0.7f));
            Assert.That(right.x, Is.LessThan(-0.7f));
            Assert.That(left.z, Is.LessThan(0f), "the fingers wrap back around the other arm");
        }

        [Test]
        public void AnUnseenHand_RestsWhereItsArmIs_AndASeenOneKeepsItsTracking()
        {
            var into = new BodyTarget();
            Quaternion tracked = Quaternion.Euler(10f, 20f, 30f);
            into[UpperBodyBone.LeftHand] = tracked;
            into[UpperBodyBone.RightHand] = tracked;
            var contacts = new ArmContacts(1f, 0f, 0f, 1f);

            ArmContact.ApplyHands(contacts, 0f, 1f, into);

            Vector3 fingers = into[UpperBodyBone.LeftHand] * PoseRetargeting.RestDirection(true);
            Vector3 expected = ArmContact.FoldedPalm(true, into.TorsoTop) * Vector3.forward;
            Assert.That(Vector3.Angle(fingers, expected), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(into[UpperBodyBone.RightHand], tracked), Is.LessThan(0.01f), "the right hand is seen");
        }

        [Test]
        public void AnUnseenHand_HoldsTheOtherArm_OrLiesFlatOnTheHips_AndASeenOneKeepsItsFingers()
        {
            var shown = new FingerPose();
            shown.CopyFrom(FingerPose.Relaxed);
            shown.SetBend(Finger.Index, 0, 70f);
            var into = new FingerPose();

            ArmContact.Fingers(new ArmContacts(1f, 1f, 0f, 0f), true, 0f, shown, into);
            Assert.That(into.Values, Is.EqualTo(ArmContact.Holding.Values).Within(1e-3f));

            ArmContact.Fingers(new ArmContacts(0f, 0f, 1f, 1f), false, 0f, shown, into);
            Assert.That(into.Values, Is.EqualTo(ArmContact.Flat.Values).Within(1e-3f));

            ArmContact.Fingers(new ArmContacts(1f, 1f, 0f, 0f), true, 1f, shown, into);
            Assert.That(into.Values, Is.EqualTo(shown.Values).Within(1e-3f));
        }

        [Test]
        public void AnUnseenHand_GoingFromAFoldToTheHips_BlendsItsFingers_WithoutSwitching()
        {
            var shown = new FingerPose();
            shown.CopyFrom(FingerPose.Relaxed);
            var below = new FingerPose();
            var above = new FingerPose();

            // Just either side of folded and on the hips being equal.
            ArmContact.Fingers(new ArmContacts(0.501f, 0.501f, 0.499f, 0.499f), true, 0f, shown, below);
            ArmContact.Fingers(new ArmContacts(0.499f, 0.499f, 0.501f, 0.501f), true, 0f, shown, above);

            for (int i = 0; i < below.Values.Length; i++)
            {
                Assert.That(above.Values[i], Is.EqualTo(below.Values[i]).Within(0.2f), $"Angle {i}.");
            }
        }

        private static Vector3 Mirror(Vector3 value)
        {
            return new Vector3(-value.x, value.y, value.z);
        }
    }
}
