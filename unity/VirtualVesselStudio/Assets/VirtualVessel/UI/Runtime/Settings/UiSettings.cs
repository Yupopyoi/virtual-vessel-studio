using System;

namespace VirtualVessel.UI.Settings
{
    /// <summary>
    /// The UI settings as written in ui-settings.json (UI foundation detailed design 8.1).
    /// </summary>
    /// <remarks>
    /// Values are kept exactly as written, even ones this version does not know, so that such a value
    /// survives until the user changes that setting. <see cref="UiSettingsResolver"/> decides what is
    /// actually used. Property names become the camelCase JSON field names.
    /// </remarks>
    public sealed class UiSettings
    {
        public const int SchemaVersion = 1;

        public const string FileName = "ui-settings.json";

        public string Language { get; set; }

        public string Palette { get; set; } = UiSettingsResolver.DefaultPalette;

        public string Background { get; set; } = UiSettingsResolver.Dark;

        /// <summary>
        /// One of <see cref="UiSettingsResolver.UiScales"/>, or 0 for the automatic size that follows the window
        /// (<see cref="UiPanelScale.Auto"/>), the default for a new file. Added in version 1 without a step: an
        /// older version of the application reads 0 as an unknown size and uses 100%.
        /// </summary>
        public double UiScale { get; set; } = UiPanelScale.Auto;

        public string ReducedMotion { get; set; } = UiSettingsResolver.MotionSystem;

        public string FontSet { get; set; } = UiSettingsResolver.DefaultFontSet;

        public bool DeveloperMode { get; set; }

        /// <summary>
        /// Whether Voice Lab and the voice conversion show. Off unless turned on, also for a file of an earlier version: it is still being
        /// developed, and streaming does not need it (the user's decision, 2026-12-31).
        /// </summary>
        public bool VoiceLab { get; set; }

        public string LastScreen { get; set; } = UiSettingsResolver.DefaultScreen;

        /// <summary>The page last open on the settings screen, or null for the first.</summary>
        public string LastSetupPage { get; set; }

        /// <summary>Whether dragging in the stage view turns it the other way, left and right (setup.md 15.2).</summary>
        public bool StageViewInvertX { get; set; }

        /// <summary>Whether dragging in the stage view turns it the other way, up and down (setup.md 15.2).</summary>
        public bool StageViewInvertY { get; set; }

        /// <summary>Which notices show (UI foundation detailed design 7.8.1): all, warnings, or errors.</summary>
        public string NoticeLevel { get; set; } = UiSettingsResolver.NoticesAll;

        /// <summary>Whether nothing on the stream can be moved from the live screen (live.md 3).</summary>
        public bool LivePlacementLocked { get; set; }

        /// <summary>Whether the panel beside the live screen's preview is open (live.md 2).</summary>
        public bool LivePanelOpen { get; set; } = true;

        /// <summary>The settings for a first start, in <paramref name="language"/> chosen from the OS.</summary>
        public static UiSettings CreateDefault(string language)
        {
            return new UiSettings { Language = language };
        }

        public UiSettings Clone()
        {
            return (UiSettings)MemberwiseClone();
        }

        public static bool SameValues(UiSettings a, UiSettings b)
        {
            return string.Equals(a.Language, b.Language, StringComparison.Ordinal)
                && string.Equals(a.Palette, b.Palette, StringComparison.Ordinal)
                && string.Equals(a.Background, b.Background, StringComparison.Ordinal)
                && a.UiScale.Equals(b.UiScale)
                && string.Equals(a.ReducedMotion, b.ReducedMotion, StringComparison.Ordinal)
                && string.Equals(a.FontSet, b.FontSet, StringComparison.Ordinal)
                && a.DeveloperMode == b.DeveloperMode
                && a.VoiceLab == b.VoiceLab
                && string.Equals(a.LastScreen, b.LastScreen, StringComparison.Ordinal)
                && string.Equals(a.LastSetupPage, b.LastSetupPage, StringComparison.Ordinal)
                && a.StageViewInvertX == b.StageViewInvertX
                && a.StageViewInvertY == b.StageViewInvertY
                && string.Equals(a.NoticeLevel, b.NoticeLevel, StringComparison.Ordinal)
                && a.LivePlacementLocked == b.LivePlacementLocked
                && a.LivePanelOpen == b.LivePanelOpen;
        }
    }
}
