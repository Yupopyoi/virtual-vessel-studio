using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.DataRoot;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.Voice.Models;

namespace VirtualVessel.Application.Startup
{
    /// <summary>
    /// The parts of the app's data a reset can delete, each on its own for tests (user's request, 2026-12-30; project
    /// data detailed design 6.1). Here, as only the composition knows every module's files. Voice Lab's environment, the
    /// shared voice models it places, and the voice prototype's folders are not in any part: they go with the
    /// environment, which has its own row, or are a developer's.
    /// </summary>
    internal static class AppDataParts
    {
        /// <param name="builtInAudioFolder">The built-in BGM and sound effects' folder, for them to come back.</param>
        /// <param name="removeStreamKeys">Removes this app's stream keys; null leaves them, as in tests.</param>
        public static IReadOnlyList<AppDataPart> Create(string builtInAudioFolder, ISystemClock clock, Func<bool> removeStreamKeys)
        {
            return new[]
            {
                new AppDataPart(AppDataPartIds.Avatars, at => new[] { In(at, DataRootDirectory.Avatars) }),
                new AppDataPart(AppDataPartIds.Motions, at => new[] { In(at, DataRootDirectory.Motions) }),
                new AppDataPart(
                    AppDataPartIds.Bgm,
                    at => new[] { AudioClipLibrary.FolderOf(In(at, DataRootDirectory.Audio), AudioClipKind.Bgm) },
                    at => BuiltInAudioClips.ForgetAdded(builtInAudioFolder, In(at, DataRootDirectory.Audio), AudioClipKind.Bgm, clock)),
                new AppDataPart(
                    AppDataPartIds.SoundEffects,
                    at => new[] { AudioClipLibrary.FolderOf(In(at, DataRootDirectory.Audio), AudioClipKind.SoundEffect) },
                    at => BuiltInAudioClips.ForgetAdded(builtInAudioFolder, In(at, DataRootDirectory.Audio), AudioClipKind.SoundEffect, clock)),
                new AppDataPart(AppDataPartIds.Voices, RegisteredVoices),
                new AppDataPart(AppDataPartIds.VoiceLabRecords, at => new[] { In(at, DataRootDirectory.VoiceLab) }),
                new AppDataPart(AppDataPartIds.Settings, Settings),
                new AppDataPart(AppDataPartIds.StreamKeys, _ => Array.Empty<string>(), _ => removeStreamKeys == null || removeStreamKeys()),
                new AppDataPart(AppDataPartIds.Cache, at => new[] { In(at, DataRootDirectory.Cache) }),
                new AppDataPart(AppDataPartIds.Logs, at => new[] { In(at, DataRootDirectory.Logs) }),
            };
        }

        private static string In(AppDataLocations at, DataRootDirectory folder)
        {
            return Path.Combine(at.DataRoot, folder.ToString());
        }

        // Only the registered voices: the shared models and the prototype's folders live beside them.
        private static IEnumerable<string> RegisteredVoices(AppDataLocations at)
        {
            string folder = In(at, DataRootDirectory.VoiceModels);
            return Directory.Exists(folder)
                ? Directory.EnumerateDirectories(folder, VoiceModelStore.IdPrefix + "*").ToList()
                : Enumerable.Empty<string>();
        }

        // The settings files and the profiles and projects that hold the rest of the settings. Not bootstrap.json: a
        // Data Root the user moved stays where it is, or what the other parts keep there would be lost to the app.
        private static IEnumerable<string> Settings(AppDataLocations at)
        {
            IEnumerable<string> config = Directory.Exists(at.Config)
                ? Directory.EnumerateFileSystemEntries(at.Config).Where(entry => AppDataReset.IsDeletedConfig(entry, at.KeepConfigFiles)).ToList()
                : Enumerable.Empty<string>();
            return config.Concat(new[] { In(at, DataRootDirectory.Profiles), In(at, DataRootDirectory.Projects) });
        }
    }
}
