using System;
using System.Collections.Generic;

namespace VirtualVessel.Avatar.Vrm
{
    /// <summary>VRM animations (VRMA) for the motion library (avatar detailed design 7.12).</summary>
    public sealed class VrmaMotionFormat : IMotionFormat
    {
        public const string MotionExtension = ".vrma";

        private static readonly string[] s_extensions = { MotionExtension };

        public IReadOnlyList<string> FileExtensions => s_extensions;

        public long MaxBytes => VrmaMotionReader.MaxBytes;

        public string Check(byte[] bytes)
        {
            return VrmaMotionReader.Check(bytes);
        }

        public Func<HumanMotion> Parse(byte[] bytes)
        {
            return VrmaMotionReader.Parse(bytes);
        }
    }
}
