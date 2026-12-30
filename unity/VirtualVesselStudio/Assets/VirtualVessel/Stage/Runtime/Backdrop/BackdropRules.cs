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
        /// <summary>
        /// "image-sample", "video-sample", "image", or "video"; anything else reads as the picture sample. The first
        /// demo's "default" and "animated" read as the picture and moving samples.
        /// </summary>
        public string Kind { get; set; }

        /// <summary>The copy of the picture in the project's Backdrops folder, by its file name there.</summary>
        public string Image { get; set; }

        /// <summary>The picture's file name as the user chose it, to show.</summary>
        public string ImageName { get; set; }

        public string Video { get; set; }

        public string VideoName { get; set; }

        /// <summary>The picture sample's id; null for the first.</summary>
        public string ImageSample { get; set; }

        /// <summary>The moving sample's id; null for the first.</summary>
        public string VideoSample { get; set; }

        /// <summary>The moving sample's id as the first demo wrote it; read when <see cref="VideoSample"/> is not set.</summary>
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

        /// <summary>The picture samples, by their colors (<see cref="DefaultBackdrop.Palettes"/>); the first is the default.</summary>
        public static IReadOnlyList<string> ImageSampleIds { get; } = new[] { "night", "sunset", "pastel" };

        /// <summary>The moving samples, by the shaders in Resources/Backdrops (the first is the one shown first).</summary>
        public static IReadOnlyList<string> VideoSampleIds { get; } = new[] { "aurora", "stars", "bokeh" };

        /// <summary>The samples of a kind; none for the kinds the user adds files to.</summary>
        public static IReadOnlyList<string> SampleIds(BackdropKind kind)
        {
            return kind switch
            {
                BackdropKind.ImageSample => ImageSampleIds,
                BackdropKind.VideoSample => VideoSampleIds,
                _ => Array.Empty<string>(),
            };
        }

        /// <summary>The shader of a moving sample in Resources.</summary>
        public static string ShaderPathOf(string videoSampleId)
        {
            string name = SampleOrFirst(BackdropKind.VideoSample, videoSampleId) switch
            {
                "stars" => "Stars",
                "bokeh" => "Bokeh",
                _ => "Aurora",
            };
            return "Backdrops/" + name;
        }

        /// <summary>The id if it is one of the kind's samples, else its first sample.</summary>
        public static string SampleOrFirst(BackdropKind kind, string id)
        {
            IReadOnlyList<string> ids = SampleIds(kind);
            return ids.Contains(id) ? id : ids.FirstOrDefault();
        }

        /// <summary>The picture sample the settings choose.</summary>
        public static string ImageSampleOf(BackdropSettings settings)
        {
            return SampleOrFirst(BackdropKind.ImageSample, settings?.ImageSample);
        }

        /// <summary>The moving sample the settings choose; the first demo's id when there is no newer one.</summary>
        public static string VideoSampleOf(BackdropSettings settings)
        {
            return SampleOrFirst(BackdropKind.VideoSample, settings?.VideoSample ?? settings?.Animated);
        }

        public static string KindId(BackdropKind kind)
        {
            return kind switch
            {
                BackdropKind.Image => "image",
                BackdropKind.Video => "video",
                BackdropKind.VideoSample => "video-sample",
                _ => "image-sample",
            };
        }

        public static BackdropKind KindOf(string id)
        {
            return id switch
            {
                "image" => BackdropKind.Image,
                "video" => BackdropKind.Video,
                "video-sample" or "animated" => BackdropKind.VideoSample,
                _ => BackdropKind.ImageSample,
            };
        }

        /// <summary>Whether the user adds a file for the kind (a picture or a video), rather than choosing a sample.</summary>
        public static bool HasFile(BackdropKind kind)
        {
            return kind == BackdropKind.Image || kind == BackdropKind.Video;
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

        /// <summary>The kind to show: the saved one, else the picture sample; a picture or video without its file shows the picture sample.</summary>
        public static BackdropKind ShownKind(BackdropSettings settings)
        {
            BackdropKind kind = KindOf(settings?.Kind);
            return kind switch
            {
                BackdropKind.Image when !IsCopyName(settings.Image) => BackdropKind.ImageSample,
                BackdropKind.Video when !IsCopyName(settings.Video) => BackdropKind.ImageSample,
                _ => kind,
            };
        }

        /// <summary>The settings with a sample of a sample kind chosen and shown.</summary>
        public static BackdropSettings WithSample(BackdropSettings settings, BackdropKind kind, string id)
        {
            BackdropSettings next = WithKind(settings, kind);
            if (kind == BackdropKind.ImageSample)
            {
                next.ImageSample = id;
            }
            else if (kind == BackdropKind.VideoSample)
            {
                next.VideoSample = id;
                next.Animated = null;
            }

            return next;
        }

        /// <summary>
        /// The settings without a kind's file; when that kind was chosen, the picture sample is chosen instead, so
        /// the choice never names a file that is gone.
        /// </summary>
        public static BackdropSettings WithoutFile(BackdropSettings settings, BackdropKind kind)
        {
            BackdropSettings next = settings?.Clone() ?? new BackdropSettings();
            if (kind == BackdropKind.Image)
            {
                next.Image = null;
                next.ImageName = null;
            }
            else if (kind == BackdropKind.Video)
            {
                next.Video = null;
                next.VideoName = null;
            }

            if (KindOf(next.Kind) == kind)
            {
                next.Kind = KindId(BackdropKind.ImageSample);
            }

            return next;
        }

        /// <summary>
        /// The copies in the Backdrops folder the settings no longer name: ones whose deleting failed while a video
        /// still had them open. Only names the app gives copies are listed, so nothing else in the folder is touched.
        /// </summary>
        public static IReadOnlyList<string> Orphans(BackdropSettings settings, IEnumerable<string> fileNames)
        {
            string image = CopyOf(settings, BackdropKind.Image);
            string video = CopyOf(settings, BackdropKind.Video);
            return fileNames
                .Where(name => IsCopyName(name) && IsAppCopy(name) && name != image && name != video)
                .ToList();
        }

        // A name CopyName gives: the kind, a dash, 32 hex digits, and an extension.
        private static bool IsAppCopy(string name)
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            int dash = stem.IndexOf('-');
            if (dash < 0)
            {
                return false;
            }

            string kind = stem.Substring(0, dash);
            string id = stem.Substring(dash + 1);
            return (kind == KindId(BackdropKind.Image) || kind == KindId(BackdropKind.Video)) && Guid.TryParseExact(id, "N", out _);
        }

        /// <summary>The copy of a kind's file in the Backdrops folder, by its file name there; null for none.</summary>
        public static string CopyOf(BackdropSettings settings, BackdropKind kind)
        {
            string name = kind switch
            {
                BackdropKind.Image => settings?.Image,
                BackdropKind.Video => settings?.Video,
                _ => null,
            };
            return IsCopyName(name) ? name : null;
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
