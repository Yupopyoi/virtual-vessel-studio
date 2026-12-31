using System;
using System.IO;
using System.Text;

namespace VirtualVessel.Video.Recording
{
    /// <summary>
    /// A file that exists only while a recording runs and holds its path, so the next start finds the recording that a
    /// crash or a power cut left (recording detailed design 8.3).
    /// </summary>
    public sealed class RecordingMarker
    {
        public const string FileName = "recording.lock";

        private readonly string _path;
        private readonly object _lock = new object();

        public RecordingMarker(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("Marker directory must not be empty.", nameof(directory));
            }

            _path = Path.Combine(directory, FileName);
        }

        /// <summary>The recording that was not ended; null when there is none or the marker cannot be read.</summary>
        public string Read()
        {
            lock (_lock)
            {
                try
                {
                    return File.Exists(_path) ? Parse(File.ReadAllText(_path, Encoding.UTF8)) : null;
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    return null;
                }
            }
        }

        /// <summary>Notes the recording at <paramref name="recording"/>, on the disk itself, as it is for a power cut too.</summary>
        public void Write(string recording)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(recording);
            lock (_lock)
            {
                using var file = new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.Read);
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
        }

        /// <summary>Forgets <paramref name="recording"/>; a marker that names another one by now stays.</summary>
        public void Delete(string recording)
        {
            lock (_lock)
            {
                if (string.Equals(Read(), recording, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(_path);
                }
            }
        }

        /// <summary>The path in a marker; null for anything but a whole path of an MP4, as a power cut can leave zeros. Pure.</summary>
        internal static string Parse(string text)
        {
            string path = text?.Trim();
            bool usable = !string.IsNullOrEmpty(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(path) &&
                path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase);
            return usable ? path : null;
        }
    }
}
