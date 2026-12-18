using System;
using System.Collections;
using System.Collections.Generic;

namespace VirtualVessel.Voice
{
    /// <summary>The sound the voice conversion works on.</summary>
    public static class VoiceAudio
    {
        /// <summary>Samples per second of the mono audio that goes in and comes out of a converter.</summary>
        public const int SampleRate = 48000;

        /// <summary>Samples in one 10 ms frame, the unit of a converter's pitch.</summary>
        public const int SamplesPerFrame = SampleRate / 100;
    }

    /// <summary>
    /// One voice's conversion engine (system design 9.6): mono blocks at <see cref="VoiceAudio.SampleRate"/> in, the
    /// same blocks in the voice out. The work of a block runs while frames go on (<see cref="Start"/>, then
    /// <see cref="Advance"/> each frame), so the main thread never waits for it. RVC is the one engine now
    /// (<c>Rvc.RvcStream</c>); the conversion's callers see only this contract, so another engine adds an
    /// implementation and a loader without changing them. All members are used on the main thread.
    /// </summary>
    public interface IVoiceConverter : IDisposable
    {
        /// <summary>Samples in one block, in and out.</summary>
        int BlockSamples { get; }

        /// <summary>How much later a sample comes out than it went in, apart from the block itself and the work.</summary>
        int AlgorithmDelaySamples { get; }

        /// <summary>Semitones applied to the voice's pitch, from the next block.</summary>
        float Semitones { get; set; }

        /// <summary>True while a block is on its way.</summary>
        bool IsBusy { get; }

        /// <summary>True when the next block can start.</summary>
        bool CanStart { get; }

        /// <summary>Main-thread milliseconds spent on the last finished block, without the waits.</summary>
        double IssueMs { get; }

        /// <summary>The parts of a block's work <see cref="CopyTimings"/> reports, such as "Features"; fixed for the converter's life.</summary>
        IReadOnlyList<string> TimingParts { get; }

        /// <summary>Takes a block of <see cref="BlockSamples"/> samples and starts its work; then call <see cref="Advance"/> each frame.</summary>
        void Start(ReadOnlySpan<float> input);

        /// <summary>
        /// Moves the block on; true when it is done and its audio is in <paramref name="output"/>. With
        /// <paramref name="wait"/>, it blocks the thread until the work can go on, for warming up and benchmarks.
        /// </summary>
        bool Advance(Span<float> output, bool wait);

        /// <summary>
        /// Prepares the engine a step at a time, for a converter warming up beside one converting: the caller steps it
        /// within a time budget each frame and starts blocks only once it ends.
        /// </summary>
        IEnumerator Prime();

        /// <summary>
        /// The input's pitch in Hz for the last finished block, one value per 10 ms frame (<see cref="VoiceAudio.SamplesPerFrame"/>),
        /// 0 where unvoiced, into the caller's buffer of <see cref="BlockSamples"/> / <see cref="VoiceAudio.SamplesPerFrame"/> values.
        /// </summary>
        void CopySettledPitch(Span<float> target);

        /// <summary>The last finished block's milliseconds per part, in the order of <see cref="TimingParts"/>, into the caller's buffer.</summary>
        void CopyTimings(Span<double> milliseconds);

        /// <summary>Forgets a block on its way, such as when the conversion turns off.</summary>
        void Abandon();
    }

    /// <summary>Uses of a converter that every engine shares.</summary>
    public static class VoiceConverters
    {
        /// <summary>Converts one block and waits for it, stalling the thread: for warming up, where nobody waits for the audio.</summary>
        public static void ConvertNow(IVoiceConverter converter, ReadOnlySpan<float> input, Span<float> output)
        {
            if (converter == null)
            {
                throw new ArgumentNullException(nameof(converter));
            }

            converter.Start(input);
            while (!converter.Advance(output, true))
            {
            }
        }
    }
}
