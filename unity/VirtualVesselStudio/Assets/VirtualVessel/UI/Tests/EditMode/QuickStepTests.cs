using System;
using System.Collections.Generic;
using NUnit.Framework;
using VirtualVessel.Avatar;
using VirtualVessel.Streaming;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The rules of the quick settings' steps (docs/&lt;lang&gt;/ui/screens/setup.md 16).</summary>
    public sealed class QuickStepTests
    {
        [Test]
        public void AStep_IsReady_OnlyWhenItsStateIsSuccess()
        {
            Assert.That(QuickStep.IsReady(StatusKind.Success), Is.True);
            Assert.That(QuickStep.IsReady(StatusKind.Warning), Is.False);
            Assert.That(QuickStep.IsReady(StatusKind.Idle), Is.False);
            Assert.That(QuickStep.IsReady(StatusKind.Live), Is.False);
            Assert.That(QuickStep.IsReady(null), Is.False, "A step without a state.");
        }

        [Test]
        public void EveryStepStreamingGoesOnWithout_SaysOptional()
        {
            Assert.That(QuickStep.ShowsOptional(QuickStepNeed.Required), Is.False);
            Assert.That(QuickStep.ShowsOptional(QuickStepNeed.Recommended), Is.True, "The microphone too (user's request, 2026-12-29).");
            Assert.That(QuickStep.ShowsOptional(QuickStepNeed.Optional), Is.True);
        }

        [Test]
        public void TheKeyButton_ChangesTheKey_OnceOneIsRegistered()
        {
            Assert.That(StreamingCard.KeyButtonOf(false), Is.EqualTo(StreamingCardStrings.KeyRegister));
            Assert.That(StreamingCard.KeyButtonOf(true), Is.EqualTo(StreamingCardStrings.KeyChange));
            Assert.That(StreamingCard.KeyDialogOf(true).Title, Is.EqualTo(StreamingCardStrings.KeyChangeTitle));
            Assert.That(StreamingCard.KeyDialogOf(false).Confirm, Is.EqualTo(StreamingCardStrings.KeyDialogConfirm));
        }

        [Test]
        public void TheStepsNotReady_AreThoseOfTheNeedAsked_InOrder()
        {
            var steps = new List<(QuickStepNeed Need, bool Ready)>
            {
                (QuickStepNeed.Required, true),
                (QuickStepNeed.Required, false),
                (QuickStepNeed.Optional, false),
                (QuickStepNeed.Recommended, false),
                (QuickStepNeed.Required, false),
                (QuickStepNeed.Recommended, true),
            };
            Assert.That(QuickReadyCard.NotReady(steps, QuickStepNeed.Required), Is.EqualTo(new[] { 1, 4 }));
            Assert.That(QuickReadyCard.NotReady(steps, QuickStepNeed.Recommended), Is.EqualTo(new[] { 3 }));
            Assert.That(QuickReadyCard.NotReady(new List<(QuickStepNeed, bool)> { (QuickStepNeed.Required, true) }, QuickStepNeed.Required), Is.Empty);
        }

        [Test]
        public void TheMessage_NamesTheStepsNotReady_OrSaysAllIsReady()
        {
            Func<string, (string Name, object Value)[], string> text = (key, args) => args.Length == 0 ? key : key + "(" + args[0].Value + ")";
            var none = new List<(string, string)>();
            var recommended = new List<(string, string)> { ("STEP 4", "m") };
            Assert.That(QuickReadyCard.MessageOf(none, none, text), Is.EqualTo(QuickSettingsStrings.ReadyText));
            Assert.That(
                QuickReadyCard.MessageOf(new List<(string, string)> { ("STEP 1", "a"), ("STEP 5", "b") }, recommended, text),
                Is.EqualTo(QuickSettingsStrings.Missing + "(STEP 1 a" + QuickSettingsStrings.Separator + "STEP 5 b)"),
                "Only the required steps while one is not ready.");
            Assert.That(QuickReadyCard.MessageOf(none, recommended, text), Is.EqualTo(QuickSettingsStrings.ReadyWithout + "(STEP 4 m)"), "Ready, naming what it goes on without.");
        }

        [Test]
        public void TheMotionStep_IsSuccessForTheAutomaticMotion_AndOtherwiseTellsTheTracking()
        {
            Assert.That(QuickMotionCard.Describe(AvatarMotion.Auto, TrackingState.Stopped, TrackingProblem.None), Is.EqualTo((StatusKind.Success, QuickSettingsStrings.MotionAuto, (string)null)));
            Assert.That(QuickMotionCard.Describe(AvatarMotion.Tracking, TrackingState.Running, TrackingProblem.None), Is.EqualTo(TrackingCard.Describe(TrackingState.Running, TrackingProblem.None)));
            Assert.That(QuickMotionCard.Describe(null, TrackingState.Running, TrackingProblem.NoPerson).Kind, Is.EqualTo(StatusKind.Warning), "Without avatars, tracking moves it.");
            Assert.That(QuickMotionCard.Describe(AvatarMotion.Tracking, null, TrackingProblem.None).Kind, Is.EqualTo(StatusKind.Idle), "Tracking chosen, but none to run it.");
        }

        [Test]
        public void TheHands_ArePutInAndTakenOut_KeepingTheOtherParts()
        {
            Assert.That(QuickMotionCard.WithHands(TrackingRegions.All, false), Is.EqualTo(TrackingRegions.All & ~TrackingRegions.Hands));
            Assert.That(QuickMotionCard.WithHands(TrackingRegions.Face, true), Is.EqualTo(TrackingRegions.Face | TrackingRegions.Hands));
        }

        [Test]
        public void TheStreamingStep_NeedsTheKey_AndForAnotherServerItsUrl()
        {
            Assert.That(QuickStreamingCard.Describe(Options(StreamDestinationKind.YouTube, null, key: false)), Is.EqualTo((StatusKind.Warning, QuickSettingsStrings.StreamingNoKey)));
            Assert.That(QuickStreamingCard.Describe(Options(StreamDestinationKind.YouTube, null, key: true)), Is.EqualTo((StatusKind.Success, QuickSettingsStrings.StreamingSet)), "YouTube's URL is already set.");
            Assert.That(QuickStreamingCard.Describe(Options(StreamDestinationKind.CustomRtmp, "https://example.com/live", key: true)), Is.EqualTo((StatusKind.Warning, QuickSettingsStrings.StreamingNoUrl)));
            Assert.That(QuickStreamingCard.Describe(Options(StreamDestinationKind.CustomRtmp, "rtmps://example.com/live", key: true)), Is.EqualTo((StatusKind.Success, QuickSettingsStrings.StreamingSet)));
        }

        private static StreamingOptions Options(StreamDestinationKind destination, string url, bool key)
        {
            return new StreamingOptions(destination, url, key, StreamingCodec.H264, av1Available: false, videoBitrate: 6_000_000);
        }
    }
}
