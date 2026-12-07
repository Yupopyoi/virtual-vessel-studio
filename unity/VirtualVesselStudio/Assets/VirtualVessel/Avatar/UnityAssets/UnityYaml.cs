using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>Limits for reading untrusted text (VRChat avatar import detailed design 10, 13).</summary>
    public readonly struct UnityYamlLimits
    {
        public UnityYamlLimits(int maxCharacters, int maxDepth, int maxNodes)
        {
            MaxCharacters = maxCharacters;
            MaxDepth = maxDepth;
            MaxNodes = maxNodes;
        }

        /// <summary>64 M characters, 64 levels, 4 M nodes: far above real avatar files.</summary>
        public static UnityYamlLimits Default => new UnityYamlLimits(64 * 1024 * 1024, 64, 4 * 1024 * 1024);

        public int MaxCharacters { get; }

        public int MaxDepth { get; }

        public int MaxNodes { get; }
    }

    /// <summary>One object of a Unity text asset: <c>--- !u!&lt;classId&gt; &amp;&lt;fileId&gt; [stripped]</c>.</summary>
    public sealed class UnityYamlDocument
    {
        public UnityYamlDocument(int classId, long fileId, bool stripped, string typeName, YamlNode body)
        {
            ClassId = classId;
            FileId = fileId;
            Stripped = stripped;
            TypeName = typeName;
            Body = body;
        }

        /// <summary>Unity's class ID, such as 1 (GameObject), 4 (Transform), 114 (MonoBehaviour).</summary>
        public int ClassId { get; }

        public long FileId { get; }

        /// <summary>A placeholder for an object that lives in a source prefab or model.</summary>
        public bool Stripped { get; }

        /// <summary>The single top-level key, such as "GameObject" or "MonoBehaviour".</summary>
        public string TypeName { get; }

        /// <summary>The map under <see cref="TypeName"/>.</summary>
        public YamlNode Body { get; }
    }

    /// <summary>Thrown when text is not Unity's YAML subset or exceeds <see cref="UnityYamlLimits"/>.</summary>
    public sealed class UnityYamlException : Exception
    {
        public UnityYamlException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Reads the YAML subset Unity writes for assets (.prefab, .mat, .anim, .asset) and .meta files: block
    /// maps and lists, one-line flow maps and lists, quoted and folded scalars. Anchors are only read as the
    /// file IDs of document headers, so aliases cannot expand (VRChat avatar import detailed design 13). Pure.
    /// </summary>
    public static class UnityYaml
    {
        /// <summary>Reads a multi-document asset such as a prefab.</summary>
        public static IReadOnlyList<UnityYamlDocument> Parse(string text, UnityYamlLimits limits)
        {
            CheckSize(text, limits);
            var documents = new List<UnityYamlDocument>();
            var budget = new Budget(limits);
            List<Line> lines = SplitLines(text);
            int i = 0;
            while (i < lines.Count)
            {
                Line header = lines[i];
                if (!header.Text.StartsWith("--- ", StringComparison.Ordinal) || header.Indent != 0)
                {
                    i++;
                    continue;
                }

                ParseHeader(header.Text, out int classId, out long fileId, out bool stripped);
                int start = ++i;
                while (i < lines.Count && !(lines[i].Indent == 0 && lines[i].Text.StartsWith("--- ", StringComparison.Ordinal)))
                {
                    i++;
                }

                List<Line> body = lines.GetRange(start, i - start);
                YamlNode root = body.Count == 0 ? YamlNode.FromMap(null) : new Parser(body, budget).ParseRoot();
                string typeName = root.Entries.Count > 0 ? root.Entries[0].Key : string.Empty;
                YamlNode value = root.Entries.Count > 0 ? root.Entries[0].Value : YamlNode.FromMap(null);
                documents.Add(new UnityYamlDocument(classId, fileId, stripped, typeName, value));
            }

            return documents;
        }

        /// <summary>Reads a single-document file without headers, such as a .meta file.</summary>
        public static YamlNode ParseSingle(string text, UnityYamlLimits limits)
        {
            CheckSize(text, limits);
            List<Line> lines = SplitLines(text);
            return lines.Count == 0 ? YamlNode.FromMap(null) : new Parser(lines, new Budget(limits)).ParseRoot();
        }

        private static void CheckSize(string text, UnityYamlLimits limits)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (text.Length > limits.MaxCharacters)
            {
                throw new UnityYamlException("The text exceeds the size limit.");
            }
        }

        private static void ParseHeader(string text, out int classId, out long fileId, out bool stripped)
        {
            // "--- !u!114 &8369949823188776756 stripped"
            classId = 0;
            fileId = 0;
            stripped = false;
            foreach (string part in text.Substring(4).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.StartsWith("!u!", StringComparison.Ordinal))
                {
                    int.TryParse(part.Substring(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out classId);
                }
                else if (part.StartsWith("&", StringComparison.Ordinal))
                {
                    long.TryParse(part.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out fileId);
                }
                else if (part == "stripped")
                {
                    stripped = true;
                }
            }
        }

        private static List<Line> SplitLines(string text)
        {
            var lines = new List<Line>();
            int position = 0;
            while (position <= text.Length)
            {
                int end = text.IndexOf('\n', position);
                if (end < 0)
                {
                    end = text.Length;
                }

                string raw = text.Substring(position, end - position).TrimEnd('\r');
                position = end + 1;
                int indent = 0;
                while (indent < raw.Length && raw[indent] == ' ')
                {
                    indent++;
                }

                string content = raw.Substring(indent);
                // Directives (%YAML, %TAG) and comments carry nothing an importer needs. Blank lines are kept
                // as empty text so folded quoted scalars can turn them into line breaks.
                if (content.StartsWith("%", StringComparison.Ordinal) && indent == 0)
                {
                    continue;
                }

                if (content.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                lines.Add(new Line(indent, content));
            }

            return lines;
        }

        private readonly struct Line
        {
            public Line(int indent, string text)
            {
                Indent = indent;
                Text = text;
            }

            public int Indent { get; }

            public string Text { get; }

            public bool IsBlank => Text.Length == 0;

            public bool IsListItem => Text == "-" || Text.StartsWith("- ", StringComparison.Ordinal);
        }

        private sealed class Budget
        {
            private readonly UnityYamlLimits _limits;
            private int _nodes;

            public Budget(UnityYamlLimits limits)
            {
                _limits = limits;
            }

            public void Node()
            {
                if (++_nodes > _limits.MaxNodes)
                {
                    throw new UnityYamlException("The text has too many values.");
                }
            }

            public void Depth(int depth)
            {
                if (depth > _limits.MaxDepth)
                {
                    throw new UnityYamlException("The text is nested too deeply.");
                }
            }
        }

        // Parses the block structure. Mutates only its own cursor and a copy of the line list.
        private sealed class Parser
        {
            private readonly List<Line> _lines;
            private readonly Budget _budget;
            private int _index;

            public Parser(List<Line> lines, Budget budget)
            {
                _lines = new List<Line>(lines);
                _budget = budget;
            }

            public YamlNode ParseRoot()
            {
                SkipBlank();
                if (_index >= _lines.Count)
                {
                    return YamlNode.FromMap(null);
                }

                return ParseBlock(_lines[_index].Indent, 1);
            }

            private void SkipBlank()
            {
                while (_index < _lines.Count && _lines[_index].IsBlank)
                {
                    _index++;
                }
            }

            private YamlNode ParseBlock(int indent, int depth)
            {
                _budget.Depth(depth);
                SkipBlank();
                return _index < _lines.Count && _lines[_index].IsListItem ? ParseList(indent, depth) : ParseMap(indent, depth);
            }

            private YamlNode ParseMap(int indent, int depth)
            {
                var entries = new List<KeyValuePair<string, YamlNode>>();
                while (true)
                {
                    SkipBlank();
                    if (_index >= _lines.Count)
                    {
                        break;
                    }

                    Line line = _lines[_index];
                    if (line.Indent < indent || (line.Indent == indent && line.IsListItem))
                    {
                        break;
                    }

                    if (line.Indent > indent)
                    {
                        throw new UnityYamlException("Unexpected indentation at line content \"" + Shorten(line.Text) + "\".");
                    }

                    SplitKey(line.Text, out string key, out string rest);
                    _index++;
                    _budget.Node();
                    entries.Add(new KeyValuePair<string, YamlNode>(key, ParseValueAfterKey(rest, indent, depth)));
                }

                return YamlNode.FromMap(entries);
            }

            private YamlNode ParseList(int indent, int depth)
            {
                var items = new List<YamlNode>();
                while (true)
                {
                    SkipBlank();
                    if (_index >= _lines.Count)
                    {
                        break;
                    }

                    Line line = _lines[_index];
                    if (line.Indent != indent || !line.IsListItem)
                    {
                        break;
                    }

                    _budget.Node();
                    string rest = line.Text.Length > 1 ? line.Text.Substring(2) : string.Empty;
                    int contentIndent = indent + 2;
                    if (rest.Length == 0)
                    {
                        _index++;
                        SkipBlank();
                        bool nested = _index < _lines.Count && _lines[_index].Indent > indent;
                        items.Add(nested ? ParseBlock(_lines[_index].Indent, depth + 1) : YamlNode.FromScalar(string.Empty));
                    }
                    else if (LooksLikeMapEntry(rest) || rest == "-" || rest.StartsWith("- ", StringComparison.Ordinal))
                    {
                        // "- key: value" starts a map whose later keys sit at the column after "- ".
                        _lines[_index] = new Line(contentIndent, rest);
                        items.Add(ParseBlock(contentIndent, depth + 1));
                    }
                    else
                    {
                        _index++;
                        items.Add(ParseInline(rest, indent, depth + 1));
                    }
                }

                return YamlNode.FromList(items);
            }

            private YamlNode ParseValueAfterKey(string rest, int indent, int depth)
            {
                if (rest.Length > 0)
                {
                    return ParseInline(rest, indent, depth + 1);
                }

                SkipBlank();
                if (_index >= _lines.Count)
                {
                    return YamlNode.FromScalar(string.Empty);
                }

                Line next = _lines[_index];
                if (next.Indent > indent)
                {
                    return ParseBlock(next.Indent, depth + 1);
                }

                // Unity writes block lists at the same column as their key.
                if (next.Indent == indent && next.IsListItem)
                {
                    return ParseList(indent, depth + 1);
                }

                return YamlNode.FromScalar(string.Empty);
            }

            // A value written on the key's line, continued on more-indented lines when it is folded.
            private YamlNode ParseInline(string text, int ownerIndent, int depth)
            {
                _budget.Depth(depth);
                char first = text[0];
                if (first == '{' || first == '[')
                {
                    string flow = text;
                    while (!IsBalanced(flow) && _index < _lines.Count && _lines[_index].Indent > ownerIndent)
                    {
                        flow += " " + _lines[_index].Text;
                        _index++;
                    }

                    int position = 0;
                    YamlNode node = new FlowParser(flow, _budget).Parse(ref position, depth);
                    return node;
                }

                if (first == '"' || first == '\'')
                {
                    string quoted = text;
                    while (!IsClosedQuote(quoted) && _index < _lines.Count && (_lines[_index].IsBlank || _lines[_index].Indent > ownerIndent))
                    {
                        quoted += "\n" + _lines[_index].Text;
                        _index++;
                    }

                    return YamlNode.FromScalar(Unquote(quoted));
                }

                var plain = new StringBuilder(text);
                while (_index < _lines.Count && !_lines[_index].IsBlank && _lines[_index].Indent > ownerIndent && !_lines[_index].IsListItem && !LooksLikeMapEntry(_lines[_index].Text))
                {
                    plain.Append(' ').Append(_lines[_index].Text);
                    _index++;
                }

                return YamlNode.FromScalar(plain.ToString().TrimEnd());
            }
        }

        // Parses one-line flow values such as {fileID: 1, guid: x, type: 3} and [a, b].
        private sealed class FlowParser
        {
            private readonly string _text;
            private readonly Budget _budget;

            public FlowParser(string text, Budget budget)
            {
                _text = text;
                _budget = budget;
            }

            public YamlNode Parse(ref int position, int depth)
            {
                _budget.Depth(depth);
                SkipSpaces(ref position);
                if (position >= _text.Length)
                {
                    return YamlNode.FromScalar(string.Empty);
                }

                char c = _text[position];
                if (c == '{')
                {
                    position++;
                    var entries = new List<KeyValuePair<string, YamlNode>>();
                    while (true)
                    {
                        SkipSpaces(ref position);
                        if (position >= _text.Length)
                        {
                            throw new UnityYamlException("An unterminated flow map.");
                        }

                        if (_text[position] == '}')
                        {
                            position++;
                            break;
                        }

                        string key = ReadFlowScalar(ref position, true);
                        SkipSpaces(ref position);
                        YamlNode value = YamlNode.FromScalar(string.Empty);
                        if (position < _text.Length && _text[position] == ':')
                        {
                            position++;
                            value = Parse(ref position, depth + 1);
                        }

                        _budget.Node();
                        entries.Add(new KeyValuePair<string, YamlNode>(key, value));
                        SkipSpaces(ref position);
                        if (position < _text.Length && _text[position] == ',')
                        {
                            position++;
                        }
                    }

                    return YamlNode.FromMap(entries);
                }

                if (c == '[')
                {
                    position++;
                    var items = new List<YamlNode>();
                    while (true)
                    {
                        SkipSpaces(ref position);
                        if (position >= _text.Length)
                        {
                            throw new UnityYamlException("An unterminated flow list.");
                        }

                        if (_text[position] == ']')
                        {
                            position++;
                            break;
                        }

                        _budget.Node();
                        items.Add(Parse(ref position, depth + 1));
                        SkipSpaces(ref position);
                        if (position < _text.Length && _text[position] == ',')
                        {
                            position++;
                        }
                    }

                    return YamlNode.FromList(items);
                }

                return YamlNode.FromScalar(ReadFlowScalar(ref position, false));
            }

            private string ReadFlowScalar(ref int position, bool isKey)
            {
                SkipSpaces(ref position);
                if (position < _text.Length && (_text[position] == '"' || _text[position] == '\''))
                {
                    char quote = _text[position];
                    int start = position;
                    position++;
                    while (position < _text.Length)
                    {
                        if (quote == '"' && _text[position] == '\\')
                        {
                            position += 2;
                            continue;
                        }

                        if (_text[position] == quote)
                        {
                            if (quote == '\'' && position + 1 < _text.Length && _text[position + 1] == '\'')
                            {
                                position += 2;
                                continue;
                            }

                            position++;
                            break;
                        }

                        position++;
                    }

                    return Unquote(_text.Substring(start, Math.Min(position, _text.Length) - start));
                }

                int begin = position;
                while (position < _text.Length)
                {
                    char c = _text[position];
                    if (c == ',' || c == '}' || c == ']' || (isKey && c == ':'))
                    {
                        break;
                    }

                    position++;
                }

                return _text.Substring(begin, position - begin).Trim();
            }

            private void SkipSpaces(ref int position)
            {
                while (position < _text.Length && _text[position] == ' ')
                {
                    position++;
                }
            }
        }

        private static void SplitKey(string text, out string key, out string rest)
        {
            int colon = FindKeyColon(text);
            if (colon < 0)
            {
                throw new UnityYamlException("Expected \"key: value\" at \"" + Shorten(text) + "\".");
            }

            key = text.Substring(0, colon).Trim();
            if (key.Length >= 2 && (key[0] == '"' || key[0] == '\''))
            {
                key = Unquote(key);
            }

            rest = colon + 1 < text.Length ? text.Substring(colon + 1).Trim() : string.Empty;
        }

        // The colon that ends a key: followed by a space or the end of the line, outside quotes.
        private static int FindKeyColon(string text)
        {
            if (text.Length == 0 || text[0] == '{' || text[0] == '[')
            {
                return -1;
            }

            char quote = '\0';
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }

                    continue;
                }

                if (i == 0 && (c == '"' || c == '\''))
                {
                    quote = c;
                    continue;
                }

                if (c == ':' && (i + 1 == text.Length || text[i + 1] == ' '))
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool LooksLikeMapEntry(string text)
        {
            return text.Length > 0 && text[0] != '"' && text[0] != '\'' && FindKeyColon(text) > 0;
        }

        private static bool IsBalanced(string text)
        {
            int depth = 0;
            char quote = '\0';
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quote != '\0')
                {
                    if (quote == '"' && c == '\\')
                    {
                        i++;
                    }
                    else if (c == quote)
                    {
                        quote = '\0';
                    }

                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    quote = c;
                }
                else if (c == '{' || c == '[')
                {
                    depth++;
                }
                else if (c == '}' || c == ']')
                {
                    depth--;
                }
            }

            return depth <= 0 && quote == '\0';
        }

        private static bool IsClosedQuote(string text)
        {
            char quote = text[0];
            for (int i = 1; i < text.Length; i++)
            {
                if (quote == '"' && text[i] == '\\')
                {
                    i++;
                    continue;
                }

                if (text[i] == quote)
                {
                    if (quote == '\'' && i + 1 < text.Length && text[i + 1] == '\'')
                    {
                        i++;
                        continue;
                    }

                    return true;
                }
            }

            return false;
        }

        // Removes the quotes, folds line breaks as YAML does (one break becomes a space, an empty line a
        // break), and resolves escapes in double quotes.
        private static string Unquote(string text)
        {
            char quote = text[0];
            int end = text.Length - 1;
            while (end > 0 && text[end] != quote)
            {
                end--;
            }

            string inner = end > 0 ? text.Substring(1, end - 1) : text.Substring(1);
            string folded = Fold(inner);
            if (quote == '\'')
            {
                return folded.Replace("''", "'");
            }

            var result = new StringBuilder(folded.Length);
            for (int i = 0; i < folded.Length; i++)
            {
                char c = folded[i];
                if (c != '\\' || i + 1 >= folded.Length)
                {
                    result.Append(c);
                    continue;
                }

                char e = folded[++i];
                switch (e)
                {
                    case 'n': result.Append('\n'); break;
                    case 't': result.Append('\t'); break;
                    case 'r': result.Append('\r'); break;
                    case '0': result.Append('\0'); break;
                    case '"': result.Append('"'); break;
                    case '\\': result.Append('\\'); break;
                    case '/': result.Append('/'); break;
                    case ' ': result.Append(' '); break;
                    case 'x': result.Append(ReadHex(folded, ref i, 2)); break;
                    case 'u': result.Append(ReadHex(folded, ref i, 4)); break;
                    case 'U': result.Append(ReadHex(folded, ref i, 8)); break;
                    default: result.Append('\\').Append(e); break;
                }
            }

            return result.ToString();
        }

        private static string ReadHex(string text, ref int index, int digits)
        {
            if (index + digits >= text.Length
                || !int.TryParse(text.Substring(index + 1, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
            {
                return string.Empty;
            }

            index += digits;
            return code <= 0xFFFF ? ((char)code).ToString() : char.ConvertFromUtf32(code);
        }

        private static string Fold(string text)
        {
            if (text.IndexOf('\n') < 0)
            {
                return text;
            }

            string[] parts = text.Split('\n');
            var result = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                string part = i == 0 ? parts[i].TrimEnd(' ') : parts[i].Trim(' ');
                if (i > 0)
                {
                    bool emptyLine = part.Length == 0 && i < parts.Length - 1;
                    if (emptyLine)
                    {
                        result.Append('\n');
                        continue;
                    }

                    bool previousEmpty = parts[i - 1].Trim(' ').Length == 0 && i - 1 > 0;
                    if (!previousEmpty && !(result.Length > 0 && result[result.Length - 1] == '\\'))
                    {
                        result.Append(' ');
                    }
                    else if (result.Length > 0 && result[result.Length - 1] == '\\')
                    {
                        // An escaped line break joins the lines without a space.
                        result.Length--;
                    }
                }

                result.Append(part);
            }

            return result.ToString();
        }

        private static string Shorten(string text)
        {
            return text.Length <= 40 ? text : text.Substring(0, 40) + "...";
        }
    }
}
