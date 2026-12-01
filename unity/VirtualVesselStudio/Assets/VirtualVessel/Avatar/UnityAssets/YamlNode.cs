using System;
using System.Collections.Generic;
using System.Globalization;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>The kind of a <see cref="YamlNode"/>.</summary>
    public enum YamlNodeKind
    {
        Scalar,
        Map,
        List,
    }

    /// <summary>
    /// A value in Unity's text format: a scalar, a map (keys in file order), or a list. Immutable after
    /// parsing (VRChat avatar import detailed design 4).
    /// </summary>
    public sealed class YamlNode
    {
        private static readonly IReadOnlyList<KeyValuePair<string, YamlNode>> s_noEntries = new KeyValuePair<string, YamlNode>[0];
        private static readonly IReadOnlyList<YamlNode> s_noItems = new YamlNode[0];

        private YamlNode(YamlNodeKind kind, string scalar, IReadOnlyList<KeyValuePair<string, YamlNode>> entries, IReadOnlyList<YamlNode> items)
        {
            Kind = kind;
            Scalar = scalar;
            Entries = entries;
            Items = items;
        }

        public YamlNodeKind Kind { get; }

        /// <summary>The text of a scalar, unquoted; empty for an empty value. Null for maps and lists.</summary>
        public string Scalar { get; }

        /// <summary>The entries of a map in file order; empty otherwise.</summary>
        public IReadOnlyList<KeyValuePair<string, YamlNode>> Entries { get; }

        /// <summary>The items of a list; empty otherwise.</summary>
        public IReadOnlyList<YamlNode> Items { get; }

        public static YamlNode FromScalar(string text)
        {
            return new YamlNode(YamlNodeKind.Scalar, text ?? string.Empty, s_noEntries, s_noItems);
        }

        public static YamlNode FromMap(IReadOnlyList<KeyValuePair<string, YamlNode>> entries)
        {
            return new YamlNode(YamlNodeKind.Map, null, entries ?? s_noEntries, s_noItems);
        }

        public static YamlNode FromList(IReadOnlyList<YamlNode> items)
        {
            return new YamlNode(YamlNodeKind.List, null, s_noEntries, items ?? s_noItems);
        }

        /// <summary>The value of the first entry named <paramref name="key"/> in a map, or null.</summary>
        public YamlNode this[string key]
        {
            get
            {
                foreach (KeyValuePair<string, YamlNode> entry in Entries)
                {
                    if (entry.Key == key)
                    {
                        return entry.Value;
                    }
                }

                return null;
            }
        }

        /// <summary>Follows map keys separated by '/', such as "humanDescription/human". Null when missing.</summary>
        public YamlNode Path(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            YamlNode node = this;
            foreach (string key in path.Split('/'))
            {
                node = node?[key];
            }

            return node;
        }

        /// <summary>The scalar as text, or null when this is not a scalar.</summary>
        public string AsString()
        {
            return Kind == YamlNodeKind.Scalar ? Scalar : null;
        }

        public bool TryGetLong(out long value)
        {
            value = 0;
            return Kind == YamlNodeKind.Scalar && long.TryParse(Scalar, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        public bool TryGetFloat(out float value)
        {
            value = 0;
            return Kind == YamlNodeKind.Scalar && float.TryParse(Scalar, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>Reads a reference written as <c>{fileID: n, guid: g, type: t}</c>; false otherwise.</summary>
        public bool TryGetObjectRef(out UnityObjectRef reference)
        {
            reference = default;
            if (Kind != YamlNodeKind.Map || this["fileID"] == null || !this["fileID"].TryGetLong(out long fileId))
            {
                return false;
            }

            int type = 0;
            if (this["type"] != null && this["type"].TryGetLong(out long typeValue))
            {
                type = (int)typeValue;
            }

            reference = new UnityObjectRef(fileId, this["guid"]?.AsString(), type);
            return true;
        }
    }

    /// <summary>
    /// A reference between Unity objects: <see cref="FileId"/> inside the asset <see cref="Guid"/>, or inside
    /// the same file when <see cref="Guid"/> is null.
    /// </summary>
    public readonly struct UnityObjectRef : IEquatable<UnityObjectRef>
    {
        public UnityObjectRef(long fileId, string guid, int type)
        {
            FileId = fileId;
            Guid = string.IsNullOrEmpty(guid) ? null : guid;
            Type = type;
        }

        public long FileId { get; }

        public string Guid { get; }

        public int Type { get; }

        /// <summary>A null reference: <c>{fileID: 0}</c>.</summary>
        public bool IsNone => FileId == 0;

        public bool Equals(UnityObjectRef other)
        {
            return FileId == other.FileId && Guid == other.Guid;
        }

        public override bool Equals(object obj)
        {
            return obj is UnityObjectRef other && Equals(other);
        }

        public override int GetHashCode()
        {
            return FileId.GetHashCode() ^ (Guid?.GetHashCode() ?? 0);
        }

        public override string ToString()
        {
            return Guid == null ? "{fileID: " + FileId + "}" : "{fileID: " + FileId + ", guid: " + Guid + "}";
        }
    }
}
