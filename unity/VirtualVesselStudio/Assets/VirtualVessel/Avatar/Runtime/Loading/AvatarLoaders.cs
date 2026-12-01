using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The model formats the application reads (system design 7.3): one <see cref="IAvatarLoader"/> per
    /// format. A picked file goes to the loader of its extension; a registered avatar to the loader of the
    /// format in its profile (VRChat avatar import detailed design 6.2).
    /// </summary>
    public sealed class AvatarLoaders
    {
        private readonly IAvatarLoader[] _loaders;

        public AvatarLoaders(params IAvatarLoader[] loaders)
        {
            if (loaders == null || loaders.Length == 0 || loaders.Any(l => l == null))
            {
                throw new ArgumentException("At least one loader, and no null ones, are needed.", nameof(loaders));
            }

            _loaders = loaders;
            Extensions = loaders.SelectMany(l => l.Extensions).Distinct().ToArray();
        }

        /// <summary>Every extension any loader reads, in the loaders' order.</summary>
        public IReadOnlyList<string> Extensions { get; }

        /// <summary>The loader for files with <paramref name="extension"/> (with the dot, any case), or null.</summary>
        public IAvatarLoader ForExtension(string extension)
        {
            string normalized = extension?.ToLowerInvariant();
            return _loaders.FirstOrDefault(l => l.Extensions.Contains(normalized));
        }

        /// <summary>The loader for <paramref name="format"/> as written in a profile, or null.</summary>
        public IAvatarLoader ForFormat(string format)
        {
            return _loaders.FirstOrDefault(l => string.Equals(l.Format, format, StringComparison.Ordinal));
        }
    }
}
