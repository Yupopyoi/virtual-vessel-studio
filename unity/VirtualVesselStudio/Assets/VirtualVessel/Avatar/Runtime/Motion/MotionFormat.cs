using System;
using System.Collections.Generic;
using System.Threading;

namespace VirtualVessel.Avatar
{
    /// <summary>A file that is not a motion that can be read, with why, for the log.</summary>
    public sealed class MotionFormatException : Exception
    {
        public MotionFormatException(string message)
            : base(message)
        {
        }
    }

    /// <summary>One motion file found in what the user chose: its name and its bytes.</summary>
    public sealed class MotionFile
    {
        public MotionFile(string name, byte[] bytes)
        {
            Name = name;
            Bytes = bytes;
        }

        /// <summary>The file's name, without folders.</summary>
        public string Name { get; }

        public byte[] Bytes { get; }
    }

    /// <summary>What a file the user chose holds: motion files, and the names of files that look like their terms.</summary>
    public sealed class MotionSource
    {
        public MotionSource(IReadOnlyList<MotionFile> motions, IReadOnlyList<string> termsFiles)
        {
            Motions = motions ?? Array.Empty<MotionFile>();
            TermsFiles = termsFiles ?? Array.Empty<string>();
        }

        public IReadOnlyList<MotionFile> Motions { get; }

        public IReadOnlyList<string> TermsFiles { get; }
    }

    /// <summary>
    /// A motion file format (avatar detailed design 7.12): MMD's VMD first. The reading library stays behind it,
    /// so the rest of Avatar sees only <see cref="HumanMotion"/> (CLAUDE.md 3.5).
    /// </summary>
    public interface IMotionFormat
    {
        /// <summary>The extensions offered in a file dialog, with their dots: the motion files and archives of them.</summary>
        IReadOnlyList<string> FileExtensions { get; }

        /// <summary>
        /// The motion files in <paramref name="path"/>: the file itself, or those in an archive. Any thread. Throws
        /// <see cref="MotionFormatException"/> for a file it does not take, and IO exceptions when it cannot be read.
        /// </summary>
        MotionSource Open(string path, CancellationToken cancellationToken);

        /// <summary>Null when <paramref name="bytes"/> look like a motion that can be read, or why not. Any thread.</summary>
        string Check(byte[] bytes);

        /// <summary>
        /// Parses <paramref name="bytes"/> on the main thread, as the reading library may make Unity objects, and
        /// returns the work that turns it into poses, which runs on any thread. Throws
        /// <see cref="MotionFormatException"/> for bytes it cannot read.
        /// </summary>
        Func<HumanMotion> Parse(byte[] bytes);
    }
}
