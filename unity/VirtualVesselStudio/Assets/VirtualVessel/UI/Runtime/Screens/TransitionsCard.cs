using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the transitions (docs/&lt;lang&gt;/ui/screens/stream-screen.md 7).</summary>
    [StringKeys]
    public static class TransitionStrings
    {
        public const string Title = "transitions.title";
        public const string Usual = "transitions.usual";
        public const string UsualTip = "transitions.usual.tip";
        public const string None = "transitions.none";
        public const string Fade = "transitions.fade";
        public const string Register = "transitions.register";
        public const string RegisterTip = "transitions.register.tip";
        public const string Registering = "transitions.registering";
        public const string Filter = "transitions.filter";
        public const string Item = "transitions.item";
        public const string Name = "transitions.name";
        public const string UnnamedPicture = "transitions.unnamed.picture";
        public const string UnnamedVideo = "transitions.unnamed.video";
        public const string Length = "transitions.length";
        public const string SwapAt = "transitions.swap-at";
        public const string SwapAtTip = "transitions.swap-at.tip";
        public const string Volume = "transitions.volume";
        public const string VolumeTip = "transitions.volume.tip";
        public const string Try = "transitions.try";
        public const string TryTip = "transitions.try.tip";
        public const string Delete = "transitions.delete";
        public const string DeleteTitle = "transitions.delete.title";
        public const string DeleteBody = "transitions.delete.body";
        public const string DeleteFailed = "transitions.delete-failed";
        public const string SoundLost = "transitions.sound-lost";
        public const string ProblemUnreadable = "transitions.problem.unreadable";
        public const string ProblemTooLarge = "transitions.problem.too-large";
        public const string ProblemTooLong = "transitions.problem.too-long";
        public const string ProblemStorage = "transitions.problem.storage";
        public const string OfScene = "transitions.of-scene";
        public const string OfSceneTip = "transitions.of-scene.tip";
        public const string OfSceneUsual = "transitions.of-scene.usual";
    }

    /// <summary>
    /// The transitions between scenes (docs/&lt;lang&gt;/ui/screens/stream-screen.md 7): the project's usual one, and the
    /// pictures and videos registered for every project, with the settings of the one picked.
    /// </summary>
    public sealed class TransitionsCard : VisualElement
    {
        public const string UssClass = "vv-transitions";
        public const string SettingsClass = UssClass + "__settings";
        public const string ButtonsClass = UssClass + "__buttons";

        private readonly IStageTransitions _transitions;
        private readonly IFileDialog _files;
        private readonly VisualElement _settings;
        private string _pickedId;
        private string _shownId;
        private bool _busy;

        /// <param name="files">The file-picking screen; null leaves registering out.</param>
        public TransitionsCard(IStageTransitions transitions, IFileDialog files)
        {
            _transitions = transitions ?? throw new ArgumentNullException(nameof(transitions));
            _files = files;
            AddToClassList(UssClass);
            Card card = Ui.Card(TransitionStrings.Title);
            Add(card);

            Usual = Ui.Select(TransitionStrings.Usual);
            Usual.TooltipKey = TransitionStrings.UsualTip;
            Usual.RegisterValueChangedCallback(evt => Report("Choosing the usual transition", _transitions.SetUsual(evt.newValue)));
            card.Add(Usual);
            RegisterButton = Ui.Button(TransitionStrings.Register).WithTooltip(TransitionStrings.RegisterTip);
            RegisterButton.clicked += () => _ = PickAsync();
            card.Add(RegisterButton);
            Told = Ui.Chip(StatusKind.Idle, TransitionStrings.Registering);
            Shown(Told, false);
            card.Add(Told);

            _settings = new VisualElement();
            _settings.AddToClassList(SettingsClass);
            card.Add(_settings);
            Item = Ui.Select(TransitionStrings.Item);
            Item.RegisterValueChangedCallback(evt =>
            {
                _pickedId = evt.newValue;
                Show();
            });
            _settings.Add(Item);
            NameInput = Ui.TextField(TransitionStrings.Name);
            NameInput.MaxLength = TransitionRules.MaxNameLength;
            NameInput.RegisterValueChangedCallback(evt => Change(item => item.With(name: evt.newValue.Trim())));
            _settings.Add(NameInput);
            Length = Seconds(TransitionStrings.Length);
            Length.LowValue = (float)TransitionRules.MinPictureSeconds;
            Length.HighValue = (float)TransitionRules.MaxPictureSeconds;
            Length.RegisterValueChangedCallback(evt => Change(item => item.With(seconds: evt.newValue)));
            _settings.Add(Length);
            SwapAt = Seconds(TransitionStrings.SwapAt);
            SwapAt.TooltipKey = TransitionStrings.SwapAtTip;
            SwapAt.RegisterValueChangedCallback(evt => Change(item => item.With(swapAt: evt.newValue)));
            _settings.Add(SwapAt);
            Volume = Ui.Slider(TransitionStrings.Volume, TransitionRules.MinGainDb, TransitionRules.MaxGainDb, "dB");
            Volume.Step = 1f;
            Volume.Signed = true;
            Volume.TooltipKey = TransitionStrings.VolumeTip;
            Volume.RegisterValueChangedCallback(evt => Change(item => item.With(gainDb: evt.newValue)));
            _settings.Add(Volume);
            var buttons = new VisualElement();
            buttons.AddToClassList(ButtonsClass);
            TryButton = Ui.Button(TransitionStrings.Try).WithTooltip(TransitionStrings.TryTip);
            TryButton.clicked += () => Report("Trying a transition", _transitions.Try(Picked.Id));
            buttons.Add(TryButton);
            DeleteButton = Ui.Button(TransitionStrings.Delete);
            DeleteButton.clicked += () => _ = DeleteAsync(Picked);
            buttons.Add(DeleteButton);
            _settings.Add(buttons);

            PanelLifetime.WhileAttached(this, _ =>
            {
                Show();
                return _transitions.Items.Subscribe(_ => Show());
            });
            PanelLifetime.WhileAttached(this, _ => _transitions.Usual.Subscribe(_ => Show()));
        }

        /// <summary>What scenes without their own transition come with.</summary>
        public SelectField Usual { get; }

        public ActionButton RegisterButton { get; }

        /// <summary>What becomes of registering a file, and why one could not be.</summary>
        public StatusChip Told { get; }

        /// <summary>Which registration the settings under it are of.</summary>
        public SelectField Item { get; }

        public TextInput NameInput { get; }

        /// <summary>How long a picture stays.</summary>
        public ValueSlider Length { get; }

        /// <summary>When in a video the scenes change places.</summary>
        public ValueSlider SwapAt { get; }

        public ValueSlider Volume { get; }

        public ActionButton TryButton { get; }

        public ActionButton DeleteButton { get; }

        private SavedTransition Picked => _transitions.Items.Value.FirstOrDefault(item => item.Id == _pickedId) ?? _transitions.Items.Value.FirstOrDefault();

        /// <summary>No transition, the fade, and the registered ones by their names. Pure.</summary>
        public static IReadOnlyList<SelectChoice> Choices(IReadOnlyList<SavedTransition> items)
        {
            return new[] { SelectChoice.FromKey(TransitionRules.None, TransitionStrings.None), SelectChoice.FromKey(TransitionRules.Fade, TransitionStrings.Fade) }
                .Concat(ItemChoices(items))
                .ToArray();
        }

        /// <summary>The registered ones by their names; those named alike are told apart by a number. Pure.</summary>
        public static IReadOnlyList<SelectChoice> ItemChoices(IReadOnlyList<SavedTransition> items)
        {
            var seen = new Dictionary<string, int>();
            return items.Select(item =>
            {
                if (item.Name.Length == 0)
                {
                    return SelectChoice.FromKey(item.Id, UnnamedKey(item.Kind));
                }

                seen.TryGetValue(item.Name, out int before);
                seen[item.Name] = before + 1;
                return SelectChoice.FromText(item.Id, before == 0 ? item.Name : $"{item.Name} ({before + 1})");
            }).ToArray();
        }

        /// <summary>What to tell the user about a file that was not registered. Pure.</summary>
        public static string ProblemKey(TransitionProblem problem)
        {
            return problem switch
            {
                TransitionProblem.TooLarge => TransitionStrings.ProblemTooLarge,
                TransitionProblem.TooLong => TransitionStrings.ProblemTooLong,
                TransitionProblem.StorageFailed => TransitionStrings.ProblemStorage,
                _ => TransitionStrings.ProblemUnreadable,
            };
        }

        private static string UnnamedKey(TransitionKind kind)
        {
            return kind == TransitionKind.Video ? TransitionStrings.UnnamedVideo : TransitionStrings.UnnamedPicture;
        }

        private static ValueSlider Seconds(string labelKey)
        {
            ValueSlider slider = Ui.Slider(labelKey, 0f, 1f, "s");
            slider.Step = 0.1f;
            slider.Decimals = 1;
            return slider;
        }

        private async Task PickAsync()
        {
            if (_files == null || _busy)
            {
                return;
            }

            string filter = UiServices.Find(this)?.Localizer?.Get(TransitionStrings.Filter) ?? TransitionStrings.Filter;
            string[] extensions = TransitionRules.PictureExtensions.Concat(TransitionRules.VideoExtensions).ToArray();
            string path = await _files.OpenAsync(new FileDialogOptions { Filters = new[] { new FileFilter(filter, extensions) } });
            if (path == null)
            {
                return;
            }

            _busy = true;
            Tell(StatusKind.Idle, TransitionStrings.Registering);
            Show();
            try
            {
                TransitionRegistration registered = await _transitions.RegisterAsync(path);
                if (registered.Problem != TransitionProblem.None)
                {
                    Tell(StatusKind.Error, ProblemKey(registered.Problem));
                    UiServices.Find(this)?.Log?.Warning($"Registering a transition failed ({registered.Problem}): {registered.Detail}");
                    return;
                }

                _pickedId = registered.Item.Id;
                Tell(StatusKind.Warning, registered.SoundLost ? TransitionStrings.SoundLost : null);
            }
            finally
            {
                _busy = false;
                Show();
            }
        }

        private async Task DeleteAsync(SavedTransition item)
        {
            UiServices services = UiServices.Find(this);
            string name = item.Name.Length > 0 ? item.Name : services?.Localizer?.Get(UnnamedKey(item.Kind)) ?? string.Empty;
            if (services?.Dialogs != null && !await services.Dialogs.ConfirmAsync(TransitionStrings.DeleteTitle, TransitionStrings.DeleteBody, TransitionStrings.Delete, ConfirmStyle.Danger, bodyArgs: new (string, object)[] { ("name", name) }))
            {
                return;
            }

            CrudResult deleted = await _transitions.DeleteAsync(item.Id);
            Tell(StatusKind.Error, deleted.Ok ? null : TransitionStrings.DeleteFailed);
            Report("Deleting a transition", deleted);
        }

        private void Change(Func<SavedTransition, SavedTransition> change)
        {
            if (Picked is SavedTransition item)
            {
                Report("Changing a transition", _transitions.Update(change(item)));
            }
        }

        // Null takes away what was said before.
        private void Tell(StatusKind status, string key)
        {
            Shown(Told, key != null);
            if (key != null)
            {
                Told.Status = status;
                Told.TextKey = key;
            }
        }

        private void Report(string what, CrudResult result)
        {
            if (!result.Ok)
            {
                UiServices.Find(this)?.Log?.Warning($"{what} failed ({result.Error}): {result.Detail}");
            }
        }

        private void Show()
        {
            IReadOnlyList<SavedTransition> items = _transitions.Items.Value;
            Usual.SetChoices(Choices(items));
            Usual.SetValueWithoutNotify(_transitions.Usual.Value);
            RegisterButton.SetEnabled(_files != null && !_busy);
            SavedTransition item = Picked;
            Shown(_settings, item != null);
            if (item == null)
            {
                _shownId = null;
                return;
            }

            Item.SetChoices(ItemChoices(items));
            Item.SetValueWithoutNotify(item.Id);

            // Not while it is typed: the name is kept without the space just typed after it.
            if (_shownId != item.Id)
            {
                _shownId = item.Id;
                NameInput.SetValueWithoutNotify(item.Name);
            }

            bool video = item.Kind == TransitionKind.Video;
            Shown(Length, !video);
            Shown(SwapAt, video);
            Shown(Volume, item.HasSound);
            if (video)
            {
                SwapAt.HighValue = (float)item.Seconds;
                SwapAt.SetValueWithoutNotify((float)item.SwapAt);
            }
            else
            {
                Length.SetValueWithoutNotify((float)item.Seconds);
            }

            Volume.SetValueWithoutNotify(item.GainDb);
        }

        private static void Shown(VisualElement element, bool shown)
        {
            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
