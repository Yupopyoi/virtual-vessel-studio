using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// Reads a design from its JSON (stream parts detailed design 3.2, 9). A design may come from someone else one day,
    /// so it is untrusted: anything over the limits or out of range is refused, not repaired. Pure functions.
    /// </summary>
    public static class PartDesignReader
    {
        public const int SchemaVersion = 1;
        public const int MaxBytes = 256 * 1024;
        public const int MaxElements = 64;
        public const int MaxLevels = 8;
        public const float MaxSize = 1920f;
        public const float MaxFontSize = 400f;
        public const int MaxContentLength = 500;

        // Deeper than any design in the limits; stops a file made of brackets before it fills the stack.
        private const int MaxJsonDepth = 32;

        /// <summary>The design, or null with why it cannot be used, for developers.</summary>
        public static PartDesign Read(string id, string json, out string problem)
        {
            problem = null;
            if (json == null || json.Length > MaxBytes || Encoding.UTF8.GetByteCount(json) > MaxBytes)
            {
                problem = "It is empty or too large.";
                return null;
            }

            try
            {
                JsonValue root = JsonValue.Parse(json, MaxJsonDepth);
                int version = (int)Number(root, "schemaVersion", 0, 0, int.MaxValue);
                if (version != SchemaVersion)
                {
                    throw new DesignException($"schemaVersion {version} is not {SchemaVersion}.");
                }

                StreamPartKind kind = StreamPartRules.KindOf(Text(root, "kind", string.Empty)) ?? throw new DesignException("kind is unknown.");
                double width = Number(root, "width", 0, 1, MaxSize);
                double height = Number(root, "height", 0, 1, MaxSize);
                int elements = 0;
                PartElement element = Element(ObjectOr(root["root"], "root is missing."), 1, ref elements);
                return new PartDesign(id, kind, width, height, element);
            }
            catch (Exception exception) when (exception is FormatException || exception is DesignException || exception is OverflowException)
            {
                problem = exception.Message;
                return null;
            }
        }

        /// <summary><c>#RRGGBB</c> or <c>#RRGGBBAA</c>.</summary>
        public static bool TryColor(string text, out Color32 color)
        {
            color = default;
            if (text == null || (text.Length != 7 && text.Length != 9) || text[0] != '#' || !uint.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
            {
                return false;
            }

            if (text.Length == 7)
            {
                value = (value << 8) | 0xFF;
            }

            color = new Color32((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
            return true;
        }

        private static PartElement Element(JsonValue json, int level, ref int elements)
        {
            if (level > MaxLevels)
            {
                throw new DesignException($"More than {MaxLevels} levels.");
            }

            if (++elements > MaxElements)
            {
                throw new DesignException($"More than {MaxElements} elements.");
            }

            string type = Text(json, "type", string.Empty);
            var element = new PartElement
            {
                ShowWhen = Choice(json, "showWhen", ("always", PartShowWhen.Always), ("live", PartShowWhen.Live), ("not-live", PartShowWhen.NotLive)),
                ColorRole = Choice(json, "colorRole", ("none", PartColorRole.None), ("background", PartColorRole.Background), ("text", PartColorRole.Text), ("accent", PartColorRole.Accent), ("on-accent", PartColorRole.OnAccent)),
            };
            switch (type)
            {
                case "box":
                    element.Type = PartElementType.Box;
                    ReadBox(element, json, level, ref elements);
                    break;
                case "text":
                    element.Type = PartElementType.Text;
                    ReadText(element, json);
                    break;
                case "line":
                    element.Type = PartElementType.Line;
                    element.Row = Choice(json, "direction", ("row", true), ("column", false));
                    element.Length = Number(json, "length", 0, 0, MaxSize);
                    element.Thickness = Number(json, "thickness", 1, 0, MaxSize);
                    element.Color = Color(json, "color", new Color32(255, 255, 255, 255));
                    break;
                default:
                    throw new DesignException($"An element's type is unknown at {json.Path}.");
            }

            return element;
        }

        // Fills an element just made by Element.
        private static void ReadBox(PartElement element, JsonValue json, int level, ref int elements)
        {
            element.Row = Choice(json, "direction", ("column", false), ("row", true));
            element.Justify = Align(json, "justify");
            element.Align = Align(json, "align");
            element.Gap = Number(json, "gap", 0, 0, MaxSize);
            element.PaddingX = Number(json, "paddingX", 0, 0, MaxSize);
            element.PaddingY = Number(json, "paddingY", 0, 0, MaxSize);
            element.Background = Color(json, "background", default);
            element.BorderColor = Color(json, "borderColor", default);
            element.BorderWidth = Number(json, "borderWidth", 0, 0, MaxSize);
            element.Radius = Number(json, "radius", 0, 0, MaxSize);
            element.Grow = Choice(json, "grow", ("false", false), ("true", true));
            if (json["children"] is JsonValue list)
            {
                if (list.Kind != JsonKind.List)
                {
                    throw new DesignException($"children is not a list at {json.Path}.");
                }

                var children = new List<PartElement>();
                foreach (JsonValue child in list.Items)
                {
                    children.Add(Element(ObjectOr(child, $"A child is not an element at {json.Path}."), level + 1, ref elements));
                }

                element.Children = children;
            }
        }

        // Fills an element just made by Element.
        private static void ReadText(PartElement element, JsonValue json)
        {
            element.Content = Text(json, "content", string.Empty);
            if (element.Content.Length > MaxContentLength)
            {
                throw new DesignException($"content is too long at {json.Path}.");
            }

            element.Font = Choice(json, "font", ("sans", PartFont.Sans), ("mono", PartFont.Mono));
            element.Size = Number(json, "size", 32, 1, MaxFontSize);
            element.Bold = Choice(json, "bold", ("false", false), ("true", true));
            element.TextAlign = Align(json, "textAlign");
            element.Color = Color(json, "color", new Color32(255, 255, 255, 255));
            element.Grow = Choice(json, "grow", ("false", false), ("true", true));
            element.Fit = Choice(json, "fit", ("false", false), ("true", true));
        }

        private static JsonValue ObjectOr(JsonValue value, string problem)
        {
            return value?.Kind == JsonKind.Object ? value : throw new DesignException(problem);
        }

        private static PartAlign Align(JsonValue json, string name)
        {
            return Choice(json, name, ("start", PartAlign.Start), ("center", PartAlign.Center), ("end", PartAlign.End));
        }

        private static string Text(JsonValue json, string name, string missing)
        {
            JsonValue value = json[name];
            if (value == null)
            {
                return missing;
            }

            return value.Kind == JsonKind.Text ? value.AsText() : throw new DesignException($"{name} is not text at {json.Path}.");
        }

        private static float Number(JsonValue json, string name, float missing, float least, float most)
        {
            JsonValue number = json[name];
            if (number != null && number.Kind != JsonKind.Number)
            {
                throw new DesignException($"{name} is not a number at {json.Path}.");
            }

            float value = number == null ? missing : (float)number.AsNumber();

            // Written so that a value that is not a number is refused too.
            return value >= least && value <= most ? value : throw new DesignException($"{name} is out of range at {json.Path}.");
        }

        private static Color32 Color(JsonValue json, string name, Color32 missing)
        {
            if (json[name] == null)
            {
                return missing;
            }

            return TryColor(Text(json, name, null), out Color32 color) ? color : throw new DesignException($"{name} is not a color at {json.Path}.");
        }

        // The first choice is the one for a missing value. A JSON true or false reads as its word.
        private static T Choice<T>(JsonValue json, string name, params (string Word, T Value)[] choices)
        {
            JsonValue chosen = json[name];
            if (chosen == null)
            {
                return choices[0].Value;
            }

            string word = chosen.Kind == JsonKind.Bool ? (chosen.AsBool() ? "true" : "false") : chosen.Kind == JsonKind.Text ? chosen.AsText() : null;
            foreach ((string known, T value) in choices)
            {
                if (known == word)
                {
                    return value;
                }
            }

            throw new DesignException($"{name} is unknown at {json.Path}.");
        }

        private sealed class DesignException : Exception
        {
            public DesignException(string message)
                : base(message)
            {
            }
        }
    }
}
