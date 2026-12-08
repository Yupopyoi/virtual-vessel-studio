// Only in the Unity Editor, with the component gallery (UI foundation detailed design 7.7).
#if UNITY_EDITOR
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the component gallery (UI foundation detailed design 7.7).</summary>
    [StringKeys]
    public static class GalleryStrings
    {
        public const string Nav = "nav.gallery";
        public const string NavTip = "tip.nav.gallery";

        public const string Buttons = "gallery.buttons";
        public const string Tooltips = "gallery.tooltips";
        public const string Toggles = "gallery.toggles";
        public const string Status = "gallery.status";
        public const string Fields = "gallery.fields";
        public const string Tabs = "gallery.tabs";
        public const string Notices = "gallery.notices";
        public const string Dialog = "gallery.dialog";
        public const string Menu = "gallery.menu";
        public const string Table = "gallery.table";

        /// <summary>Says that the samples change nothing.</summary>
        public const string Note = "gallery.note";

        public const string Primary = "gallery.primary";
        public const string Secondary = "gallery.secondary";
        public const string Danger = "gallery.danger";
        public const string Disabled = "gallery.disabled";
        public const string DisabledReason = "gallery.disabled-reason";
        public const string PointHere = "gallery.point-here";
        public const string TooltipNote = "gallery.tooltip-note";
        public const string SampleTip = "tip.gallery.sample";
        public const string ConvertVoice = "gallery.convert-voice";
        public const string MicTip = "tip.gallery.mic";
        public const string FullscreenTip = "tip.gallery.fullscreen";
        public const string Idle = "gallery.idle";
        public const string Live = "gallery.live";
        public const string Good = "gallery.good";
        public const string Unstable = "gallery.unstable";
        public const string Disconnected = "gallery.disconnected";
        public const string Title = "gallery.title";
        public const string TitlePlaceholder = "gallery.title-placeholder";
        public const string TitleError = "gallery.title-error";
        public const string SampleRate = "gallery.sample-rate";
        public const string Microphone = "gallery.microphone";
        public const string Pitch = "gallery.pitch";
        public const string TabAvatar = "gallery.tab.avatar";
        public const string TabVoice = "gallery.tab.voice";
        public const string TabStage = "gallery.tab.stage";
        public const string Noise = "gallery.noise";
        public const string NoiseDescription = "gallery.noise-description";
        public const string NoiseHelp = "gallery.noise-help";
        public const string Weak = "gallery.weak";
        public const string Strong = "gallery.strong";
        public const string ShowInfo = "gallery.show-info";
        public const string ShowSuccess = "gallery.show-success";
        public const string ShowWarning = "gallery.show-warning";
        public const string ShowError = "gallery.show-error";
        public const string ShowProgress = "gallery.show-progress";
        public const string NoticeTitle = "gallery.notice-title";
        public const string NoticeBody = "gallery.notice-body";
        public const string Training = "gallery.training";
        public const string OpenDialog = "gallery.open-dialog";
        public const string OpenDanger = "gallery.open-danger";
        public const string DialogTitle = "gallery.dialog-title";
        public const string DialogBody = "gallery.dialog-body";
        public const string DialogConfirm = "gallery.dialog-confirm";
        public const string OpenMenu = "gallery.open-menu";
        public const string Steps = "gallery.steps";
        public const string StepBase = "gallery.step-base";
        public const string StepTone = "gallery.step-tone";
        public const string StepBuild = "gallery.step-build";
    }
}
#endif
