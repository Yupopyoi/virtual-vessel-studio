using System;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// A part as the user made it, to put on the stream in any project (stream parts detailed design 3.6). Immutable.
    /// </summary>
    public sealed class SavedPart
    {
        public SavedPart(string id, StreamPart part, FrameLayout? layout, DateTimeOffset addedAt)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Part = part ?? throw new ArgumentNullException(nameof(part));
            Layout = layout;
            AddedAt = addedAt;
        }

        /// <summary><c>saved-</c> and a GUID; also its folder's name.</summary>
        public string Id { get; }

        public string Name => Part.Name;

        /// <summary>How it looks. A picture's file name is that of the registration's own copy.</summary>
        public StreamPart Part { get; }

        /// <summary>Where it was last on the stream; null when that cannot be used, which places it like a new part.</summary>
        public FrameLayout? Layout { get; }

        public DateTimeOffset AddedAt { get; }
    }

    /// <summary>saved-part.json in a registration's folder.</summary>
    public sealed class SavedPartSettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "saved-part.json";

        /// <summary>ISO 8601 in UTC.</summary>
        public string AddedAtUtc { get; set; }

        public StreamPartSettings Part { get; set; }

        public ScreenSettings Layout { get; set; }
    }
}
