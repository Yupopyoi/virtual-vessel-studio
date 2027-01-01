using System;
using System.Globalization;

namespace VirtualVessel.Application.Updates
{
    /// <summary>A release's number, MAJOR.MINOR.PATCH (development workflow 22).</summary>
    public readonly struct ReleaseVersion : IComparable<ReleaseVersion>, IEquatable<ReleaseVersion>
    {
        public ReleaseVersion(int major, int minor, int patch)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
        }

        public int Major { get; }

        public int Minor { get; }

        public int Patch { get; }

        /// <summary>Reads "1.2.3" or a tag, "v1.2.3"; false for anything else, such as Voice Lab's "voice-components-v0.1". Pure.</summary>
        public static bool TryParse(string text, out ReleaseVersion version)
        {
            version = default;
            string[] parts = (text ?? string.Empty).Split('.');
            if (parts.Length != 3)
            {
                return false;
            }

            string major = parts[0].StartsWith("v", StringComparison.Ordinal) ? parts[0].Substring(1) : parts[0];
            if (!TryNumber(major, out int first) || !TryNumber(parts[1], out int second) || !TryNumber(parts[2], out int third))
            {
                return false;
            }

            version = new ReleaseVersion(first, second, third);
            return true;
        }

        public int CompareTo(ReleaseVersion other)
        {
            return (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        }

        public bool Equals(ReleaseVersion other)
        {
            return CompareTo(other) == 0;
        }

        public override bool Equals(object obj)
        {
            return obj is ReleaseVersion other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Major, Minor, Patch).GetHashCode();
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", Major, Minor, Patch);
        }

        private static bool TryNumber(string text, out int number)
        {
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
        }
    }
}
