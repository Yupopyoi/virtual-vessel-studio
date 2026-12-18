using NUnit.Framework;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Telling folded arms and hands on the hips, and how the hands rest there (avatar detailed design 7.10).</summary>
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
        public void AnUnseenFoldedHand_HoldsTheOtherArm_AndASeenOneKeepsItsTracking()
        {
            Quaternion tracked = Quaternion.Euler(10f, 20f, 30f);
            var contacts = new ArmContacts(1f, 1f, 0f, 0f);

            (Quaternion unseen, float unseenPresence) = ArmContact.RestingPalm(contacts, true, tracked, 0f, Quaternion.identity);
            Assert.That(Quaternion.Angle(unseen, ArmContact.FoldedPalm(true, Quaternion.identity)), Is.LessThan(0.01f));
            Assert.That(unseenPresence, Is.EqualTo(1f), "the forearm twists for the resting palm");

            (Quaternion seen, float seenPresence) = ArmContact.RestingPalm(contacts, true, tracked, 1f, Quaternion.identity);
            Assert.That(Quaternion.Angle(seen, tracked), Is.LessThan(0.01f));
            Assert.That(seenPresence, Is.EqualTo(1f));

            (Quaternion free, float freePresence) = ArmContact.RestingPalm(default, true, tracked, 0.3f, Quaternion.identity);
            Assert.That(Quaternion.Angle(free, tracked), Is.LessThan(0.01f), "an arm resting nowhere keeps its hand");
            Assert.That(freePresence, Is.EqualTo(0.3f));
        }

        [Test]
        public void AHandOnTheHips_LiesWithItsPalmOnThem_SeenOrNot()
        {
            var contacts = new ArmContacts(0f, 0f, 1f, 1f);

            // Seen with the palm read facing out and the fingers back: the palm turns to the body, the fingers stay back.
            Quaternion outward = Quaternion.LookRotation(new Vector3(0f, -0.3f, -1f), Vector3.right);
            (Quaternion seen, float presence) = ArmContact.RestingPalm(contacts, true, outward, 1f, Quaternion.identity);
            Assert.That((seen * Vector3.up).x, Is.LessThan(-0.99f), "the back of the left hand outward, the palm on the hip");
            Assert.That((seen * Vector3.forward).z, Is.LessThan(-0.9f), "the fingers as tracked");
            Assert.That(presence, Is.EqualTo(1f));

            // Seen with the fingers up, which do not rest on the hip: forward, not up.
            Quaternion up = Quaternion.LookRotation(new Vector3(0f, 1f, 0.5f), Vector3.right);
            Vector3 level = ArmContact.OnHipsPalm(false, up, Quaternion.identity) * Vector3.forward;
            Assert.That(level.y, Is.InRange(-0.1f, 0f));
            Assert.That(level.z, Is.GreaterThan(0.99f));

            // Seen with the fingers into the body, which says nothing of where they point there: forward and down.
            Quaternion into = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Assert.That(Quaternion.Angle(ArmContact.OnHipsPalm(true, into, Quaternion.identity), ArmContact.HipsPalm(true, Quaternion.identity)), Is.LessThan(0.01f));

            (Quaternion unseen, _) = ArmContact.RestingPalm(contacts, false, outward, 0f, Quaternion.identity);
            Assert.That(Quaternion.Angle(unseen, ArmContact.HipsPalm(false, Quaternion.identity)), Is.LessThan(0.01f));
        }

        [Test]
        public void AnUnseenHand_GoingFromAFoldToTheHips_TurnsWithoutSwitching()
        {
            Quaternion shown = Quaternion.Euler(10f, 20f, 30f);
            (Quaternion below, _) = ArmContact.RestingPalm(new ArmContacts(0.501f, 0.501f, 0.499f, 0.499f), true, shown, 0f, Quaternion.identity);
            (Quaternion above, _) = ArmContact.RestingPalm(new ArmContacts(0.499f, 0.499f, 0.501f, 0.501f), true, shown, 0f, Quaternion.identity);
            Assert.That(Quaternion.Angle(below, above), Is.LessThan(1f));
        }

        [Test]
        public void ThePalmsOnTheBody_TurnWithTheTorso()
        {
            Quaternion torso = Quaternion.Euler(0f, 30f, 10f);
            Quaternion tracked = torso * Quaternion.LookRotation(new Vector3(0f, -0.5f, 1f), Vector3.right);
            Quaternion expected = torso * ArmContact.OnHipsPalm(true, Quaternion.LookRotation(new Vector3(0f, -0.5f, 1f), Vector3.right), Quaternion.identity);
            Assert.That(Quaternion.Angle(ArmContact.OnHipsPalm(true, tracked, torso), expected), Is.LessThan(0.01f));
        }

        [Test]
        public void AHand_HoldsTheOtherArmUnseen_OrLiesFlatOnTheHips_AndASeenFoldedOneKeepsItsFingers()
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

            ArmContact.Fingers(new ArmContacts(0f, 0f, 1f, 1f), true, 1f, shown, into);
            Assert.That(into.Values, Is.EqualTo(ArmContact.Flat.Values).Within(1e-3f), "a seen hand on the hips lies flat too");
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
