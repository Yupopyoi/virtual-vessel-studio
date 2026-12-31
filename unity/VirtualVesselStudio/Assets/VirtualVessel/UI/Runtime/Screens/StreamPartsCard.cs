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
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the stream parts Card (docs/&lt;lang&gt;/ui/screens/stream-screen.md 4).</summary>
    [StringKeys]
    public static class StreamPartsStrings
    {
        public const string Title = "stream.parts.title";
        public const string New = "stream.parts.new";
        public const string AddPictureTip = "stream.parts.add-picture.tip";
        public const string PictureInvalid = "stream.parts.picture.invalid";
        public const string PictureStorage = "stream.parts.picture.storage";
        public const string PictureFilter = "stream.parts.picture.filter";
        public const string Full = "stream.parts.full";
        public const string Name = "stream.parts.name";
        public const string NameTip = "stream.parts.name.tip";
        public const string Design = "stream.parts.design";
        public const string Text = "stream.parts.text";
        public const string TextTip = "stream.parts.text.tip";
        public const string TextSample = "stream.parts.text.sample";
        public const string TextMode = "stream.parts.text-mode";
        public const string TextModeLines = "stream.parts.text-mode.lines";
        public const string TextModeFlow = "stream.parts.text-mode.flow";
        public const string FlowSpeed = "stream.parts.flow-speed";
        public const string Zone = "stream.parts.zone";
        public const string ZonePc = "stream.parts.zone.pc";
        public const string ZoneJapan = "stream.parts.zone.jst";
        public const string ZoneUtc = "stream.parts.zone.utc";
        public const string Weekday = "stream.parts.weekday";
        public const string WeekdayJapanese = "stream.parts.weekday.ja";
        public const string WeekdayEnglish = "stream.parts.weekday.en";
        public const string Saved = "stream.parts.saved";
        public const string SavedHelp = "stream.parts.saved.help";
        public const string SavedSettings = "stream.parts.saved.settings";
        public const string SavedSettingsTip = "stream.parts.saved.settings.tip";
        public const string SavedSettingsClose = "stream.parts.saved.settings.close";
        public const string SavedSettingsCloseTip = "stream.parts.saved.settings.close.tip";
        public const string SavedAdd = "stream.parts.saved.add";
        public const string SavedAddTip = "stream.parts.saved.add.tip";
        public const string SavedHide = "stream.parts.saved.hide";
        public const string SavedAddFailed = "stream.parts.saved.add-failed";
        public const string SavedDelete = "stream.parts.saved.delete";
        public const string SavedDeleteTitle = "stream.parts.saved.delete.title";
        public const string SavedDeleteBody = "stream.parts.saved.delete.body";
        public const string SavedDeleteFailed = "stream.parts.saved.delete-failed";
        public const string Remove = "stream.parts.remove";
        public const string RemoveTip = "stream.parts.remove.tip";

        /// <summary>The names of the kinds, which Stage gives as keys (system design 14.6).</summary>
        public const string Clock = "stage.part.clock";
        public const string Elapsed = "stage.part.elapsed";
        public const string Telop = "stage.part.telop";
        public const string Picture = "stage.part.picture";

        public static string KindName(StreamPartKind kind) => "stage.part." + StreamPartRules.KindId(kind);

        /// <summary>The string table key of a built-in design's name.</summary>
        public static string DesignName(string id) => "stream.parts.design." + id;
    }

    /// <summary>
    /// The clock, elapsed time, telops, and pictures over the stream (docs/&lt;lang&gt;/ui/screens/stream-screen.md 4): registers them, puts
    /// them on the stream, and changes the one selected in the placement editor beside it.
    /// </summary>
    public sealed class StreamPartsCard : VisualElement
    {
        public const string UssClass = "vv-stream-parts";
        public const string AddClass = UssClass + "__add";
        public const string HeadingClass = UssClass + "__heading";
        public const string HintClass = UssClass + "__hint";
        public const string SettingsClass = UssClass + "__settings";

        private const string Japanese = "ja";
        private const string English = "en";
        private const string Lines = "lines";
        private const string Flow = "flow";

        // Longer than a frame.
        private const long ScrollDelayMs = 50;

        // Between the top of the column and the name, so that its focus ring and label are not cut.
        private const float ScrollMargin = 8f;

        private readonly IStreamParts _parts;
        private readonly FrameCanvas _canvas;
        private readonly IFileDialog _files;
        private readonly Label _full;
        private readonly VisualElement _settings;
        private string _shownId;

        // A part whose settings were opened from the list though the canvas cannot select it, such as a hidden one.
        private string _openedId;
        private bool _busy;

        /// <param name="canvas">The placement editor the parts are selected in; it must already follow the parts.</param>
        /// <param name="files">The file-picking screen for pictures; null disables adding them.</param>
        public StreamPartsCard(IStreamParts parts, FrameCanvas canvas, IFileDialog files = null)
        {
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
            _files = files;
            AddToClassList(UssClass);
            Card card = Ui.Card(StreamPartsStrings.Title);
            Add(card);

            AddClock = Ui.Button(StreamPartsStrings.Clock);
            AddClock.clicked += () => AddPart(StreamPartKind.Clock);
            AddElapsed = Ui.Button(StreamPartsStrings.Elapsed);
            AddElapsed.clicked += () => AddPart(StreamPartKind.Elapsed);
            AddTelop = Ui.Button(StreamPartsStrings.Telop);
            AddTelop.clicked += () => AddPart(StreamPartKind.Telop);
            AddPicture = Ui.Button(StreamPartsStrings.Picture).WithTooltip(StreamPartsStrings.AddPictureTip);
            AddPicture.clicked += () => _ = PickPictureAsync();
            var add = new VisualElement();
            add.AddToClassList(AddClass);
            add.Add(AddClock);
            add.Add(AddElapsed);
            add.Add(AddTelop);
            add.Add(AddPicture);
            card.Add(Ui.Text(StreamPartsStrings.New, HeadingClass, "vv-text-body"));
            card.Add(add);
            Problem = Ui.Chip(StatusKind.Error, StreamPartsStrings.PictureInvalid);
            Shown(Problem, false);
            card.Add(Problem);
            _full = Ui.Text(StreamPartsStrings.Full, HintClass, "vv-text-body");
            card.Add(_full);
            Saved = new SavedPartsPanel(parts.Saved);
            Saved.AddPressed += item => _ = AddSavedAsync(item);
            Saved.HidePressed += Hide;
            Saved.SettingsPressed += ToggleSettings;
            Saved.DeletePressed += item => _ = DeleteSavedAsync(item);
            card.Add(Saved);

            _settings = new VisualElement();
            _settings.AddToClassList(SettingsClass);
            card.Add(_settings);
            NameInput = Ui.TextField(StreamPartsStrings.Name);
            NameInput.TooltipKey = StreamPartsStrings.NameTip;
            NameInput.MaxLength = StreamPartRules.MaxNameLength;
            NameInput.RegisterValueChangedCallback(evt => Change(part => part.WithName(evt.newValue)));
            _settings.Add(NameInput);
            TextInput = Ui.TextField(StreamPartsStrings.Text);
            TextInput.TooltipKey = StreamPartsStrings.TextTip;
            TextInput.Multiline = true;
            TextInput.MaxLength = StreamPartRules.MaxTextLength;
            TextInput.RegisterValueChangedCallback(evt => Change(part => part.WithText(evt.newValue)));
            _settings.Add(TextInput);
            TextModeChoice = Ui.Select(StreamPartsStrings.TextMode);
            TextModeChoice.SetChoices(new[] { SelectChoice.FromKey(Lines, StreamPartsStrings.TextModeLines), SelectChoice.FromKey(Flow, StreamPartsStrings.TextModeFlow) });
            TextModeChoice.RegisterValueChangedCallback(evt => Change(part => part.WithTextMode(evt.newValue == Flow ? PartTextMode.Flow : PartTextMode.Lines)));
            _settings.Add(TextModeChoice);
            FlowSpeed = Ui.Slider(StreamPartsStrings.FlowSpeed, StreamPartRules.MinFlowSpeed, StreamPartRules.MaxFlowSpeed, "px/s");
            FlowSpeed.Step = 10f;
            FlowSpeed.RegisterValueChangedCallback(evt => Change(part => part.WithFlowSpeed(UnityEngine.Mathf.RoundToInt(evt.newValue))));
            _settings.Add(FlowSpeed);
            DesignChoice = Ui.Select(StreamPartsStrings.Design);
            DesignChoice.RegisterValueChangedCallback(evt => Change(part => part.WithDesign(evt.newValue)));
            _settings.Add(DesignChoice);
            ZoneChoice = Ui.Select(StreamPartsStrings.Zone);
            ZoneChoice.SetChoices(new[]
            {
                SelectChoice.FromKey(StreamPartRules.ZoneId(PartClockZone.Pc), StreamPartsStrings.ZonePc),
                SelectChoice.FromKey(StreamPartRules.ZoneId(PartClockZone.Japan), StreamPartsStrings.ZoneJapan),
                SelectChoice.FromKey(StreamPartRules.ZoneId(PartClockZone.Utc), StreamPartsStrings.ZoneUtc),
            });
            ZoneChoice.RegisterValueChangedCallback(evt => Change(part => part.WithZone(StreamPartRules.ZoneOf(evt.newValue))));
            _settings.Add(ZoneChoice);
            WeekdayChoice = Ui.Select(StreamPartsStrings.Weekday);
            WeekdayChoice.SetChoices(new[] { SelectChoice.FromKey(Japanese, StreamPartsStrings.WeekdayJapanese), SelectChoice.FromKey(English, StreamPartsStrings.WeekdayEnglish) });
            WeekdayChoice.RegisterValueChangedCallback(evt => Change(part => part.WithWeekday(evt.newValue == English ? PartWeekday.English : PartWeekday.Japanese)));
            _settings.Add(WeekdayChoice);
            Colors = new PartColorsPanel();
            Colors.Changed += colors => Change(part => part.WithColors(colors));
            _settings.Add(Colors);
            RemoveButton = Ui.Button(StreamPartsStrings.Remove).WithTooltip(StreamPartsStrings.RemoveTip, "Delete");
            RemoveButton.clicked += RemoveSelected;
            _settings.Add(RemoveButton);

            _canvas.SelectionChanged += _ =>
            {
                _openedId = null;
                Show();
            };
            PanelLifetime.WhileAttached(this, _ =>
            {
                Show();
                return _parts.Parts.Subscribe(_ => Show());
            });
        }

        public ActionButton AddClock { get; }

        public ActionButton AddElapsed { get; }

        public ActionButton AddTelop { get; }

        public ActionButton AddPicture { get; }

        /// <summary>Why the last thing asked for, such as adding a picture, was not done.</summary>
        public StatusChip Problem { get; }

        public TextInput NameInput { get; }

        public TextInput TextInput { get; }

        /// <summary>Whether a telop takes several lines or flows on one.</summary>
        public SelectField TextModeChoice { get; }

        /// <summary>Shown while the telop flows.</summary>
        public ValueSlider FlowSpeed { get; }

        public SelectField DesignChoice { get; }

        /// <summary>Whose time a clock shows.</summary>
        public SelectField ZoneChoice { get; }

        public SelectField WeekdayChoice { get; }

        /// <summary>The colors, for the parts drawn from a design.</summary>
        public PartColorsPanel Colors { get; }

        /// <summary>The parts registered for every project.</summary>
        public SavedPartsPanel Saved { get; }

        public ActionButton RemoveButton { get; }

        /// <summary>The part whose settings show: the one selected in the placement editor, or opened from the list; null when none is.</summary>
        public StreamPart Selected => PartOf(_parts.Parts.Value, _canvas.Selected?.Id ?? _openedId);

        /// <summary>The part with an id; null for a video that is not a part. Pure.</summary>
        public static StreamPart PartOf(IReadOnlyList<StreamPart> parts, string id)
        {
            return id == null ? null : parts.FirstOrDefault(part => part.Id == id);
        }

        private void AddPart(StreamPartKind kind)
        {
            ILocalizer localizer = UiServices.Find(this)?.Localizer;
            string name = localizer?.Get(StreamPartsStrings.KindName(kind));
            string text = kind == StreamPartKind.Telop ? localizer?.Get(StreamPartsStrings.TextSample) : null;
            PartWeekday weekday = localizer == null || localizer.Locale.Code == Japanese ? PartWeekday.Japanese : PartWeekday.English;
            CrudResult<StreamPart> added = _parts.Add(new StreamPart(null, kind, name: name, text: text, weekday: weekday));
            if (!added.Ok)
            {
                Report("Adding a stream part", added.WithoutValue);
                return;
            }

            Select(added.Value);
        }

        private void Select(StreamPart part)
        {
            _canvas.Select(_parts.Screens.Value.FirstOrDefault(screen => screen.Id == part.Id));
        }

        // Opens the settings of a registered part that is on the stream, or closes them when they are open.
        private void ToggleSettings(SavedPart item)
        {
            StreamPart part = _parts.Parts.Value.FirstOrDefault(candidate => candidate.SavedId == item.Id);
            bool open = part != null && Selected?.Id != part.Id;
            _canvas.Select(null);
            _openedId = null;
            if (open)
            {
                Select(part);
                _openedId = _canvas.Selected == null ? part.Id : null;
            }

            Show();
            if (open)
            {
                // Not at once: the settings have a place only after the next layout.
                schedule.Execute(ScrollToName).StartingIn(ScrollDelayMs);
            }
        }

        // Puts the name, the first of the settings, at the top of what scrolls: the column, or the whole screen with the
        // column under the preview. The one that does not scroll stays where it is.
        private void ScrollToName()
        {
            for (var view = GetFirstAncestorOfType<ScrollView>(); view != null; view = view.GetFirstAncestorOfType<ScrollView>())
            {
                float down = NameInput.worldBound.yMin - ScrollMargin - view.contentViewport.worldBound.yMin;
                view.scrollOffset += new UnityEngine.Vector2(0f, down);
            }
        }

        private async Task PickPictureAsync()
        {
            if (_files == null || _busy)
            {
                return;
            }

            string filter = UiServices.Find(this)?.Localizer?.Get(StreamPartsStrings.PictureFilter) ?? StreamPartsStrings.PictureFilter;
            string path = await _files.OpenAsync(new FileDialogOptions { Filters = new[] { new FileFilter(filter, BackdropRules.ImageExtensions) } });
            if (path == null)
            {
                return;
            }

            await WhileBusyAsync(async () =>
            {
                CrudResult<StreamPart> added = await _parts.AddPictureAsync(path);
                Told("Adding a picture", added.WithoutValue, ProblemKey(added.Error));
                if (added.Ok)
                {
                    Select(added.Value);
                }
            });
        }

        private Task AddSavedAsync(SavedPart item)
        {
            return WhileBusyAsync(async () =>
            {
                CrudResult<StreamPart> added = await _parts.AddSavedAsync(item.Id);
                Told("Adding a registered part", added.WithoutValue, StreamPartsStrings.SavedAddFailed);
                if (added.Ok)
                {
                    Select(added.Value);
                }
            });
        }

        private void Hide(SavedPart item)
        {
            foreach (string id in _parts.Parts.Value.Where(part => part.SavedId == item.Id).Select(part => part.Id).ToArray())
            {
                Report("Removing a stream part", _parts.Remove(id));
            }
        }

        private async Task DeleteSavedAsync(SavedPart item)
        {
            UiServices services = UiServices.Find(this);
            string name = item.Name.Length > 0 ? item.Name : services?.Localizer?.Get(StreamPartsStrings.KindName(item.Part.Kind)) ?? string.Empty;
            if (services?.Dialogs != null && !await services.Dialogs.ConfirmAsync(StreamPartsStrings.SavedDeleteTitle, StreamPartsStrings.SavedDeleteBody, StreamPartsStrings.SavedDelete, ConfirmStyle.Danger, bodyArgs: new (string, object)[] { ("name", name) }))
            {
                return;
            }

            await WhileBusyAsync(async () => Told("Deleting a registered part", await _parts.DeleteSavedAsync(item.Id), StreamPartsStrings.SavedDeleteFailed));
        }

        // A large picture takes a moment to copy; what is asked for meanwhile waits for it.
        private async Task WhileBusyAsync(Func<Task> work)
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            Show();
            try
            {
                await work();
            }
            finally
            {
                _busy = false;
                Show();
            }
        }

        // Says why under the buttons, or takes away what an earlier failure said.
        private void Told(string what, CrudResult result, string problemKey)
        {
            Shown(Problem, !result.Ok);
            if (!result.Ok)
            {
                Problem.TextKey = problemKey;
                Report(what, result);
            }
        }

        /// <summary>What to tell the user about a picture that was not added. Pure.</summary>
        public static string ProblemKey(CrudError error)
        {
            return error == CrudError.Invalid ? StreamPartsStrings.PictureInvalid : StreamPartsStrings.PictureStorage;
        }

        private void Change(Func<StreamPart, StreamPart> change)
        {
            StreamPart part = Selected;
            if (part != null)
            {
                Report("Changing a stream part", _parts.Update(change(part)));
            }
        }

        /// <summary>
        /// Takes the selected part off the stream. Without asking: its registration stays, and it comes back from the
        /// list to where it was.
        /// </summary>
        public void RemoveSelected()
        {
            string id = Selected?.Id;
            if (id != null)
            {
                Report("Removing a stream part", _parts.Remove(id));
            }
        }

        // The buttons offer only what can be done, so a failure is a bug: it goes to the log.
        private void Report(string what, CrudResult result)
        {
            if (!result.Ok)
            {
                UiServices.Find(this)?.Log?.Warning($"{what} failed ({result.Error}): {result.Detail}");
            }
        }

        private void Show()
        {
            bool full = _parts.Parts.Value.Count >= StreamPartRules.MaxParts;
            AddClock.SetEnabled(!full);
            AddElapsed.SetEnabled(!full);
            AddTelop.SetEnabled(!full);
            AddPicture.SetEnabled(!full && !_busy && _files != null);
            Saved.SetShown(_parts.Parts.Value.Select(part => part.SavedId), canAdd: !full && !_busy);
            Shown(_full, full);

            StreamPart part = Selected;
            Saved.SetOpen(part?.SavedId);
            Shown(_settings, part != null);
            bool same = part?.Id == _shownId;
            _shownId = part?.Id;
            if (part == null)
            {
                return;
            }

            // Not while its own fields are typed in: a name is kept without the space just typed after it.
            if (!same)
            {
                NameInput.SetValueWithoutNotify(part.Name);
                TextInput.SetValueWithoutNotify(part.Text);
                DesignChoice.SetChoices(_parts.Designs.Where(design => design.Kind == part.Kind).Select(design => SelectChoice.FromKey(design.Id, StreamPartsStrings.DesignName(design.Id))));
            }

            DesignChoice.SetValueWithoutNotify(ShownDesign(_parts.Designs, part));
            ZoneChoice.SetValueWithoutNotify(StreamPartRules.ZoneId(part.Zone));
            WeekdayChoice.SetValueWithoutNotify(part.Weekday == PartWeekday.English ? English : Japanese);
            bool designed = part.Kind != StreamPartKind.Picture;
            Shown(DesignChoice, designed);
            Shown(Colors, designed);
            Colors.Show(part.Colors, _parts.Designs.FirstOrDefault(design => design.Id == DesignChoice.value).Colors ?? PartColors.None);
            bool telop = part.Kind == StreamPartKind.Telop;
            Shown(TextInput, telop);
            TextModeChoice.SetValueWithoutNotify(part.TextMode == PartTextMode.Flow ? Flow : Lines);
            FlowSpeed.SetValueWithoutNotify(part.FlowSpeed);
            Shown(TextModeChoice, telop);
            Shown(FlowSpeed, telop && part.TextMode == PartTextMode.Flow);
            Shown(ZoneChoice, part.Kind == StreamPartKind.Clock);
            Shown(WeekdayChoice, part.Kind == StreamPartKind.Clock);
        }

        /// <summary>The design a part is drawn with: its own, or its kind's first when its own is not there. Pure.</summary>
        public static string ShownDesign(IReadOnlyList<PartDesignInfo> designs, StreamPart part)
        {
            List<string> ids = designs.Where(design => design.Kind == part.Kind).Select(design => design.Id).ToList();
            return ids.Contains(part.DesignId) ? part.DesignId : ids.FirstOrDefault();
        }

        private static void Shown(VisualElement element, bool shown)
        {
            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
