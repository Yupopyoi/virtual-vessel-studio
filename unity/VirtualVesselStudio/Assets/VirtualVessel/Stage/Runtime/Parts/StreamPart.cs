using System;

namespace VirtualVessel.Stage
{
    /// <summary>What a stream part shows (stream parts detailed design 3.1).</summary>
    public enum StreamPartKind
    {
        /// <summary>The PC's time and date.</summary>
        Clock,

        /// <summary>How long the stream has been live.</summary>
        Elapsed,

        /// <summary>Text the user writes.</summary>
        Telop,
    }

    /// <summary>The language a clock writes the day of the week in; the stream's viewers need not read the app's language.</summary>
    public enum PartWeekday
    {
        Japanese,
        English,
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
        public string Id { get; }

        public StreamPartKind Kind { get; }

        /// <summary>The design's id; null for the kind's first built-in one.</summary>
        public string DesignId { get; }

        /// <summary>The user's name for it; empty shows the kind's name.</summary>
        public string Name { get; }

        /// <summary>The telop's text.</summary>
        public string Text { get; }

        public PartWeekday Weekday { get; }

        public StreamPart WithId(string id) => new StreamPart(id, Kind, DesignId, Name, Text, Weekday);

        public StreamPart WithDesign(string designId) => new StreamPart(Id, Kind, designId, Name, Text, Weekday);

        public StreamPart WithName(string name) => new StreamPart(Id, Kind, DesignId, name, Text, Weekday);

        public StreamPart WithText(string text) => new StreamPart(Id, Kind, DesignId, Name, text, Weekday);

        public StreamPart WithWeekday(PartWeekday weekday) => new StreamPart(Id, Kind, DesignId, Name, Text, weekday);

        public bool Equals(StreamPart other)
        {
            return other != null && Id == other.Id && Kind == other.Kind && DesignId == other.DesignId && Name == other.Name && Text == other.Text && Weekday == other.Weekday;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as StreamPart);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Kind, DesignId, Name, Text, Weekday);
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
