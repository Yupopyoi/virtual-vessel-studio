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
    /// One motion file format (avatar detailed design 7.12): MMD's VMD and VRM animations. The reading library
    /// stays behind it, so the rest of Avatar sees only <see cref="HumanMotion"/> (CLAUDE.md 3.5).
    /// <see cref="MotionFiles"/> finds the files of every format, alone or in an archive.
    /// </summary>
    public interface IMotionFormat
    {
        /// <summary>The extensions of this format's files, with their dots; the first is the one they are kept with.</summary>
        IReadOnlyList<string> FileExtensions { get; }

        /// <summary>The largest file read, bytes.</summary>
        long MaxBytes { get; }

        /// <summary>Null when <paramref name="bytes"/> look like a motion of this format that can be read, or why not. Any thread.</summary>
        string Check(byte[] bytes);

        /// <summary>
        /// Parses <paramref name="bytes"/> on the main thread, as the reading library may make Unity objects, and
        /// returns the work that turns it into poses, which runs on any thread. Throws
        /// <see cref="MotionFormatException"/> for bytes it cannot read.
        /// </summary>
        Func<HumanMotion> Parse(byte[] bytes);
    }

    /// <summary>
    /// A kind of package whose motions are converted when it is opened (avatar detailed design 7.12): such as a
    /// unitypackage, whose humanoid FBX takes become VRM animations. What it returns is kept and read like any
    /// motion file of a <see cref="IMotionFormat"/>; the package itself is not kept.
    /// </summary>
    public interface IMotionPackage
    {
        /// <summary>The extensions of such packages, with their dots.</summary>
        IReadOnlyList<string> FileExtensions { get; }

        /// <summary>
        /// The motions converted from the package at <paramref name="path"/>, with the names of the files in it
        /// that look like terms of use. Any thread. Throws <see cref="MotionFormatException"/> for a package it
        /// does not take, and IO exceptions when it cannot be read.
        /// </summary>
        MotionSource Open(string path, CancellationToken cancellationToken);
    }
}
