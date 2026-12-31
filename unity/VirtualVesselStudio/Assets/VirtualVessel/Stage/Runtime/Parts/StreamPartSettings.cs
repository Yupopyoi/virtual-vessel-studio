using System.Collections.Generic;
using System.Linq;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Stage
{
    /// <summary>The parts as written in stream-parts.json (stream parts detailed design 4).</summary>
    public sealed class StreamPartsSettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "stream-parts.json";

        /// <summary>
        /// A list, not a dictionary by id: the store writes back fields it finds missing, which would bring a removed
        /// part back.
        /// </summary>
        public List<StreamPartSettings> Parts { get; set; } = new List<StreamPartSettings>();

        /// <summary>The scene <see cref="Parts"/> are of; null for the first one (Stage detailed design 7.7).</summary>
        public string Scene { get; set; }

        /// <summary>The parts of the scenes that are not shown.</summary>
        public List<ScenePartsSettings> Scenes { get; set; }

        public StreamPartsSettings Clone()
        {
            return new StreamPartsSettings
            {
                Parts = CloneParts(Parts),
                Scene = Scene,
                Scenes = Scenes?.Where(scene => scene != null).Select(scene => scene.Clone()).ToList(),
            };
        }

        internal static List<StreamPartSettings> CloneParts(List<StreamPartSettings> parts)
        {
            return (parts ?? new List<StreamPartSettings>()).Where(part => part != null).Select(part => part.Clone()).ToList();
        }
    }

    /// <summary>The parts of one scene in the file.</summary>
    public sealed class ScenePartsSettings : ExtensibleSettings
    {
        /// <summary>The scene's id in stage-settings.json.</summary>
        public string Id { get; set; }

        public List<StreamPartSettings> Parts { get; set; }

        public ScenePartsSettings Clone()
        {
            var copy = (ScenePartsSettings)CloneFields();
            copy.Parts = StreamPartsSettings.CloneParts(Parts);
            return copy;
        }
    }

    /// <summary>One part in the file. What this version does not know stays in it and is written back.</summary>
    public sealed class StreamPartSettings : ExtensibleSettings
    {
        public string Id { get; set; }

        public string Kind { get; set; }

        public string Name { get; set; }

        public string DesignId { get; set; }

        public string Text { get; set; }

        public string Weekday { get; set; }

        /// <summary><c>pc</c>, <c>jst</c>, or <c>utc</c>; null as <c>pc</c>.</summary>
        public string TimeZone { get; set; }

        /// <summary><c>lines</c> or <c>flow</c>; null as <c>lines</c>.</summary>
        public string TextMode { get; set; }

        /// <summary>In the design's pixels a second; null for the usual speed.</summary>
        public int? FlowSpeed { get; set; }

        /// <summary>The user's colors as <c>#RRGGBB</c>; null for the design's.</summary>
        public string BackgroundColor { get; set; }

        /// <summary>In percent; null for the design's.</summary>
        public int? BackgroundOpacity { get; set; }

        public string TextColor { get; set; }

        public string AccentColor { get; set; }

        /// <summary>A picture's copy, by its file name in <see cref="StreamPartRules.PictureFolder"/>.</summary>
        public string Picture { get; set; }

        /// <summary>The registration it is of. The other fields are kept in case that is gone.</summary>
        public string Saved { get; set; }

        public StreamPartSettings Clone()
        {
            return (StreamPartSettings)CloneFields();
        }
    }
}
