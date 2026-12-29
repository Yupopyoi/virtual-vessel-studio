using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Notifications;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Registering an avatar from a model file or the shipped sample, after its terms are confirmed (setup.md 5.5):
    /// the buttons and what they do, shared by the registration Card and the quick settings (setup.md 16.2), so an
    /// avatar is added where the user is (user's request, 2026-12-29).
    /// </summary>
    public sealed class AvatarRegistering
    {
        private readonly IAvatarService _avatars;
        private readonly IFileDialog _files;
        private readonly string _sample;
        private readonly AvatarOperations _operations;
        private UiServices _services;

        /// <param name="files">The file screen; null disables registering a file.</param>
        /// <param name="sample">The sample model shipped with the application; null hides "Use the sample avatar".</param>
        /// <param name="operations">Runs avatar operations one at a time with the screen's other Cards.</param>
        /// <param name="fileVariant">The file button's look: Primary on the registration tab, Secondary where the page has its own Primary.</param>
        public AvatarRegistering(IAvatarService avatars, IFileDialog files, string sample, AvatarOperations operations, ButtonVariant fileVariant)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            _files = files;
            _sample = sample;
            _operations = operations ?? throw new ArgumentNullException(nameof(operations));

            FileButton = Ui.Button(AvatarStrings.RegisterButton, fileVariant);
            FileButton.clicked += () => _ = RegisterAsync(PickFileAsync);
            FileButton.SetEnabled(files != null);

            // Registers the shipped sample without the file screen; its terms are confirmed as for any model.
            SampleButton = Ui.Button(AvatarStrings.SampleButton).WithTooltip(AvatarStrings.SampleHelp);
            SampleButton.clicked += () => _ = RegisterAsync(PickSampleAsync);
            SampleButton.style.display = sample == null ? DisplayStyle.None : DisplayStyle.Flex;

            // One above the other: side by side they overflowed the 260px control (user's report, 2026-11-22).
            Buttons = new VisualElement();
            Buttons.AddToClassList(AvatarRegistrationCard.RegisterButtonsClass);
            Buttons.Add(FileButton);
            Buttons.Add(SampleButton);
        }

        public ActionButton FileButton { get; }

        /// <summary>"Use the sample avatar"; hidden when the application has no sample.</summary>
        public ActionButton SampleButton { get; }

        /// <summary>Both buttons, for a row's control.</summary>
        public VisualElement Buttons { get; }

        /// <summary>The panel's services, for the dialogs and notices; set when the owner is attached.</summary>
        public void Attach(UiServices services)
        {
            _services = services;
        }

        /// <summary>Enables the buttons while no other avatar operation runs and no avatar is loading.</summary>
        public void Show()
        {
            bool free = !_operations.Busy && _avatars.State.Value != AvatarState.Loading;
            FileButton.SetEnabled(_files != null && free);
            SampleButton.SetEnabled(_sample != null && free);
        }

        private ILocalizer Localizer => _services?.Localizer;

        private Task<string> PickFileAsync()
        {
            var options = new FileDialogOptions
            {
                Title = Localizer?.Get(AvatarStrings.FileTitle),
                Filters = new[] { new FileFilter(Localizer?.Get(AvatarStrings.FileFilter) ?? "VRM", _avatars.Extensions) },
            };
            return _files.OpenAsync(options);
        }

        private Task<string> PickSampleAsync()
        {
            return Task.FromResult(_sample);
        }

        private Task RegisterAsync(Func<Task<string>> pick)
        {
            return _operations.RunAsync(async () =>
            {
                string path = await pick();
                if (path == null)
                {
                    return;
                }

                AvatarImportResult result = await _avatars.ImportAsync(path, ConfirmAsync, CancellationToken.None, ChooseAsync);
                if (result.Imported)
                {
                    // The avatar's name is the author's and is shown as written.
                    _services?.Notices?.Show(NoticeKind.Success, new NoticeText(AppNoticeRules.AvatarRegistered, ("name", result.Entry.Profile.DisplayName)), null);
                }
                else if (!result.Declined)
                {
                    _services?.ShowFailure?.Invoke(AvatarCard.ProblemKeyOf(result.Problem) ?? AvatarStrings.ProblemLoadFailed);
                }
            }, _services);
        }

        private async Task<bool> ConfirmAsync(AvatarModelInfo info)
        {
            if (_services?.Dialogs == null)
            {
                return true;
            }

            // A unitypackage says nothing of its conditions: its report, and the reminder to read its terms.
            if (info.Report != null)
            {
                return await _services.Dialogs.ConfirmAsync(
                    AvatarStrings.ConfirmTitle, AvatarImportStrings.Notice, AvatarStrings.ConfirmButton, ConfirmStyle.Normal, CancellationToken.None, AvatarImportView.Report(info, Localizer));
            }

            var details = new ScrollView(ScrollViewMode.Vertical);
            AvatarCard.ShowLicense(details, AvatarCard.LicenseLines(info.Name, info.License), interactive: false, Localizer);
            string body = info.License.NeedsNotice ? AvatarStrings.ConfirmNotice : AvatarStrings.ConfirmBody;
            return await _services.Dialogs.ConfirmAsync(AvatarStrings.ConfirmTitle, body, AvatarStrings.ConfirmButton, ConfirmStyle.Normal, CancellationToken.None, details);
        }

        /// <summary>Asks which of a package's avatars to register; null when the user cancels.</summary>
        private async Task<AvatarCandidate> ChooseAsync(IReadOnlyList<AvatarCandidate> candidates)
        {
            if (_services?.Dialogs == null || candidates.Count == 0)
            {
                return candidates.FirstOrDefault();
            }

            SelectField choice = AvatarImportView.Choice(candidates);
            bool chosen = await _services.Dialogs.ConfirmAsync(
                AvatarImportStrings.ChooseTitle,
                AvatarImportStrings.ChooseBody,
                AvatarImportStrings.ChooseButton,
                ConfirmStyle.Normal,
                CancellationToken.None,
                choice,
                new (string, object)[] { ("count", candidates.Count) });
            return chosen ? candidates.FirstOrDefault(c => c.Id == choice.value) : null;
        }
    }
}
