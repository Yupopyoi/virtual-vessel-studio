using System;
using System.Collections.Generic;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Notifications
{
    /// <summary>
    /// The text of a notice: a string table key and values for its placeholders. A value may itself be a
    /// <see cref="NoticeText"/>, such as the name of a feature in "{feature}: {state}", so the whole notice
    /// follows a change of language (UI foundation detailed design 7.8.2).
    /// </summary>
    public sealed class NoticeText
    {
        private readonly (string Name, object Value)[] _args;

        public NoticeText(string key, params (string Name, object Value)[] args)
        {
            Key = key ?? throw new ArgumentNullException(nameof(key));
            _args = args ?? Array.Empty<(string, object)>();
        }

        public string Key { get; }

        public IReadOnlyList<(string Name, object Value)> Args => _args;

        /// <summary>The text of <paramref name="key"/> with no values, or null for no key.</summary>
        public static NoticeText Of(string key)
        {
            return string.IsNullOrEmpty(key) ? null : new NoticeText(key);
        }

        /// <summary>
        /// The text in the current language: empty for none, and <c>[key]</c> without a localizer, as
        /// <c>KeyedText</c> does. Pure.
        /// </summary>
        public static string Resolve(ILocalizer localizer, NoticeText text)
        {
            if (text == null)
            {
                return string.Empty;
            }

            if (localizer == null)
            {
                return "[" + text.Key + "]";
            }

            if (text._args.Length == 0)
            {
                return localizer.Get(text.Key);
            }

            var args = new (string Name, object Value)[text._args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                object value = text._args[i].Value;
                args[i] = (text._args[i].Name, value is NoticeText nested ? Resolve(localizer, nested) : value);
            }

            return localizer.Get(text.Key, args);
        }
    }
}
