using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Notifications;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the avatar registration Card (docs/&lt;lang&gt;/ui/screens/setup.md 5.5).</summary>
    [StringKeys]
    public static class AvatarRegistrationStrings
    {
        public const string Title = "setup.avatar.registration.title";
        public const string Registered = "setup.avatar.registered";
        public const string RegisteredHelp = "setup.avatar.registered.help";
        public const string None = "setup.avatar.registered.none";
        public const string InUse = "setup.avatar.registered.inuse";
        public const string Terms = "setup.avatar.registered.terms";
        public const string TermsBody = "setup.avatar.registered.terms.body";
    }

    /// <summary>
    /// Registering and unregistering avatars, on the avatar page's own tab (setup.md 5.5): a model file or the
    /// shipped sample is registered after its terms are confirmed, and any registered avatar, in use or not,
    /// can be unregistered from the list (user's request, 2026-12-26).
    /// </summary>
    public sealed class AvatarRegistrationCard : VisualElement
    {
        public const string UssClass = "vv-avatar-registration";

        /// <summary>The two register buttons, one above the other: side by side they overflowed the 260px control (user's report, 2026-11-22).</summary>
        public const string RegisterButtonsClass = UssClass + "__register-buttons";

        /// <summary>The register row at the top, set apart from the list.</summary>
        public const string RegisterRowClass = UssClass + "__register";

        public const string RowClass = UssClass + "__row";
        public const string NameClass = UssClass + "__name";
        public const string FormatClass = UssClass + "__format";
        public const string TermsClass = UssClass + "__terms";

        /// <summary>The avatar named in the unregister dialog: its thumbnail and its name in one row.</summary>
        public const string RemovedAvatarClass = UssClass + "__removed";
        public const string RemovedThumbnailClass = UssClass + "__removed-thumbnail";
        public const string RemovedNameClass = UssClass + "__removed-name";

        private readonly IAvatarService _avatars;
        private readonly IFileDialog _files;
        private readonly string _sample;
        private readonly AvatarOperations _operations;
        private readonly VisualElement _rows;
        private readonly Label _none;
        private readonly Dictionary<string, ActionButton> _removeButtons = new Dictionary<string, ActionButton>();
        private readonly Dictionary<string, ActionButton> _termsButtons = new Dictionary<string, ActionButton>();
        private ILocalizer _localizer;
        private UiServices _services;

        /// <param name="files">The file screen; null disables registering a file.</param>
        /// <param name="sample">The sample model shipped with the application; null hides "Use the sample avatar".</param>
        /// <param name="operations">Runs avatar operations one at a time with the screen's other Cards; null for this Card's own.</param>
        public AvatarRegistrationCard(IAvatarService avatars, IFileDialog files, string sample = null, AvatarOperations operations = null)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            _files = files;
            _sample = sample;
            _operations = operations ?? new AvatarOperations();
            AddToClassList(UssClass);
            Card card = Ui.Card(AvatarRegistrationStrings.Title);
            Add(card);

            RegisterButton = Ui.Button(AvatarStrings.RegisterButton, ButtonVariant.Primary);
            RegisterButton.clicked += () => _ = RegisterAsync(PickFileAsync);
            RegisterButton.SetEnabled(files != null);

            // Registers the shipped sample without the file screen; its terms are confirmed as for any model.
            SampleButton = Ui.Button(AvatarStrings.SampleButton).WithTooltip(AvatarStrings.SampleHelp);
            SampleButton.clicked += () => _ = RegisterAsync(PickSampleAsync);
            SampleButton.style.display = sample == null ? DisplayStyle.None : DisplayStyle.Flex;
            var registerControls = new VisualElement();
            registerControls.AddToClassList(RegisterButtonsClass);
            registerControls.Add(RegisterButton);
            registerControls.Add(SampleButton);
            SettingRow registerRow = Ui.ControlRow(AvatarStrings.Register, registerControls, helpKey: AvatarStrings.RegisterHelp);
            registerRow.AddToClassList(RegisterRowClass);
            card.Add(registerRow);

            card.Add(Ui.SettingRow(AvatarRegistrationStrings.Registered, helpKey: AvatarRegistrationStrings.RegisteredHelp));
            _none = Ui.Text(AvatarRegistrationStrings.None, "vv-text-caption", CaptureSourceCard.InfoClass);
            card.Add(_none);
            _rows = new VisualElement();
            card.Add(_rows);

            PanelLifetime.WhileAttached(this, Attach);
        }

        public ActionButton RegisterButton { get; }

        /// <summary>"Use the sample avatar"; hidden when the application has no sample.</summary>
        public ActionButton SampleButton { get; }

        /// <summary>The unregister button of each registered avatar, by its id.</summary>
        public IReadOnlyDictionary<string, ActionButton> RemoveButtons => _removeButtons;

        /// <summary>The terms button of each registered avatar whose model could be read, by its id.</summary>
        public IReadOnlyDictionary<string, ActionButton> TermsButtons => _termsButtons;

        /// <summary>Whether <paramref name="avatarId"/> is gone from <paramref name="avatars"/>, as after it was unregistered. Pure.</summary>
        public static bool IsGone(IReadOnlyList<AvatarEntry> avatars, string avatarId)
        {
            return avatars.All(entry => entry.Id != avatarId);
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            _localizer = services?.Localizer;
            Show();
            Action<LocaleInfo> onLocale = _ => Show();
            if (_localizer != null)
            {
                _localizer.LocaleChanged += onLocale;
            }

            return new DisposeAll(new List<IDisposable>
            {
                _avatars.Avatars.Subscribe(_ => Show()),
                _avatars.CurrentAvatarId.Subscribe(_ => Show()),
                _avatars.State.Subscribe(_ => Show()),
                _operations.Follow(Show),
                new DisposeAction(() =>
                {
                    if (_localizer != null)
                    {
                        _localizer.LocaleChanged -= onLocale;
                    }
                }),
            });
        }

        private void Show()
        {
            bool loading = _avatars.State.Value == AvatarState.Loading;
            bool free = !_operations.Busy && !loading;
            RegisterButton.SetEnabled(_files != null && free);
            SampleButton.SetEnabled(_sample != null && free);
            IReadOnlyList<AvatarEntry> avatars = _avatars.Avatars.Value;
            _none.style.display = avatars.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _rows.Clear();
            _removeButtons.Clear();
            _termsButtons.Clear();
            foreach (AvatarEntry entry in avatars)
            {
                _rows.Add(Row(entry, entry.Id == _avatars.CurrentAvatarId.Value, free));
            }
        }

        private VisualElement Row(AvatarEntry entry, bool inUse, bool free)
        {
            var row = new VisualElement();
            row.AddToClassList(RowClass);

            // The avatar's name is the author's and is shown as written, never parsed as markup.
            Label name = entry.IsUsable && !string.IsNullOrWhiteSpace(entry.DisplayName)
                ? new Label(entry.DisplayName) { enableRichText = false }
                : Ui.Text(AvatarStrings.Unusable);
            name.AddToClassList("vv-text-body");
            name.AddToClassList(NameClass);
            row.Add(name);

            if (inUse)
            {
                row.Add(Ui.Chip(StatusKind.Success, AvatarRegistrationStrings.InUse));
            }

            (string formatKey, (string Name, object Value)[] args) = AvatarCard.FormatText(entry.Profile);
            if (formatKey != null)
            {
                var format = new Label(_localizer?.Get(formatKey, args) ?? formatKey);
                format.AddToClassList("vv-text-caption");
                format.AddToClassList(FormatClass);
                row.Add(format);
            }

            string id = entry.Id;

            // The terms are looked at here before choosing an avatar, without making it the one in use (user's
            // request, 2026-12-27); looking needs no turn among the operations.
            if (entry.Profile != null)
            {
                ActionButton terms = Ui.Button(AvatarRegistrationStrings.Terms);
                terms.AddToClassList(TermsClass);
                terms.clicked += () => _ = ShowTermsAsync(entry.Profile);
                _termsButtons[id] = terms;
                row.Add(terms);
            }

            ActionButton remove = Ui.Button(AvatarStrings.RemoveButton, ButtonVariant.Danger).WithTooltip(AvatarStrings.RemoveHelp);
            remove.clicked += () => _ = RemoveAsync(id);
            remove.SetEnabled(free);
            _removeButtons[id] = remove;
            row.Add(remove);
            return row;
        }

        // The same rows as the avatar Card's terms, read only: the dialog's focus stays on its button, so the
        // URLs show as text without their Open buttons, as in the confirmation before registering.
        private async Task ShowTermsAsync(AvatarProfile profile)
        {
            if (_services?.Dialogs == null)
            {
                return;
            }

            var details = new ScrollView(ScrollViewMode.Vertical);
            AvatarCard.ShowLicense(details, AvatarCard.LicenseLines(profile.DisplayName, profile.License), interactive: false, _localizer);
            await _services.Dialogs.ConfirmAsync(AvatarStrings.LicenseTitle, AvatarRegistrationStrings.TermsBody, CommonStrings.Close, ConfirmStyle.Information, CancellationToken.None, details);
        }

        private Task<string> PickFileAsync()
        {
            var options = new FileDialogOptions
            {
                Title = _localizer?.Get(AvatarStrings.FileTitle),
                Filters = new[] { new FileFilter(_localizer?.Get(AvatarStrings.FileFilter) ?? "VRM", _avatars.Extensions) },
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
                    AvatarStrings.ConfirmTitle, AvatarImportStrings.Notice, AvatarStrings.ConfirmButton, ConfirmStyle.Normal, CancellationToken.None, AvatarImportView.Report(info, _localizer));
            }

            var details = new ScrollView(ScrollViewMode.Vertical);
            AvatarCard.ShowLicense(details, AvatarCard.LicenseLines(info.Name, info.License), interactive: false, _localizer);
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

        private Task RemoveAsync(string avatarId)
        {
            return _operations.RunAsync(async () =>
            {
                AvatarEntry entry = _avatars.Avatars.Value.FirstOrDefault(avatar => avatar.Id == avatarId);
                if (entry == null)
                {
                    return;
                }

                Texture2D thumbnail = AvatarCard.LoadThumbnail(entry.ThumbnailPath, _services?.Log);
                try
                {
                    if (_services?.Dialogs != null && !await _services.Dialogs.ConfirmAsync(
                        AvatarStrings.RemoveTitle, AvatarStrings.RemoveBody, AvatarStrings.RemoveButton, ConfirmStyle.Danger, CancellationToken.None, RemovedAvatar(entry, thumbnail)))
                    {
                        return;
                    }
                }
                finally
                {
                    if (thumbnail != null)
                    {
                        UnityEngine.Object.Destroy(thumbnail);
                    }
                }

                await _avatars.RemoveAsync(avatarId, CancellationToken.None);

                // The service keeps an avatar it could not delete and says so; an avatar not in use has no
                // other place to say it.
                if (!IsGone(_avatars.Avatars.Value, avatarId))
                {
                    _services?.ShowFailure?.Invoke(AvatarStrings.ProblemStorage);
                }
            }, _services);
        }

        /// <summary>
        /// Which avatar is unregistered: its thumbnail, when it has one, and its name, so the dialog does not
        /// depend on what is behind it (user's report, 2026-11-29).
        /// </summary>
        private static VisualElement RemovedAvatar(AvatarEntry entry, Texture2D thumbnail)
        {
            var row = new VisualElement();
            row.AddToClassList(RemovedAvatarClass);
            if (thumbnail != null)
            {
                var image = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                image.AddToClassList(RemovedThumbnailClass);
                row.Add(image);
            }

            // The model's own name is shown as written, never parsed as markup.
            Label label = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? Ui.Text(AvatarStrings.Unusable, "vv-text-body", RemovedNameClass)
                : new Label(entry.DisplayName) { enableRichText = false };
            label.AddToClassList("vv-text-body");
            label.AddToClassList(RemovedNameClass);
            row.Add(label);
            return row;
        }
    }
}
