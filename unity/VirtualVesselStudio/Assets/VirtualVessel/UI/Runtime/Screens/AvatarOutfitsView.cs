using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Notifications;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the outfits of the avatar Card (setup.md 5.3; avatar outfits detailed design 8).</summary>
    [StringKeys]
    public static class AvatarOutfitStrings
    {
        public const string Title = "setup.avatar.outfits";
        public const string Help = "setup.avatar.outfits.help";
        public const string AddButton = "setup.avatar.outfits.add";
        public const string None = "setup.avatar.outfits.none";
        public const string Worn = "setup.avatar.outfits.worn";
        public const string WornHelp = "setup.avatar.outfits.worn.help";
        public const string RemoveButton = "setup.avatar.outfits.remove";
        public const string StateFailed = "setup.avatar.outfits.state.failed";
        public const string StateMissing = "setup.avatar.outfits.state.missing";
        public const string ShapeHide = "setup.avatar.outfits.shape.hide";
        public const string ShapeFit = "setup.avatar.outfits.shape.fit";
        public const string ShapesHelp = "setup.avatar.outfits.shape.help";
        public const string FileTitle = "setup.avatar.outfits.filetitle";
        public const string FileFilter = "setup.avatar.outfits.filter";
        public const string ChooseTitle = "setup.avatar.outfits.choose.title";
        public const string ChooseBody = "setup.avatar.outfits.choose.body";
        public const string ConfirmTitle = "setup.avatar.outfits.confirm.title";
        public const string ConfirmButton = "setup.avatar.outfits.confirm.button";
        public const string RemoveTitle = "setup.avatar.outfits.remove.title";
        public const string RemoveBody = "setup.avatar.outfits.remove.body";
        public const string ProblemNoAvatar = "setup.avatar.outfits.problem.noavatar";
        public const string ProblemNoOutfit = "setup.avatar.outfits.problem.nooutfit";
        public const string ProblemAlreadyAdded = "setup.avatar.outfits.problem.already";
        public const string ProblemLoadFailed = "setup.avatar.outfits.problem.loadfailed";
        public const string Adding = "setup.avatar.outfits.adding";
    }

    /// <summary>
    /// The outfits of the avatar on the stream, on its Card (setup.md 5.3): adding one from a unitypackage, putting
    /// each on or off, removing it, and the body shapes it changes. Shown only for avatars that can wear outfits.
    /// </summary>
    public sealed class AvatarOutfitsView : VisualElement
    {
        public const string UssClass = "vv-avatar-outfits";
        public const string RowClass = UssClass + "__row";
        public const string NameClass = UssClass + "__name";
        public const string ShapeRowClass = UssClass + "__shape";

        private readonly IAvatarService _avatars;
        private readonly IFileDialog _files;
        private readonly VisualElement _rows;
        private readonly Label _none;
        private readonly StatusChip _adding;
        private readonly Dictionary<string, SwitchToggle> _wornToggles = new Dictionary<string, SwitchToggle>();
        private ILocalizer _localizer;
        private UiServices _services;
        private bool _busy;
        private bool _reading;

        public AvatarOutfitsView(IAvatarService avatars, IFileDialog files)
        {
            _avatars = avatars ?? throw new ArgumentNullException(nameof(avatars));
            _files = files;
            AddToClassList(UssClass);

            AddButton = Ui.Button(AvatarOutfitStrings.AddButton);
            AddButton.clicked += () => _ = AddAsync();
            Add(Ui.ControlRow(AvatarOutfitStrings.Title, AddButton, helpKey: AvatarOutfitStrings.Help));

            _none = Ui.Text(AvatarOutfitStrings.None, "vv-text-caption", CaptureSourceCard.InfoClass);
            Add(_none);

            // Reading a package takes seconds before anything else shows; without this the button seemed to do nothing.
            _adding = Ui.Chip(StatusKind.Idle, AvatarOutfitStrings.Adding);
            Add(_adding);
            _rows = new VisualElement();
            Add(_rows);
            style.display = DisplayStyle.None;

            PanelLifetime.WhileAttached(this, Attach);
        }

        public ActionButton AddButton { get; }

        /// <summary>The on-or-off switch of each outfit, by its id, for tests.</summary>
        public IReadOnlyDictionary<string, SwitchToggle> WornToggles => _wornToggles;

        /// <summary>The line telling an outfit is being read, for tests.</summary>
        public VisualElement Adding => _adding;

        /// <summary>The rows as shown, for tests.</summary>
        public VisualElement Rows => _rows;

        /// <summary>The explanation of a problem adding an outfit, or null for none. Pure.</summary>
        public static string ProblemKeyOf(OutfitProblem problem)
        {
            return problem switch
            {
                OutfitProblem.NoAvatar => AvatarOutfitStrings.ProblemNoAvatar,
                OutfitProblem.NotPackage => AvatarImportStrings.ProblemNotPackage,
                OutfitProblem.NoOutfit => AvatarOutfitStrings.ProblemNoOutfit,
                OutfitProblem.AlreadyAdded => AvatarOutfitStrings.ProblemAlreadyAdded,
                OutfitProblem.StorageFailed => AvatarStrings.ProblemStorage,
                OutfitProblem.LoadFailed => AvatarOutfitStrings.ProblemLoadFailed,
                _ => null,
            };
        }

        /// <summary>
        /// How an outfit candidate is named in the choice: its prefab name and the folder it is in, as a package
        /// often holds several outfits of the same name (for different platforms). Pure.
        /// </summary>
        public static string CandidateText(OutfitCandidate candidate)
        {
            string path = candidate.SourcePath ?? string.Empty;
            int slash = path.LastIndexOf('/');
            string folder = slash > 0 ? path.Substring(0, slash) : string.Empty;
            if (folder == "Assets")
            {
                folder = string.Empty;
            }
            else if (folder.StartsWith("Assets/", StringComparison.Ordinal))
            {
                folder = folder.Substring("Assets/".Length);
            }

            return folder.Length == 0 ? candidate.Name : candidate.Name + " (" + folder + ")";
        }

        /// <summary>The chip of an outfit that is not on the avatar as asked, or null: shape, color, and text together. Pure.</summary>
        public static (StatusKind Kind, string TextKey)? ChipOf(AvatarOutfitStatus status)
        {
            return status switch
            {
                AvatarOutfitStatus.Loading => (StatusKind.Idle, AvatarStrings.StateLoading),
                AvatarOutfitStatus.Failed => (StatusKind.Error, AvatarOutfitStrings.StateFailed),
                AvatarOutfitStatus.Missing => (StatusKind.Warning, AvatarOutfitStrings.StateMissing),
                _ => ((StatusKind, string)?)null,
            };
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            _localizer = services?.Localizer;

            // The body shape lines carry the author's shape names, so they are rebuilt when the language changes.
            Action<LocaleInfo> onLocale = _ => Show();
            if (_localizer != null)
            {
                _localizer.LocaleChanged += onLocale;
            }

            var subscriptions = new List<IDisposable>
            {
                _avatars.Outfits.Subscribe(_ => Show()),
                _avatars.CanWearOutfits.Subscribe(_ => Show()),
                _avatars.State.Subscribe(_ => Show()),
                new DisposeAction(() =>
                {
                    if (_localizer != null)
                    {
                        _localizer.LocaleChanged -= onLocale;
                    }
                }),
            };
            Show();
            return new DisposeAll(subscriptions);
        }

        private void Show()
        {
            bool can = _avatars.CanWearOutfits.Value;
            style.display = can ? DisplayStyle.Flex : DisplayStyle.None;
            IReadOnlyList<AvatarOutfitView> outfits = _avatars.Outfits.Value ?? Array.Empty<AvatarOutfitView>();
            bool idle = !_busy && _avatars.State.Value != AvatarState.Loading;
            AddButton.SetEnabled(can && _files != null && idle);
            _none.style.display = outfits.Count == 0 && !_reading ? DisplayStyle.Flex : DisplayStyle.None;
            _adding.style.display = _reading ? DisplayStyle.Flex : DisplayStyle.None;

            _rows.Clear();
            _wornToggles.Clear();
            foreach (AvatarOutfitView outfit in outfits)
            {
                _rows.Add(Row(outfit, idle));
            }
        }

        private VisualElement Row(AvatarOutfitView outfit, bool idle)
        {
            var group = new VisualElement();
            var row = new VisualElement();
            row.AddToClassList(RowClass);

            // The outfit's name is the author's, shown as written.
            var name = new Label(outfit.DisplayName) { enableRichText = false };
            name.AddToClassList("vv-text-body");
            name.AddToClassList(NameClass);
            row.Add(name);
            (StatusKind Kind, string TextKey)? chip = ChipOf(outfit.Status);
            if (chip.HasValue)
            {
                row.Add(Ui.Chip(chip.Value.Kind, chip.Value.TextKey));
            }

            if (outfit.Status != AvatarOutfitStatus.Missing)
            {
                var worn = new SwitchToggle(AvatarOutfitStrings.Worn) { TooltipKey = AvatarOutfitStrings.WornHelp };
                worn.SetValueWithoutNotify(outfit.Status != AvatarOutfitStatus.Off);
                string id = outfit.OutfitId;
                worn.RegisterValueChangedCallback(evt => _ = Run(() => _avatars.WearOutfitAsync(_avatars.CurrentAvatarId.Value, id, evt.newValue, CancellationToken.None)));
                worn.SetEnabled(idle);
                _wornToggles[id] = worn;
                row.Add(worn);
            }

            ActionButton remove = Ui.Button(AvatarOutfitStrings.RemoveButton, ButtonVariant.Danger);
            remove.clicked += () => _ = RemoveAsync(outfit);
            remove.SetEnabled(idle);
            row.Add(remove);
            group.Add(row);

            foreach (AvatarOutfitShapeView shape in outfit.Shapes)
            {
                var shapeRow = new VisualElement();
                shapeRow.AddToClassList(ShapeRowClass);

                // Shape names are the author's and are not translated.
                var label = new Label(KeyedText.Resolve(_localizer, shape.Deletes ? AvatarOutfitStrings.ShapeHide : AvatarOutfitStrings.ShapeFit, new (string, object)[] { ("shape", shape.Shape) })) { enableRichText = false };
                label.AddToClassList("vv-text-body");
                shapeRow.Add(label);
                var toggle = new SwitchToggle { TooltipKey = AvatarOutfitStrings.ShapesHelp };
                toggle.SetValueWithoutNotify(shape.On);
                string id = outfit.OutfitId;
                string shapeName = shape.Shape;
                toggle.RegisterValueChangedCallback(evt => _ = Run(() => _avatars.SetOutfitShapeAsync(_avatars.CurrentAvatarId.Value, id, shapeName, evt.newValue, CancellationToken.None)));
                toggle.SetEnabled(idle);
                shapeRow.Add(toggle);
                group.Add(shapeRow);
            }

            return group;
        }

        private async Task AddAsync()
        {
            await Guarded(async () =>
            {
                var options = new FileDialogOptions
                {
                    Title = _localizer?.Get(AvatarOutfitStrings.FileTitle),
                    Filters = new[] { new FileFilter(_localizer?.Get(AvatarOutfitStrings.FileFilter) ?? "unitypackage", new[] { ".unitypackage" }) },
                };
                string path = await _files.OpenAsync(options);
                if (path == null)
                {
                    return;
                }

                OutfitImportResult result;
                _reading = true;
                Show();
                try
                {
                    result = await _avatars.AddOutfitAsync(_avatars.CurrentAvatarId.Value, path, ChooseAsync, ConfirmAsync, CancellationToken.None);
                }
                finally
                {
                    _reading = false;
                }

                if (result.Added)
                {
                    string name = _avatars.Outfits.Value?.FirstOrDefault(o => o.OutfitId == result.OutfitId)?.DisplayName;
                    _services?.Notices?.Show(NoticeKind.Success, new NoticeText(AppNoticeRules.Added, ("name", name ?? string.Empty)), null);
                }
                else if (!result.Declined)
                {
                    _services?.ShowFailure?.Invoke(ProblemKeyOf(result.Problem) ?? AvatarOutfitStrings.ProblemLoadFailed);
                }
            });
        }

        private async Task<OutfitCandidate> ChooseAsync(IReadOnlyList<OutfitCandidate> candidates)
        {
            if (_services?.Dialogs == null || candidates.Count == 0)
            {
                return candidates.FirstOrDefault();
            }

            SelectField choice = Ui.Select(null);

            // Prefab names are the author's and are not translated; the best fitting comes first.
            choice.SetChoices(candidates.Select(c => SelectChoice.FromText(c.Id, CandidateText(c))));
            choice.SetValueWithoutNotify(candidates[0].Id);
            bool chosen = await _services.Dialogs.ConfirmAsync(
                AvatarOutfitStrings.ChooseTitle,
                AvatarOutfitStrings.ChooseBody,
                AvatarImportStrings.ChooseButton,
                ConfirmStyle.Normal,
                CancellationToken.None,
                choice,
                new (string, object)[] { ("count", candidates.Count) });
            return chosen ? candidates.FirstOrDefault(c => c.Id == choice.value) : null;
        }

        private async Task<bool> ConfirmAsync(OutfitInfo info)
        {
            if (_services?.Dialogs == null)
            {
                return true;
            }

            // Like an avatar's package, an outfit's says nothing of its conditions: its report and the reminder.
            return await _services.Dialogs.ConfirmAsync(
                AvatarOutfitStrings.ConfirmTitle, AvatarImportStrings.Notice, AvatarOutfitStrings.ConfirmButton, ConfirmStyle.Normal, CancellationToken.None,
                AvatarImportView.Report(info.Report, info.TermsFiles, _localizer));
        }

        private async Task RemoveAsync(AvatarOutfitView outfit)
        {
            await Guarded(async () =>
            {
                if (_services?.Dialogs != null && !await _services.Dialogs.ConfirmAsync(
                    AvatarOutfitStrings.RemoveTitle, AvatarOutfitStrings.RemoveBody, AvatarOutfitStrings.RemoveButton, ConfirmStyle.Danger, CancellationToken.None,
                    null, new (string, object)[] { ("name", outfit.DisplayName) }))
                {
                    return;
                }

                CrudResult result = await _avatars.RemoveOutfitAsync(_avatars.CurrentAvatarId.Value, outfit.OutfitId, CancellationToken.None);
                Report(result);
            });
        }

        private Task Run(Func<Task<CrudResult>> change)
        {
            return Guarded(async () => Report(await change()));
        }

        private void Report(CrudResult result)
        {
            if (!result.Ok)
            {
                _services?.Log?.Warning($"An outfit change failed: {result}.");
                _services?.ShowFailure?.Invoke(result.Error == CrudError.StorageFailed ? AvatarStrings.ProblemStorage : AvatarOutfitStrings.ProblemLoadFailed);
            }
        }

        /// <summary>Runs one operation at a time, with the controls disabled, and reports what fails unexpectedly.</summary>
        private async Task Guarded(Func<Task> operation)
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            Show();
            try
            {
                await operation();
            }
            catch (Exception exception)
            {
                _services?.Log?.Error("An outfit operation failed.", exception);
                _services?.ShowFailure?.Invoke(AvatarOutfitStrings.ProblemLoadFailed);
            }
            finally
            {
                _busy = false;
                Show();
            }
        }
    }
}
