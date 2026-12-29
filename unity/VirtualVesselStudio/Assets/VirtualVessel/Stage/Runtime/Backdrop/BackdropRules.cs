using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace VirtualVessel.Stage
{
    /// <summary>The backdrop as written in stage-settings.json (Stage detailed design 6.3); null until changed.</summary>
    public sealed class BackdropSettings
    {
        /// <summary>"default", "image", "video", or "animated"; anything else reads as the default.</summary>
        public string Kind { get; set; }

        /// <summary>The copy of the picture in the project's Backdrops folder, by its file name there.</summary>
        public string Image { get; set; }

        /// <summary>The picture's file name as the user chose it, to show.</summary>
        public string ImageName { get; set; }

        public string Video { get; set; }

        public string VideoName { get; set; }

        /// <summary>The moving picture's id; null for the first.</summary>
        public string Animated { get; set; }

        public BackdropSettings Clone()
        {
            return (BackdropSettings)MemberwiseClone();
        }
    }

    /// <summary>The rules of the backdrop (Stage detailed design 7.5). Pure.</summary>
    public static class BackdropRules
    {
        /// <summary>The folder in the project's folder that keeps the copies of the files.</summary>
        public const string Folder = "Backdrops";

        /// <summary>Pictures are read whole into memory, so they are kept to this size.</summary>
        public const long MaxImageBytes = 64L * 1024 * 1024;

        /// <summary>Videos are copied, so a size that would take long to copy is refused.</summary>
        public const long MaxVideoBytes = 2L * 1024 * 1024 * 1024;

        /// <summary>What Unity's ImageConversion reads.</summary>
        public static IReadOnlyList<string> ImageExtensions { get; } = new[] { ".png", ".jpg", ".jpeg" };

        /// <summary>What Unity's VideoPlayer plays on Windows without extra codecs.</summary>
        public static IReadOnlyList<string> VideoExtensions { get; } = new[] { ".mp4", ".webm", ".mov" };

        /// <summary>The moving pictures, by the shaders in Resources/Backdrops (the first is the one shown first).</summary>
        public static IReadOnlyList<string> AnimatedIds { get; } = new[] { "aurora", "stars", "bokeh" };

        /// <summary>The shader of a moving picture in Resources.</summary>
        public static string ShaderPathOf(string animatedId)
        {
            string name = AnimatedIdOrFirst(animatedId) switch
            {
                "stars" => "Stars",
                "bokeh" => "Bokeh",
                _ => "Aurora",
            };
            return "Backdrops/" + name;
        }

        public static string AnimatedIdOrFirst(string id)
        {
            return AnimatedIds.Contains(id) ? id : AnimatedIds[0];
        }

        public static string KindId(BackdropKind kind)
        {
            return kind switch
            {
                BackdropKind.Image => "image",
                BackdropKind.Video => "video",
                BackdropKind.Animated => "animated",
                _ => "default",
            };
        }

        public static BackdropKind KindOf(string id)
        {
            return id switch
            {
                "image" => BackdropKind.Image,
                "video" => BackdropKind.Video,
                "animated" => BackdropKind.Animated,
                _ => BackdropKind.Default,
            };
        }

        /// <summary>Whether a path's extension is one of a kind's files; only pictures and videos have files.</summary>
        public static bool Accepts(BackdropKind kind, string path)
        {
            string extension = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
            return kind switch
            {
                BackdropKind.Image => ImageExtensions.Contains(extension),
                BackdropKind.Video => VideoExtensions.Contains(extension),
                _ => false,
            };
        }

        public static long MaxBytes(BackdropKind kind)
        {
            return kind == BackdropKind.Video ? MaxVideoBytes : MaxImageBytes;
        }

        /// <summary>A new name for a copy: the kind, a fresh id, and the file's own extension.</summary>
        public static string CopyName(BackdropKind kind, string sourcePath, Guid id)
        {
            return KindId(kind) + "-" + id.ToString("N") + Path.GetExtension(sourcePath).ToLowerInvariant();
        }

        /// <summary>
        /// Whether a name in the file names a copy in the Backdrops folder and nothing else: a hand-edited
        /// file must not point the app at other files.
        /// </summary>
        public static bool IsCopyName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && Path.GetFileName(name) == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name != "." && name != "..";
        }

        /// <summary>The kind to show: the saved one, else the default; a picture or video without its file shows the default.</summary>
        public static BackdropKind ShownKind(BackdropSettings settings)
        {
            BackdropKind kind = KindOf(settings?.Kind);
            return kind switch
            {
                BackdropKind.Image when !IsCopyName(settings.Image) => BackdropKind.Default,
                BackdropKind.Video when !IsCopyName(settings.Video) => BackdropKind.Default,
                _ => kind,
            };
        }

        /// <summary>The settings with a kind chosen; the files are kept, so going back to them needs no new copy.</summary>
        public static BackdropSettings WithKind(BackdropSettings settings, BackdropKind kind)
        {
            BackdropSettings next = settings?.Clone() ?? new BackdropSettings();
            next.Kind = KindId(kind);
            return next;
        }

        /// <summary>The settings with a new copy of a kind's file, which is shown.</summary>
        public static BackdropSettings WithFile(BackdropSettings settings, BackdropKind kind, string copyName, string shownName)
        {
            BackdropSettings next = WithKind(settings, kind);
            if (kind == BackdropKind.Image)
            {
                next.Image = copyName;
                next.ImageName = shownName;
            }
            else if (kind == BackdropKind.Video)
            {
                next.Video = copyName;
                next.VideoName = shownName;
            }

            return next;
        }

        /// <summary>
        /// The texture scale and offset (_MainTex_ST) that fill a quad of <paramref name="quadAspect"/> with a picture
        /// of <paramref name="pictureAspect"/>, cutting off what is beyond it, centered (as CSS's "cover").
        /// </summary>
        public static Vector4 Cover(float pictureAspect, float quadAspect)
        {
            if (pictureAspect <= 0f || quadAspect <= 0f || float.IsNaN(pictureAspect) || float.IsNaN(quadAspect))
            {
                return new Vector4(1f, 1f, 0f, 0f);
            }

            // A wider picture shows a middle band of its width; a taller one, a middle band of its height.
            if (pictureAspect > quadAspect)
            {
                float width = quadAspect / pictureAspect;
                return new Vector4(width, 1f, (1f - width) * 0.5f, 0f);
            }

            float height = pictureAspect / quadAspect;
            return new Vector4(1f, height, 0f, (1f - height) * 0.5f);
        }
    }
}
