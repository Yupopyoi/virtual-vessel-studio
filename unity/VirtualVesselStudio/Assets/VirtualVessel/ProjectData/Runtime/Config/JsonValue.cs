using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VirtualVessel.ProjectData.Config
{
    public enum JsonKind
    {
        Null,
        Object,
        List,
        Text,
        Number,
        Bool,
    }

    /// <summary>
    /// A read-only JSON value, for data whose every field is checked as it is read, such as a stream part's design,
    /// without exposing the JSON library. <see cref="ConfigDocument"/> is for settings, where a wrong value falls back.
    /// </summary>
    public sealed class JsonValue
    {
        private readonly JToken _token;

        private JsonValue(JToken token)
        {
            _token = token;
        }

        public JsonKind Kind => _token.Type switch
        {
            JTokenType.Object => JsonKind.Object,
            JTokenType.Array => JsonKind.List,
            JTokenType.Integer => JsonKind.Number,
            JTokenType.Float => JsonKind.Number,
            JTokenType.Boolean => JsonKind.Bool,
            JTokenType.Null => JsonKind.Null,
            _ => JsonKind.Text,
        };

        /// <summary>Where it is in the document, for messages to developers.</summary>
        public string Path => _token.Path;

        /// <summary>The values of a list; empty for anything else.</summary>
        public IEnumerable<JsonValue> Items => _token is JArray list ? list.Select(item => new JsonValue(item)) : Enumerable.Empty<JsonValue>();

        /// <summary>An object's field; null when it is missing or this is not an object. A JSON null is a value of <see cref="JsonKind.Null"/>.</summary>
        public JsonValue this[string name] => _token is JObject json && json.TryGetValue(name, StringComparison.Ordinal, out JToken value) ? new JsonValue(value) : null;

        /// <summary>Reads a JSON object from text.</summary>
        /// <param name="json">The text.</param>
        /// <param name="maxDepth">The most levels; text made of brackets is refused before it fills the stack.</param>
        /// <exception cref="FormatException">The text is not a single JSON object, or is deeper.</exception>
        public static JsonValue Parse(string json, int maxDepth)
        {
            return Read(json, "object", text => ConfigDocument.ParseObject(text, maxDepth));
        }

        /// <summary>Reads a JSON list from text, such as another service's reply.</summary>
        /// <param name="json">The text.</param>
        /// <param name="maxDepth">The most levels, as for <see cref="Parse"/>.</param>
        /// <exception cref="FormatException">The text is not a single JSON list, or is deeper.</exception>
        public static JsonValue ParseList(string json, int maxDepth)
        {
            return Read(json, "list", text => ConfigDocument.ParseList(text, maxDepth));
        }

        private static JsonValue Read(string json, string expected, Func<string, JToken> parse)
        {
            if (json == null)
            {
                throw new ArgumentNullException(nameof(json));
            }

            try
            {
                return new JsonValue(parse(json));
            }
            catch (JsonException exception)
            {
                throw new FormatException($"Not a valid JSON {expected}: {exception.Message}", exception);
            }
        }

        /// <exception cref="InvalidOperationException">It is not text.</exception>
        public string AsText()
        {
            return (string)Checked(JsonKind.Text);
        }

        /// <exception cref="InvalidOperationException">It is not a number.</exception>
        public double AsNumber()
        {
            return (double)Checked(JsonKind.Number);
        }

        /// <exception cref="InvalidOperationException">It is not true or false.</exception>
        public bool AsBool()
        {
            return (bool)Checked(JsonKind.Bool);
        }

        private JToken Checked(JsonKind kind)
        {
            return Kind == kind ? _token : throw new InvalidOperationException($"{Path} is {Kind}, not {kind}.");
        }
    }
}
