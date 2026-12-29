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
        public void TheMissingSteps_AreTheNeededOnesNotReady_InOrder()
        {
            var steps = new List<(bool Required, bool Ready)> { (true, true), (true, false), (false, false), (true, false), (false, true) };
            Assert.That(QuickReadyCard.MissingSteps(steps), Is.EqualTo(new[] { 1, 3 }));
            Assert.That(QuickReadyCard.MissingSteps(new List<(bool, bool)> { (true, true), (false, false) }), Is.Empty, "An optional step never holds streaming back.");
        }

        [Test]
        public void TheMessage_NamesTheStepsNotReady_OrSaysAllIsReady()
        {
            Func<string, (string Name, object Value)[], string> text = (key, args) => args.Length == 0 ? key : key + "(" + args[0].Value + ")";
            Assert.That(QuickReadyCard.MessageOf(new List<(string, string)>(), text), Is.EqualTo(QuickSettingsStrings.ReadyText));
            Assert.That(
                QuickReadyCard.MessageOf(new List<(string, string)> { ("STEP 1", "a"), ("STEP 5", "b") }, text),
                Is.EqualTo(QuickSettingsStrings.Missing + "(STEP 1 a" + QuickSettingsStrings.Separator + "STEP 5 b)"));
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
