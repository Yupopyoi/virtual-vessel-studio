using System;
using System.Collections.Generic;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>MMD's motions (VMD) for the motion library (avatar detailed design 7.12).</summary>
    public sealed class VmdMotionFormat : IMotionFormat
    {
        /// <summary>The extension the library keeps motion files with.</summary>
        public const string MotionExtension = ".vmd";

        private static readonly string[] s_extensions = { MotionExtension };

        public IReadOnlyList<string> FileExtensions => s_extensions;

        public long MaxBytes => VmdMotionReader.MaxBytes;

        /// <summary>A zip entry's name read as Latin-1, decoded as MMD's packages name their files (Shift_JIS or UTF-8). Pure.</summary>
        public static string DecodeZipName(string latin1)
        {
            return MmdPackage.DecodeName(latin1);
        }

        /// <summary>The names of the files that look like terms of use among a zip's paths, as in MMD's packages. Pure.</summary>
        public static IReadOnlyList<string> TermsFiles(IReadOnlyList<string> paths)
        {
            return MmdPackage.Describe(paths).TermsFiles;
        }

        public string Check(byte[] bytes)
        {
            return VmdMotionReader.Check(bytes);
        }

        public Func<HumanMotion> Parse(byte[] bytes)
        {
            return VmdMotionReader.Parse(bytes);
        }
    }
}
