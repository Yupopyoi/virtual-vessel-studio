using System;

namespace VirtualVessel.Stage
{
    /// <summary>What a stream part shows (stream parts detailed design 3.1).</summary>
    public enum StreamPartKind
    {
        /// <summary>The time and date, in the PC's time zone or another (<see cref="PartClockZone"/>).</summary>
        Clock,

        /// <summary>How long the stream has been live.</summary>
        Elapsed,

        /// <summary>Text the user writes.</summary>
        Telop,

        /// <summary>A picture file of the user's.</summary>
        Picture,
    }

    /// <summary>The language a clock writes the day of the week in; the stream's viewers need not read the app's language.</summary>
    public enum PartWeekday
    {
        Japanese,
        English,
    }

    /// <summary>Whose time a clock shows; the stream's viewers may be elsewhere than the PC.</summary>
    public enum PartClockZone
    {
        /// <summary>The time zone the PC is set to.</summary>
        Pc,

        Japan,

        Utc,
    }

    /// <summary>How a telop shows a text longer than its box.</summary>
    public enum PartTextMode
    {
        /// <summary>All of it at once, on as many lines as it takes, smaller when needed.</summary>
        Lines,

        /// <summary>On one line that keeps its size and moves from right to left, again and again.</summary>
        Flow,
    }

    /// <summary>One part laid over the stream video. Immutable; where it is on the stream is its frame's.</summary>
    public sealed class StreamPart : IEquatable<StreamPart>
    {
        public StreamPart(string id, StreamPartKind kind, string designId = null, string name = null, string text = null, PartWeekday weekday = PartWeekday.Japanese)
        {
            Id = id;
            Kind = kind;
            DesignId = designId;
            Name = name ?? string.Empty;
            Text = text ?? string.Empty;
            Weekday = weekday;
        }

        /// <summary><c>part-</c> and a GUID; null for a part not added yet.</summary>
        public string Id { get; private set; }

        public StreamPartKind Kind { get; }

        /// <summary>The design's id; null for the kind's first built-in one.</summary>
        public string DesignId { get; private set; }

        /// <summary>The user's name for it; empty shows the kind's name.</summary>
        public string Name { get; private set; }

        /// <summary>The telop's text.</summary>
        public string Text { get; private set; }

        public PartWeekday Weekday { get; private set; }

        /// <summary>For clocks.</summary>
        public PartClockZone Zone { get; private set; }

        /// <summary>For telops.</summary>
        public PartTextMode TextMode { get; private set; }

        /// <summary>How fast a flowing text moves, in the design's pixels a second.</summary>
        public int FlowSpeed { get; private set; } = StreamPartRules.DefaultFlowSpeed;

        /// <summary>The user's colors; those not set are the design's.</summary>
        public PartColors Colors { get; private set; } = PartColors.None;

        /// <summary>A picture's copy, by its file name in the project's folder for them; null for the other kinds.</summary>
        public string Picture { get; private set; }

        /// <summary>The registration it is of (<see cref="SavedPart"/>); null for a part not added yet.</summary>
        public string SavedId { get; private set; }

        public StreamPart WithId(string id) => With(part => part.Id = id);

        public StreamPart WithDesign(string designId) => With(part => part.DesignId = designId);

        public StreamPart WithName(string name) => With(part => part.Name = name ?? string.Empty);

        public StreamPart WithText(string text) => With(part => part.Text = text ?? string.Empty);

        public StreamPart WithWeekday(PartWeekday weekday) => With(part => part.Weekday = weekday);

        public StreamPart WithZone(PartClockZone zone) => With(part => part.Zone = zone);

        public StreamPart WithTextMode(PartTextMode mode) => With(part => part.TextMode = mode);

        public StreamPart WithFlowSpeed(int speed) => With(part => part.FlowSpeed = Math.Max(StreamPartRules.MinFlowSpeed, Math.Min(StreamPartRules.MaxFlowSpeed, speed)));

        public StreamPart WithColors(PartColors colors) => With(part => part.Colors = colors ?? PartColors.None);

        public StreamPart WithSaved(string savedId) => With(part => part.SavedId = savedId);

        public StreamPart WithPicture(string picture) => With(part => part.Picture = picture);

        public bool Equals(StreamPart other)
        {
            return other != null && Id == other.Id && Kind == other.Kind && DesignId == other.DesignId && Name == other.Name && Text == other.Text && Weekday == other.Weekday && Zone == other.Zone && TextMode == other.TextMode && FlowSpeed == other.FlowSpeed && Colors.Equals(other.Colors) && Picture == other.Picture && SavedId == other.SavedId;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as StreamPart);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Kind, DesignId, Name, Text, (Weekday, Zone, TextMode, FlowSpeed), Colors, (Picture, SavedId));
        }

        // Changes the copy only, before anyone else has it.
        private StreamPart With(Action<StreamPart> change)
        {
            var copy = (StreamPart)MemberwiseClone();
            change(copy);
            return copy;
        }
    }

    /// <summary>
    /// Whether the stream is live and for how long. Stage does not know Streaming: the application passes this
    /// (system design 11.17).
    /// </summary>
    public readonly struct StreamLiveState
    {
        public StreamLiveState(bool live, TimeSpan elapsed)
        {
            Live = live;
            Elapsed = elapsed;
        }

        public bool Live { get; }

        public TimeSpan Elapsed { get; }
    }
}
