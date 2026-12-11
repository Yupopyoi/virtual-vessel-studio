using System.Linq;
using NUnit.Framework;
using VirtualVessel.UI.Screens;
using VirtualVessel.Voice;
using VirtualVessel.Voice.Models;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The voice conversion card's texts and choices (Voice detailed design 8.4).</summary>
    public sealed class VoiceConversionCardTests
    {
        [Test]
        public void FormatFile_ShowsThePlace_OrNothing()
        {
            Assert.That(VoiceConversionCard.FormatFile("a.wav", 3f, 60f), Is.EqualTo("a.wav  3 / 60 s"));
            Assert.That(VoiceConversionCard.FormatFile(null, 0f, 0f), Is.Empty);
        }

        [TestCase(VoiceConversionState.PlayingFile, VoiceConversionStrings.StatePlayingFile)]
        [TestCase(VoiceConversionState.NoMicrophone, VoiceConversionStrings.StateNoMicrophone)]
        [TestCase(VoiceConversionState.Off, VoiceConversionStrings.StateOff)]
        [TestCase(VoiceConversionState.Running, VoiceConversionStrings.StateRunning)]
        [TestCase(VoiceConversionState.Failed, VoiceConversionStrings.StateFailed)]
        public void Card_NamesEachState(VoiceConversionState state, string key)
        {
            Assert.That(VoiceConversionCard.StateKey(state), Is.EqualTo(key));
        }

        [Test]
        public void TheCard_ShowsBothPitchesAndTheShift()
        {
            Assert.That(VoiceConversionCard.FormatPitch(190f, 285f, 7f), Is.EqualTo("190 Hz -> 285 Hz  (+7)"));
            Assert.That(VoiceConversionCard.FormatPitch(0f, 0f, 0f), Is.EqualTo("? Hz -> ? Hz  (0)"));
        }

        [Test]
        public void TheCardsChoices_NameThePrototype_AndMarkAVoiceThatCannotRun()
        {
            var choices = VoiceConversionCard.Choices(new[]
            {
                new VoiceConversionVoice(VoiceModelLibrary.PrototypeId, null, 0, true),
                new VoiceConversionVoice("voice-a", "Fuwari", 300, true),
                new VoiceConversionVoice("voice-b", "Old", 0, false),
            });

            Assert.That(choices.Select(c => c.Id), Is.EqualTo(new[] { "", "voice-a", "voice-b" }));
            Assert.That(choices[0].TextKey, Is.EqualTo(VoiceConversionStrings.Prototype));
            Assert.That(choices[1].Text, Is.EqualTo("Fuwari"));
            Assert.That(choices[2].TextKey, Is.EqualTo(VoiceConversionStrings.Unusable));
        }
    }
}
