using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Updates;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the application's updates (docs/&lt;lang&gt;/ui/screens/setup.md 21).</summary>
    [StringKeys]
    public static class AppUpdateStrings
    {
        public const string Title = "setup.update.title";
        public const string Version = "setup.update.version";
        public const string Automatic = "setup.update.automatic";
        public const string AutomaticHelp = "setup.update.automatic.help";
        public const string Check = "setup.update.check";
        public const string Update = "setup.update.update";
        public const string Skip = "setup.update.skip";
        public const string SkipTip = "setup.update.skip.tip";
        public const string StateNone = "setup.update.state.none";
        public const string StateChecking = "setup.update.state.checking";
        public const string StateLatest = "setup.update.state.latest";
        public const string StateAvailable = "setup.update.state.available";
        public const string StateLive = "setup.update.state.live";
        public const string StateDownloading = "setup.update.state.downloading";
        public const string StateWaiting = "setup.update.state.waiting";
        public const string StateRestarting = "setup.update.state.restarting";
        public const string ProblemConnection = "setup.update.problem.connection";
        public const string ProblemNotTrusted = "setup.update.problem.not-trusted";
        public const string ProblemFolder = "setup.update.problem.folder";
        public const string ProblemDiskSpace = "setup.update.problem.disk-space";
        public const string ProblemUnexpected = "setup.update.problem.unexpected";
        public const string Confirm = "setup.update.confirm";
        public const string ConfirmBody = "setup.update.confirm.body";
        public const string ConfirmPageBody = "setup.update.confirm.page.body";
        public const string ConfirmPageButton = "setup.update.confirm.page.button";
        public const string Live = "notice.update.live";
        public const string LiveBody = "notice.update.live.body";
    }

    /// <summary>What the button of the updates' Card does now.</summary>
    public enum AppUpdateAction
    {
        None,
        Check,
        Update,
        Cancel,
    }

    /// <summary>What the updates' Card and notices say about a status. Pure.</summary>
    public static class AppUpdateView
    {
        public static AppUpdateAction ActionOf(AppUpdateStatus status)
        {
            switch (status.State)
            {
                case AppUpdateState.Checking:
                case AppUpdateState.Restarting:
                    return AppUpdateAction.None;
                case AppUpdateState.Downloading:
                case AppUpdateState.Waiting:
                    return AppUpdateAction.Cancel;
                default:
                    return status.Release != null ? AppUpdateAction.Update : AppUpdateAction.Check;
            }
        }

        public static string ButtonKeyOf(AppUpdateAction action)
        {
            return action switch
            {
                AppUpdateAction.Update => AppUpdateStrings.Update,
                AppUpdateAction.Cancel => CommonStrings.Cancel,
                _ => AppUpdateStrings.Check,
            };
        }

        /// <param name="live">Whether a stream or a recording runs, so that the version found has to wait.</param>
        public static string StateKeyOf(AppUpdateStatus status, bool live)
        {
            switch (status.State)
            {
                case AppUpdateState.Checking:
                    return AppUpdateStrings.StateChecking;
                case AppUpdateState.UpToDate:
                    return AppUpdateStrings.StateLatest;
                case AppUpdateState.Downloading:
                    return AppUpdateStrings.StateDownloading;
                case AppUpdateState.Waiting:
                    return AppUpdateStrings.StateWaiting;
                case AppUpdateState.Restarting:
                    return AppUpdateStrings.StateRestarting;
                default:
                    return status.Release == null ? AppUpdateStrings.StateNone : live ? AppUpdateStrings.StateLive : AppUpdateStrings.StateAvailable;
            }
        }

        public static (string Name, object Value)[] ArgsOf(AppUpdateStatus status, ReleaseVersion current)
        {
            return new (string, object)[]
            {
                ("current", current.ToString()),
                ("version", status.Release?.Version.ToString() ?? string.Empty),
                ("percent", (int)Math.Round(status.Fraction * 100)),
            };
        }

        /// <summary>The problem's text, which says what to do; null for none.</summary>
        public static string ProblemKeyOf(AppUpdateProblem problem)
        {
            return problem switch
            {
                AppUpdateProblem.None => null,
                AppUpdateProblem.Connection => AppUpdateStrings.ProblemConnection,
                AppUpdateProblem.NotTrusted => AppUpdateStrings.ProblemNotTrusted,
                AppUpdateProblem.Folder => AppUpdateStrings.ProblemFolder,
                AppUpdateProblem.DiskSpace => AppUpdateStrings.ProblemDiskSpace,
                _ => AppUpdateStrings.ProblemUnexpected,
            };
        }

        /// <summary>
        /// Whether the release's page is offered rather than the update: a copy that cannot replace itself, or whose
        /// folder just turned out not to allow it.
        /// </summary>
        public static bool OffersPage(AppUpdateStatus status, bool canInstall)
        {
            return !canInstall || (status.State == AppUpdateState.Failed && status.Problem == AppUpdateProblem.Folder);
        }
    }

    /// <summary>Asks before an update: what is new, and that the application closes and opens again.</summary>
    public static class AppUpdateDialog
    {
        public const string HighlightClass = "vv-app-update__highlight";

        private const string JapaneseCode = "ja";

        /// <param name="notices">Says why nothing is asked during a stream or a recording.</param>
        public static async Task AskAsync(IAppUpdates updates, IDialogService dialogs, ILocalizer localizer, INotificationService notices)
        {
            AppUpdateStatus status = updates.Status;
            if (dialogs == null || AppUpdateView.ActionOf(status) != AppUpdateAction.Update)
            {
                return;
            }

            if (updates.IsLive)
            {
                TellLive(notices);
                return;
            }

            bool page = AppUpdateView.OffersPage(status, updates.CanInstall(status.Release));
            bool confirmed = await dialogs.ConfirmAsync(
                AppUpdateStrings.Confirm,
                page ? AppUpdateStrings.ConfirmPageBody : AppUpdateStrings.ConfirmBody,
                page ? AppUpdateStrings.ConfirmPageButton : AppUpdateStrings.Update,
                details: Highlights(ReleaseHighlights.Of(status.Release.Notes, localizer?.Locale.Code == JapaneseCode)),
                bodyArgs: AppUpdateView.ArgsOf(status, updates.Current));
            if (!confirmed)
            {
                return;
            }

            if (page)
            {
                updates.OpenPage();
            }
            else if (updates.IsLive)
            {
                // Begun while the question was open, as with a shortcut.
                TellLive(notices);
            }
            else
            {
                updates.Install();
            }
        }

        private static void TellLive(INotificationService notices)
        {
            notices?.Show(NoticeKind.Info, NoticeText.Of(AppUpdateStrings.Live), NoticeText.Of(AppUpdateStrings.LiveBody), always: true);
        }

        private static VisualElement Highlights(IReadOnlyList<string> items)
        {
            if (items.Count == 0)
            {
                return null;
            }

            var list = new ScrollView();
            foreach (string item in items)
            {
                // Written on GitHub and not signed, so never read as Rich Text.
                Label line = QuietText.Of(new Label { enableRichText = false, parseEscapeSequences = false, text = "・" + item });
                line.AddToClassList(HighlightClass);
                line.AddToClassList("vv-text-body");
                list.Add(line);
            }

            return list;
        }
    }

    /// <summary>
    /// The application's own version and updates, on the app page (app update detailed design 8): the version, what the
    /// update is doing, one button for what can be done now, and whether new versions are looked for by themselves.
    /// </summary>
    /// <remarks>The status changes on other threads and has no events, so it is read while the Card is on the screen.</remarks>
    public sealed class AppUpdateCard : Card
    {
        public const string ButtonsClass = "vv-app-update__buttons";

        public const string ProblemClass = "vv-app-update__problem";

        private const long IntervalMs = 250;

        private readonly IAppUpdates _updates;
        private readonly KeyedText _state;
        private AppUpdateStatus _shown;
        private bool _shownSkipped;
        private bool _shownLive;

        public AppUpdateCard(IAppUpdates updates)
            : base(AppUpdateStrings.Title)
        {
            _updates = updates ?? throw new ArgumentNullException(nameof(updates));
            SettingRow version = Ui.SettingRow(AppUpdateStrings.Version);
            StateLabel = VoiceLabScreen.PlainNote();
            _state = new KeyedText(StateLabel, value => StateLabel.text = value);
            version.TextArea.Add(StateLabel);
            Problem = Ui.Chip(StatusKind.Error, null);
            Problem.AddToClassList(ProblemClass);
            version.TextArea.Add(Problem);

            var buttons = new VisualElement();
            buttons.AddToClassList(ButtonsClass);
            SkipButton = Ui.Button(AppUpdateStrings.Skip);
            SkipButton.TooltipKey = AppUpdateStrings.SkipTip;
            SkipButton.clicked += () =>
            {
                _updates.Skip();
                Show();
            };
            buttons.Add(SkipButton);
            Button = Ui.Button(AppUpdateStrings.Check);
            Button.clicked += Act;
            buttons.Add(Button);
            version.Add(buttons);
            Add(version);

            Automatic = new SwitchToggle();
            Automatic.SetValueWithoutNotify(updates.CheckAutomatically);
            Automatic.RegisterValueChangedCallback(evt => _updates.CheckAutomatically = evt.newValue);
            Add(Ui.ControlRow(AppUpdateStrings.Automatic, Automatic, helpKey: AppUpdateStrings.AutomaticHelp));

            Show();
            PanelLifetime.WhileAttached(this, _ =>
            {
                IVisualElementScheduledItem look = schedule.Execute(Show).Every(IntervalMs);
                return new DisposeAction(look.Pause);
            });
        }

        public Label StateLabel { get; }

        public StatusChip Problem { get; }

        /// <summary>Looks for a new version, updates, or cancels, whichever can be done now.</summary>
        public ActionButton Button { get; }

        public ActionButton SkipButton { get; }

        public SwitchToggle Automatic { get; }

        /// <summary>Shows the status if it changed; the timer calls it, and so can tests.</summary>
        public void Show()
        {
            AppUpdateStatus status = _updates.Status;
            bool skipped = _updates.IsSkipped;
            bool live = _updates.IsLive;
            if (ReferenceEquals(status, _shown) && skipped == _shownSkipped && live == _shownLive)
            {
                return;
            }

            _shown = status;
            _shownSkipped = skipped;
            _shownLive = live;
            _state.Key = AppUpdateView.StateKeyOf(status, live);
            _state.Args = AppUpdateView.ArgsOf(status, _updates.Current);
            Problem.TextKey = AppUpdateView.ProblemKeyOf(status.Problem);
            Problem.style.display = status.State == AppUpdateState.Failed ? DisplayStyle.Flex : DisplayStyle.None;
            AppUpdateAction action = AppUpdateView.ActionOf(status);
            Button.TextKey = AppUpdateView.ButtonKeyOf(action);
            Button.Variant = action == AppUpdateAction.Update ? ButtonVariant.Primary : ButtonVariant.Secondary;
            Button.SetEnabled(action != AppUpdateAction.None && !(live && action == AppUpdateAction.Update));
            SkipButton.style.display = action == AppUpdateAction.Update && !skipped ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private async void Act()
        {
            switch (AppUpdateView.ActionOf(_updates.Status))
            {
                case AppUpdateAction.Check:
                    _updates.Check();
                    break;
                case AppUpdateAction.Cancel:
                    _updates.Cancel();
                    break;
                case AppUpdateAction.Update:
                    UiServices services = UiServices.Find(this);
                    await AppUpdateDialog.AskAsync(_updates, services?.Dialogs, services?.Localizer, services?.Notices);
                    break;
            }

            Show();
        }
    }
}
