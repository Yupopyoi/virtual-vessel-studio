namespace VirtualVessel.Stage
{
    /// <summary>transition.json in a registration's folder (Stage detailed design 7.8).</summary>
    public sealed class TransitionSettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "transition.json";

        /// <summary>ISO 8601 in UTC.</summary>
        public string AddedAtUtc { get; set; }

        /// <summary><c>picture</c> or <c>video</c>.</summary>
        public string Kind { get; set; }

        public string Name { get; set; }

        /// <summary>The copy, beside this file.</summary>
        public string File { get; set; }

        public double? Seconds { get; set; }

        public double? SwapAt { get; set; }

        public float? GainDb { get; set; }

        public bool HasSound { get; set; }
    }
}
