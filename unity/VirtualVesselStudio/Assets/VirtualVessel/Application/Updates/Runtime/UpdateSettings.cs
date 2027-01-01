using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Application.Updates
{
    /// <summary>The user's choices about updates, as written in update-settings.json in the application's settings folder.</summary>
    public sealed class UpdateSettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "update-settings.json";

        /// <summary>Whether the application looks for a new version by itself.</summary>
        public bool CheckAutomatically { get; set; } = true;

        /// <summary>The version the user does not want to be told about; null for none.</summary>
        public string SkippedVersion { get; set; }

        /// <summary>Creates the store of update-settings.json in <paramref name="directory"/>, the application's settings folder.</summary>
        public static ConfigFileStore<UpdateSettings> CreateStore(string directory, ISystemClock clock)
        {
            return new ConfigFileStore<UpdateSettings>(directory, FileName, SchemaVersion, () => new UpdateSettings(), clock);
        }

        public UpdateSettings Clone()
        {
            return (UpdateSettings)MemberwiseClone();
        }
    }
}
