using System;
using System.Collections.Generic;

namespace VirtualVessel.ProjectData.Storage
{
    /// <summary>
    /// The ids of the parts of the app's data that can be reset on their own (project data detailed design 6.1; UI
    /// setup.md 19). Saved in the reset request, so they stay as they are.
    /// </summary>
    public static class AppDataPartIds
    {
        public const string Avatars = "avatars";
        public const string Motions = "motions";
        public const string Bgm = "bgm";
        public const string SoundEffects = "sound-effects";
        public const string StreamParts = "stream-parts";
        public const string Voices = "voices";
        public const string VoiceLabRecords = "voice-lab-records";
        public const string Settings = "settings";
        public const string StreamKeys = "stream-keys";
        public const string Cache = "cache";
        public const string Logs = "logs";
    }

    /// <summary>Where the app's data is, for the parts to find theirs.</summary>
    public readonly struct AppDataLocations
    {
        public AppDataLocations(string applicationData, string config, string dataRoot, IReadOnlyCollection<string> keepConfigFiles)
        {
            ApplicationData = applicationData;
            Config = config;
            DataRoot = dataRoot;
            KeepConfigFiles = keepConfigFiles ?? Array.Empty<string>();
        }

        /// <summary>%LOCALAPPDATA%\VirtualVesselStudio, with bootstrap.json and Config.</summary>
        public string ApplicationData { get; }

        public string Config { get; }

        /// <summary>The Data Root, wherever the user put it.</summary>
        public string DataRoot { get; }

        /// <summary>The Config files a reset keeps, such as another module's record of what it keeps elsewhere.</summary>
        public IReadOnlyCollection<string> KeepConfigFiles { get; }
    }

    /// <summary>
    /// One part of the app's data a reset can delete: its files and folders, and what has to change with them, such
    /// as a record that would otherwise keep built-in files from coming back. The composition defines the parts, as
    /// it knows each module's files.
    /// </summary>
    public sealed class AppDataPart
    {
        /// <param name="paths">Its files and folders; may read folders, such as to list their entries.</param>
        /// <param name="after">Run after its files are deleted, at the next start; false when it failed. May be null.</param>
        public AppDataPart(string id, Func<AppDataLocations, IEnumerable<string>> paths, Func<AppDataLocations, bool> after = null)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Paths = paths ?? (_ => Array.Empty<string>());
            After = after;
        }

        public string Id { get; }

        public Func<AppDataLocations, IEnumerable<string>> Paths { get; }

        public Func<AppDataLocations, bool> After { get; }
    }
}
