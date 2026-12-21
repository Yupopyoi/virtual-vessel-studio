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
    /// <summary>String table keys of the motions of the avatar Card (setup.md 5.3; avatar detailed design 7.12).</summary>
    [StringKeys]
    public static class AvatarMotionStrings
    {
        public const string Title = "setup.avatar.motions";
        public const string Help = "setup.avatar.motions.help";
        public const string AddButton = "setup.avatar.motions.add";
        public const string None = "setup.avatar.motions.none";
        public const string Use = "setup.avatar.motions.use";
        public const string UseHelp = "setup.avatar.motions.use.help";
        public const string RemoveButton = "setup.avatar.motions.remove";
        public const string RemoveTitle = "setup.avatar.motions.remove.title";
        public const string RemoveBody = "setup.avatar.motions.remove.body";
        public const string FileTitle = "setup.avatar.motions.filetitle";
        public const string FileFilter = "setup.avatar.motions.filter";
        public const string ConfirmTitle = "setup.avatar.motions.confirm.title";
        public const string ConfirmBody = "setup.avatar.motions.confirm.body";
        public const string ConfirmSkipped = "setup.avatar.motions.confirm.skipped";
        public const string ConfirmTerms = "setup.avatar.motions.confirm.terms";
        public const string ConfirmButton = "setup.avatar.motions.confirm.button";
        public const string Adding = "setup.avatar.motions.adding";
        public const string ProblemUnreadable = "setup.avatar.motions.problem.unreadable";
    }

    /// <summary>
    /// The motions the automatic motion plays, on the avatar Card (setup.md 5.4): adding motions (VMD or VRMA
    /// files, or a zip of them) after a reminder to check their terms, turning each on or off, and removing it. The
    /// motions are the user's for every avatar.
    /// </summary>
    public sealed class AvatarMotionsView : VisualElement
    {
        public const string UssClass = "vv-avatar-motions";
        public const string RowClass = UssClass + "__row";
        public const string NameClass = UssClass + "__name";

        private readonly IMotionLibrary _motions;
        private readonly IFileDialog _files;
        private readonly VisualElement _rows;
        private readonly Label _none;
        private readonly StatusChip _adding;
        private readonly Dictionary<string, SwitchToggle> _useToggles = new Dictionary<string, SwitchToggle>();
        private ILocalizer _localizer;
        private UiServices _services;
        private bool _busy;
        private bool _reading;
        private volatile bool _changed;

        /// <param name="motions">The motions; null hides the view, as when the application has none.</param>
        public AvatarMotionsView(IMotionLibrary motions, IFileDialog files)
        {
            _motions = motions;
            _files = files;
            AddToClassList(UssClass);

            AddButton = Ui.Button(AvatarMotionStrings.AddButton);
            AddButton.clicked += () => _ = AddAsync();
            Add(Ui.ControlRow(AvatarMotionStrings.Title, AddButton, helpKey: AvatarMotionStrings.Help));

            _none = Ui.Text(AvatarMotionStrings.None, "vv-text-caption", CaptureSourceCard.InfoClass);
            Add(_none);
            _adding = Ui.Chip(StatusKind.Idle, AvatarMotionStrings.Adding);
            Add(_adding);
            _rows = new VisualElement();
            Add(_rows);
            style.display = motions == null ? DisplayStyle.None : DisplayStyle.Flex;

            PanelLifetime.WhileAttached(this, Attach);
        }

        public ActionButton AddButton { get; }

        /// <summary>The on-or-off switch of each motion, by its id, for tests.</summary>
        public IReadOnlyDictionary<string, SwitchToggle> UseToggles => _useToggles;

        /// <summary>The rows as shown, for tests.</summary>
        public VisualElement Rows => _rows;

        /// <summary>The line telling nothing was added yet, for tests.</summary>
        public VisualElement None => _none;

        /// <summary>
        /// What the confirmation says beyond its body: the files left out, and the terms files to read, each as a
        /// string key with its arguments; empty when there is neither. Pure.
        /// </summary>
        public static IReadOnlyList<(string Key, (string Name, object Value)[] Args)> ConfirmLines(MotionPreview preview)
        {
            var lines = new List<(string, (string, object)[])>();
            if (preview.Skipped > 0)
            {
                lines.Add((AvatarMotionStrings.ConfirmSkipped, new (string, object)[] { ("count", preview.Skipped) }));
            }

            if (preview.TermsFiles.Count > 0)
            {
                lines.Add((AvatarMotionStrings.ConfirmTerms, new (string, object)[] { ("names", string.Join(", ", preview.TermsFiles)) }));
            }

            return lines;
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            _localizer = services?.Localizer;
            if (_motions == null)
            {
                return new DisposeAction(() => { });
            }

            // The library tells of changes on any thread; the rows are rebuilt on the panel's next update.
            Action onChanged = () => _changed = true;
            _motions.Changed += onChanged;
            IVisualElementScheduledItem poll = schedule.Execute(() =>
            {
                if (_changed)
                {
                    _changed = false;
                    Show();
                }
            }).Every(200);
            Show();
            return new DisposeAction(() =>
            {
                _motions.Changed -= onChanged;
                poll.Pause();
            });
        }

        private void Show()
        {
            if (_motions == null)
            {
                return;
            }

            CrudResult<IReadOnlyList<MotionRecord>> listed = _motions.List();
            IReadOnlyList<MotionRecord> motions = listed.Ok ? listed.Value : Array.Empty<MotionRecord>();
            AddButton.SetEnabled(_files != null && !_busy);
            _none.style.display = motions.Count == 0 && !_reading ? DisplayStyle.Flex : DisplayStyle.None;
            _adding.style.display = _reading ? DisplayStyle.Flex : DisplayStyle.None;
            _rows.Clear();
            _useToggles.Clear();
            foreach (MotionRecord motion in motions)
            {
                _rows.Add(Row(motion));
            }
        }

        private VisualElement Row(MotionRecord motion)
        {
            var row = new VisualElement();
            row.AddToClassList(RowClass);

            // The motion's name comes from its file and is shown as written.
            var name = new Label(motion.Name) { enableRichText = false };
            name.AddToClassList("vv-text-body");
            name.AddToClassList(NameClass);
            row.Add(name);

            var use = new SwitchToggle(AvatarMotionStrings.Use) { TooltipKey = AvatarMotionStrings.UseHelp };
            use.SetValueWithoutNotify(motion.Enabled);
            string id = motion.Id;
            use.RegisterValueChangedCallback(evt => Report(_motions.Update(id, new MotionChange(enabled: evt.newValue)).WithoutValue));
            use.SetEnabled(!_busy);
            _useToggles[id] = use;
            row.Add(use);

            ActionButton remove = Ui.Button(AvatarMotionStrings.RemoveButton, ButtonVariant.Danger);
            remove.clicked += () => _ = RemoveAsync(motion);
            remove.SetEnabled(!_busy);
            row.Add(remove);
            return row;
        }

        private async Task AddAsync()
        {
            await Guarded(async () =>
            {
                var options = new FileDialogOptions
                {
                    Title = _localizer?.Get(AvatarMotionStrings.FileTitle),
                    Filters = new[] { new FileFilter(_localizer?.Get(AvatarMotionStrings.FileFilter) ?? "VMD", _motions.FileExtensions.ToArray()) },
                };
                string path = await _files.OpenAsync(options);
                if (path == null)
                {
                    return;
                }

                CrudResult<MotionAdded> result;
                _reading = true;
                Show();
                try
                {
                    result = await _motions.AddAsync(path, ConfirmAsync, CancellationToken.None);
                }
                finally
                {
                    _reading = false;
                }

                if (!result.Ok)
                {
                    _services?.Log?.Warning($"Motions could not be added: {result}.");
                    _services?.ShowFailure?.Invoke(result.Error == CrudError.StorageFailed ? AvatarStrings.ProblemStorage : AvatarMotionStrings.ProblemUnreadable);
                }
                else if (!result.Value.Declined)
                {
                    string name = result.Value.Records.Count == 1 ? result.Value.Records[0].Name : System.IO.Path.GetFileName(path);
                    _services?.Notices?.Show(NoticeKind.Success, new NoticeText(AppNoticeRules.Added, ("name", name)), null);
                }
            });
        }

        // Like an avatar's file, a motion's says nothing of its conditions: the reminder, with the readme's names.
        private async Task<bool> ConfirmAsync(MotionPreview preview)
        {
            if (_services?.Dialogs == null)
            {
                return true;
            }

            var details = new VisualElement();
            foreach ((string key, (string Name, object Value)[] args) in ConfirmLines(preview))
            {
                var line = new Label(KeyedText.Resolve(_localizer, key, args)) { enableRichText = false };
                line.AddToClassList("vv-text-body");
                line.AddToClassList(CaptureSourceCard.InfoClass);
                details.Add(line);
            }

            return await _services.Dialogs.ConfirmAsync(
                AvatarMotionStrings.ConfirmTitle,
                AvatarMotionStrings.ConfirmBody,
                AvatarMotionStrings.ConfirmButton,
                ConfirmStyle.Normal,
                CancellationToken.None,
                details.childCount > 0 ? details : null,
                new (string, object)[] { ("count", preview.Count) });
        }

        private async Task RemoveAsync(MotionRecord motion)
        {
            await Guarded(async () =>
            {
                if (_services?.Dialogs != null && !await _services.Dialogs.ConfirmAsync(
                    AvatarMotionStrings.RemoveTitle, AvatarMotionStrings.RemoveBody, AvatarMotionStrings.RemoveButton, ConfirmStyle.Danger, CancellationToken.None,
                    null, new (string, object)[] { ("name", motion.Name) }))
                {
                    return;
                }

                Report(_motions.Delete(motion.Id));
            });
        }

        private void Report(CrudResult result)
        {
            if (!result.Ok)
            {
                _services?.Log?.Warning($"A motion change failed: {result}.");
                _services?.ShowFailure?.Invoke(AvatarStrings.ProblemStorage);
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
                _services?.Log?.Error("A motion operation failed.", exception);
                _services?.ShowFailure?.Invoke(AvatarMotionStrings.ProblemUnreadable);
            }
            finally
            {
                _busy = false;
                Show();
            }
        }
    }
}
