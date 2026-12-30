using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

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

        public StreamPartsSettings Clone()
        {
            return new StreamPartsSettings { Parts = (Parts ?? new List<StreamPartSettings>()).Where(part => part != null).Select(part => part.Clone()).ToList() };
        }
    }

    /// <summary>One part in the file. What this version does not know stays in <see cref="Unknown"/> and is written back.</summary>
    public sealed class StreamPartSettings
    {
        public string Id { get; set; }

        public string Kind { get; set; }

        public string Name { get; set; }

        public string DesignId { get; set; }

        public string Text { get; set; }

        public string Weekday { get; set; }

        [JsonExtensionData]
        public IDictionary<string, JToken> Unknown { get; set; }

        public StreamPartSettings Clone()
        {
            var copy = (StreamPartSettings)MemberwiseClone();
            copy.Unknown = Unknown?.ToDictionary(pair => pair.Key, pair => pair.Value?.DeepClone());
            return copy;
        }
    }
}
