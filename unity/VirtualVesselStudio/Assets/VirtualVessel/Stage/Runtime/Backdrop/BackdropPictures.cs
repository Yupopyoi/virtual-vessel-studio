using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Diagnostics.Logging;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// The backdrop's pictures, both the app's and the user's (Stage detailed design 7.5). Those the scenes show are read
    /// ahead, so that going to another scene does not hold the frame: drawing a sample takes about 0.4 s, and a large
    /// picture is not much faster. Owned by <see cref="StageBackdrop"/>; main thread only.
    /// </summary>
    internal sealed class BackdropPictures : IDisposable
    {
        private const string SamplePrefix = "sample:";
        private const string FilePrefix = "file:";
        private const string FileTextureName = "StageBackdropImage";

        private readonly string _folder;
        private readonly ILog _log;
        private readonly Dictionary<string, Texture2D> _pictures = new Dictionary<string, Texture2D>();
        private readonly HashSet<string> _reading = new HashSet<string>();
        private HashSet<string> _kept = new HashSet<string>();
        private bool _disposed;

        /// <param name="folder">The project's Backdrops folder.</param>
        public BackdropPictures(string folder, ILog log)
        {
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
            _log = log;
        }

        /// <summary>The reading ahead started last; for tests.</summary>
        internal Task Reading { get; private set; } = Task.CompletedTask;

        public static string SampleKey(string id) => SamplePrefix + id;

        public static string FileKey(string copyName) => FilePrefix + copyName;

        /// <summary>The picture that settings show; null when they show none, such as a video. Pure.</summary>
        public static string KeyOf(BackdropSettings settings)
        {
            return BackdropRules.ShownKind(settings) switch
            {
                BackdropKind.ImageSample => SampleKey(BackdropRules.ImageSampleOf(settings)),
                BackdropKind.Image => FileKey(settings.Image),
                _ => null,
            };
        }

        public bool Has(string key)
        {
            return _pictures.ContainsKey(key);
        }

        /// <summary>The picture, read or drawn now when it is not there yet; null when its file cannot be read.</summary>
        public Texture2D Get(string key)
        {
            if (_pictures.TryGetValue(key, out Texture2D picture))
            {
                return picture;
            }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            picture = key.StartsWith(SamplePrefix, StringComparison.Ordinal)
                ? Upload(Draw(SampleOf(key)), TextureName(key))
                : PictureFiles.Read(PathOf(key), FileTextureName);
            if (picture != null)
            {
                _pictures.Add(key, picture);
                _log?.Information($"Backdrop picture ready in {watch.Elapsed.TotalMilliseconds:F0} ms.");
            }

            return picture;
        }

        /// <summary>Takes a picture just added by the user.</summary>
        public void Add(string key, Texture2D picture)
        {
            Remove(key);
            _pictures.Add(key, picture);
        }

        public void Remove(string key)
        {
            if (_pictures.Remove(key, out Texture2D picture))
            {
                StageObjects.Destroy(picture);
            }
        }

        /// <summary>Lets go of every picture but these, and reads those not there yet, off the main thread as far as Unity lets it.</summary>
        public void Keep(IEnumerable<string> keys)
        {
            _kept = new HashSet<string>(keys);
            foreach (string gone in _pictures.Keys.Where(key => !_kept.Contains(key)).ToArray())
            {
                Remove(gone);
            }

            string[] missing = _kept.Where(key => !_pictures.ContainsKey(key) && _reading.Add(key)).ToArray();
            if (missing.Length > 0)
            {
                Reading = Task.WhenAll(Reading, ReadAsync(missing));
            }
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (Texture2D picture in _pictures.Values)
            {
                StageObjects.Destroy(picture);
            }

            _pictures.Clear();
        }

        // One after another, so that only one is made into a texture in a frame.
        private async Task ReadAsync(IReadOnlyList<string> keys)
        {
            foreach (string key in keys)
            {
                Texture2D picture = null;
                if (!_disposed && _kept.Contains(key))
                {
                    if (key.StartsWith(SamplePrefix, StringComparison.Ordinal))
                    {
                        Color32[] pixels = await Task.Run(() => Draw(SampleOf(key)));
                        picture = _disposed ? null : Upload(pixels, TextureName(key));
                    }
                    else
                    {
                        picture = await PictureFiles.ReadAsync(PathOf(key), FileTextureName);
                    }
                }

                _reading.Remove(key);
                if (picture == null)
                {
                    // Told when its scene is shown.
                    continue;
                }

                // Shown, deleted, or shut down meanwhile.
                if (_disposed || !_kept.Contains(key) || _pictures.ContainsKey(key))
                {
                    StageObjects.Destroy(picture);
                    continue;
                }

                _pictures.Add(key, picture);
            }
        }

        private static string SampleOf(string key) => key.Substring(SamplePrefix.Length);

        private static string TextureName(string key)
        {
            string id = SampleOf(key);
            return id == BackdropRules.ImageSampleIds[0] ? "StageBackdrop" : "StageBackdrop " + id;
        }

        private static Color32[] Draw(string id)
        {
            return DefaultBackdrop.Render(DefaultBackdrop.Width, DefaultBackdrop.Height, DefaultBackdrop.Palettes(id));
        }

        private static Texture2D Upload(Color32[] pixels, string name)
        {
            var texture = new Texture2D(DefaultBackdrop.Width, DefaultBackdrop.Height, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return texture;
        }

        private string PathOf(string key)
        {
            return Path.Combine(_folder, key.Substring(FilePrefix.Length));
        }
    }
}
