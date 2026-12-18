using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;

namespace VirtualVessel.Voice.Tests
{
    /// <summary>The conversion engine's contract (system design 9.6, Voice detailed design 5).</summary>
    public sealed class VoiceConverterTests
    {
        [Test]
        public void ConvertNow_StartsOnce_AndAdvancesUntilTheBlockIsDone()
        {
            var converter = new FakeConverter(blockSamples: 4, advancesNeeded: 3);
            float[] input = { 1f, 2f, 3f, 4f };
            var output = new float[4];

            VoiceConverters.ConvertNow(converter, input, output);

            Assert.That(converter.Starts, Is.EqualTo(1));
            Assert.That(converter.Advances, Is.EqualTo(3));
            Assert.That(converter.AllWaited, Is.True, "Warming up may stall the thread.");
            Assert.That(output, Is.EqualTo(new[] { 2f, 4f, 6f, 8f }));
        }

        [Test]
        public void AFrameOfPitch_IsTenMilliseconds()
        {
            Assert.That(VoiceAudio.SamplesPerFrame * 100, Is.EqualTo(VoiceAudio.SampleRate));
        }

        private sealed class FakeConverter : IVoiceConverter
        {
            private readonly int _advancesNeeded;
            private float[] _block;
            private int _left;

            public FakeConverter(int blockSamples, int advancesNeeded)
            {
                BlockSamples = blockSamples;
                _advancesNeeded = advancesNeeded;
            }

            public int Starts { get; private set; }

            public int Advances { get; private set; }

            public bool AllWaited { get; private set; } = true;

            public int BlockSamples { get; }

            public int AlgorithmDelaySamples => 0;

            public float Semitones { get; set; }

            public bool IsBusy => _left > 0;

            public bool CanStart => _left == 0;

            public double IssueMs => 0;

            public IReadOnlyList<string> TimingParts => Array.Empty<string>();

            public void Start(ReadOnlySpan<float> input)
            {
                Starts++;
                _block = input.ToArray();
                _left = _advancesNeeded;
            }

            public bool Advance(Span<float> output, bool wait)
            {
                Advances++;
                AllWaited &= wait;
                if (--_left > 0)
                {
                    return false;
                }

                for (int i = 0; i < _block.Length; i++)
                {
                    output[i] = _block[i] * 2f;
                }

                return true;
            }

            public IEnumerator Prime()
            {
                yield break;
            }

            public void CopySettledPitch(Span<float> target)
            {
            }

            public void CopyTimings(Span<double> milliseconds)
            {
            }

            public void Abandon()
            {
                _left = 0;
            }

            public void Dispose()
            {
            }
        }
    }
}
