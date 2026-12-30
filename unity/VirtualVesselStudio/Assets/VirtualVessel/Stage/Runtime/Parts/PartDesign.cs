using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Stage
{
    public enum PartElementType
    {
        Box,
        Text,
        Line,
    }

    /// <summary>When an element shows.</summary>
    public enum PartShowWhen
    {
        Always,
        Live,
        NotLive,
    }

    public enum PartAlign
    {
        Start,
        Center,
        End,
    }

    public enum PartFont
    {
        Sans,
        Mono,
    }

    /// <summary>Which of a part's colors an element takes, so that the user can change them (stream parts detailed design 3.4).</summary>
    public enum PartColorRole
    {
        /// <summary>The design's own, whatever the user chooses.</summary>
        None,
        Background,
        Text,

        /// <summary>What stands out: the LIVE sign, a telop's line.</summary>
        Accent,

        /// <summary>Text on the accent color: black or white, whichever can be read on it.</summary>
        OnAccent,
    }

    /// <summary>
    /// A design of a stream part: data only, made by <see cref="PartDesignReader"/>, which checks it (stream parts
    /// detailed design 3.2). Read-only once read.
    /// </summary>
    public sealed class PartDesign
    {
        /// <summary>The stream width a design's sizes are for: a design 480 wide covers a quarter of it.</summary>
        public const double StreamWidth = 1920;

        internal PartDesign(string id, StreamPartKind kind, double width, double height, PartElement root)
        {
            Id = id;
            Kind = kind;
            Width = width;
            Height = height;
            Root = root;
        }

        public string Id { get; }

        public StreamPartKind Kind { get; }

        public double Width { get; }

        public double Height { get; }

        /// <summary>Its size on a stream <see cref="StreamWidth"/> wide.</summary>
        public (double Width, double Height) Size => (Width, Height);

        public PartElement Root { get; }
    }

    /// <summary>One element of a design. Values its type does not use keep their defaults.</summary>
    public sealed class PartElement
    {
        public PartElementType Type { get; internal set; }

        public PartShowWhen ShowWhen { get; internal set; }

        /// <summary>For a box's background and for a text's or line's color.</summary>
        public PartColorRole ColorRole { get; internal set; }

        // Boxes.
        public bool Row { get; internal set; }

        /// <summary>Along the box's direction.</summary>
        public PartAlign Justify { get; internal set; }

        /// <summary>Across it.</summary>
        public PartAlign Align { get; internal set; }

        public float Gap { get; internal set; }

        public float PaddingX { get; internal set; }

        public float PaddingY { get; internal set; }

        public Color32 Background { get; internal set; }

        public Color32 BorderColor { get; internal set; }

        public float BorderWidth { get; internal set; }

        public float Radius { get; internal set; }

        public IReadOnlyList<PartElement> Children { get; internal set; } = Array.Empty<PartElement>();

        // Boxes and texts.

        /// <summary>Takes the room left in its box.</summary>
        public bool Grow { get; internal set; }

        // Texts.

        /// <summary>With insertions such as <c>{time}</c> (<see cref="PartContent"/>).</summary>
        public string Content { get; internal set; } = string.Empty;

        public PartFont Font { get; internal set; }

        public float Size { get; internal set; }

        public bool Bold { get; internal set; }

        public PartAlign TextAlign { get; internal set; }

        /// <summary>Wraps, and gets smaller to fit its room instead of being cut off; for text of any length.</summary>
        public bool Fit { get; internal set; }

        // Texts and lines.
        public Color32 Color { get; internal set; }

        // Lines, drawn along <see cref="Row"/>.

        /// <summary>0 is as long as its box.</summary>
        public float Length { get; internal set; }

        public float Thickness { get; internal set; }

        /// <summary>A copy to change; its children are the same ones.</summary>
        internal PartElement Clone()
        {
            return (PartElement)MemberwiseClone();
        }
    }
}
