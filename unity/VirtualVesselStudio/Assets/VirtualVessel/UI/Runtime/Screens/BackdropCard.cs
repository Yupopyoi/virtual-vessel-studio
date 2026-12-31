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
    /// <summary>String table keys of the backdrop Card (docs/&lt;lang&gt;/ui/screens/setup.md 20).</summary>
    [StringKeys]
    public static class BackdropStrings
    {
        public const string Title = "setup.backdrop.title";
        public const string Kind = "setup.backdrop.kind";
        public const string KindHelp = "setup.backdrop.kind.help";
        public const string KindImageSample = "setup.backdrop.kind.image-sample";
        public const string KindVideoSample = "setup.backdrop.kind.video-sample";
        public const string KindImage = "setup.backdrop.kind.image";
        public const string KindVideo = "setup.backdrop.kind.video";
        public const string KindNone = "setup.backdrop.kind.none";
        public const string ImageSample = "setup.backdrop.image-sample";
        public const string ImageSampleHelp = "setup.backdrop.image-sample.help";
        public const string VideoSample = "setup.backdrop.video-sample";
        public const string VideoSampleHelp = "setup.backdrop.video-sample.help";
        public const string Image = "setup.backdrop.image";
        public const string ImageHelp = "setup.backdrop.image.help";
        public const string Video = "setup.backdrop.video";
        public const string VideoHelp = "setup.backdrop.video.help";
        public const string Choose = "setup.backdrop.choose";
        public const string Remove = "setup.backdrop.remove";
        public const string NoFile = "setup.backdrop.no-file";
        public const string ImageFilter = "setup.backdrop.filter.image";
        public const string VideoFilter = "setup.backdrop.filter.video";
        public const string ProblemUnreadable = "setup.backdrop.problem.unreadable";
        public const string ProblemTooLarge = "setup.backdrop.problem.too-large";
        public const string ProblemStorage = "setup.backdrop.problem.storage";

        /// <summary>The string table key of a sample's name.</summary>
        public static string SampleName(BackdropKind kind, string id) => (kind == BackdropKind.VideoSample ? "setup.backdrop.video-sample." : "setup.backdrop.image-sample.") + id;
    }

    /// <summary>
    /// What the stage shows behind the avatar (docs/&lt;lang&gt;/ui/screens/setup.md 20): a sample picture or video
    /// that comes with the app, one of the pictures or videos the user added, which are kept to choose again and
    /// can be removed, or nothing. Choosing a picture or video while none was added opens the file-picking screen; cancelling
    /// it goes back to what was shown.
    /// </summary>
    public sealed class BackdropCard : VisualElement
    {
        public const string UssClass = "vv-backdrop-card";
        public const string FileClass = UssClass + "__file";
        public const string FileRowClass = UssClass + "__file-row";
        public const string FileChoiceClass = UssClass + "__file-choice";

        private static readonly BackdropKind[] s_kinds = { BackdropKind.ImageSample, BackdropKind.VideoSample, BackdropKind.Image, BackdropKind.Video, BackdropKind.None };

        private readonly IStageBackdrop _backdrop;
        private readonly IFileDialog _files;
        private readonly SettingRow _imageRow;
        private readonly SettingRow _videoRow;
        private readonly SettingRow _imageSampleRow;
        private readonly SettingRow _videoSampleRow;
        private readonly Label _imageNone;
        private readonly Label _videoNone;
        private bool _busy;

        /// <param name="files">The file-picking screen; null leaves pictures and videos unpickable.</param>
        public BackdropCard(IStageBackdrop backdrop, IFileDialog files)
        {
            _backdrop = backdrop ?? throw new ArgumentNullException(nameof(backdrop));
            _files = files;
            AddToClassList(UssClass);
            Card card = Ui.Card(BackdropStrings.Title);
            Card = card;
            Add(card);

            Kind = Ui.Select(null);
            Kind.SetChoices(s_kinds.Select(kind => SelectChoice.FromKey(BackdropRules.KindId(kind), KindKey(kind))));
            Kind.RegisterValueChangedCallback(evt => _ = ChooseKindAsync(BackdropRules.KindOf(evt.newValue)));
            card.Add(Ui.ControlRow(BackdropStrings.Kind, Kind, helpKey: BackdropStrings.KindHelp));

            ImageSampleChoice = SampleChoice(BackdropKind.ImageSample);
            _imageSampleRow = Ui.ControlRow(BackdropStrings.ImageSample, ImageSampleChoice, helpKey: BackdropStrings.ImageSampleHelp);
            card.Add(_imageSampleRow);

            VideoSampleChoice = SampleChoice(BackdropKind.VideoSample);
            _videoSampleRow = Ui.ControlRow(BackdropStrings.VideoSample, VideoSampleChoice, helpKey: BackdropStrings.VideoSampleHelp);
            card.Add(_videoSampleRow);

            ImageFile = FileChoice(BackdropKind.Image);
            ChooseImage = Ui.Button(BackdropStrings.Choose);
            ChooseImage.clicked += () => _ = PickAsync(BackdropKind.Image);
            RemoveImage = Ui.Button(BackdropStrings.Remove);
            RemoveImage.clicked += () => Report("Removing a backdrop picture", _backdrop.RemoveFile(BackdropKind.Image, _backdrop.State.Value.Image));
            _imageNone = Ui.Text(BackdropStrings.NoFile, FileClass, "vv-text-body");
            _imageRow = Ui.ControlRow(BackdropStrings.Image, Controls(ImageFile, _imageNone, ChooseImage, RemoveImage), helpKey: BackdropStrings.ImageHelp);
            _imageRow.AddToClassList(FileRowClass);
            card.Add(_imageRow);

            VideoFile = FileChoice(BackdropKind.Video);
            ChooseVideo = Ui.Button(BackdropStrings.Choose);
            ChooseVideo.clicked += () => _ = PickAsync(BackdropKind.Video);
            RemoveVideo = Ui.Button(BackdropStrings.Remove);
            RemoveVideo.clicked += () => Report("Removing a backdrop video", _backdrop.RemoveFile(BackdropKind.Video, _backdrop.State.Value.Video));
            _videoNone = Ui.Text(BackdropStrings.NoFile, FileClass, "vv-text-body");
            _videoRow = Ui.ControlRow(BackdropStrings.Video, Controls(VideoFile, _videoNone, ChooseVideo, RemoveVideo), helpKey: BackdropStrings.VideoHelp);
            _videoRow.AddToClassList(FileRowClass);
            card.Add(_videoRow);

            Problem = Ui.Chip(StatusKind.Error, BackdropStrings.ProblemUnreadable);
            card.Add(Problem);

            Show(_backdrop.State.Value);
            PanelLifetime.WhileAttached(this, _ => _backdrop.State.Subscribe(Show));
        }

        /// <summary>The Card itself, which the quick settings number as a step (setup.md 16.10).</summary>
        public Card Card { get; }

        public SelectField Kind { get; }

        public ActionButton ChooseImage { get; }

        public ActionButton ChooseVideo { get; }

        public ActionButton RemoveImage { get; }

        public ActionButton RemoveVideo { get; }

        public SelectField ImageSampleChoice { get; }

        public SelectField VideoSampleChoice { get; }

        public StatusChip Problem { get; }

        /// <summary>The pictures added before, to choose again.</summary>
        public SelectField ImageFile { get; }

        /// <summary>The videos added before, to choose again.</summary>
        public SelectField VideoFile { get; }

        public SettingRow ImageRow => _imageRow;

        public SettingRow VideoRow => _videoRow;

        public SettingRow ImageSampleRow => _imageSampleRow;

        public SettingRow VideoSampleRow => _videoSampleRow;

        public static string KindKey(BackdropKind kind)
        {
            return kind switch
            {
                BackdropKind.Image => BackdropStrings.KindImage,
                BackdropKind.Video => BackdropStrings.KindVideo,
                BackdropKind.VideoSample => BackdropStrings.KindVideoSample,
                BackdropKind.None => BackdropStrings.KindNone,
                _ => BackdropStrings.KindImageSample,
            };
        }

        /// <summary>The text of a problem; null when there is none. Pure.</summary>
        public static string ProblemKey(BackdropProblem problem)
        {
            return problem switch
            {
                BackdropProblem.Unreadable => BackdropStrings.ProblemUnreadable,
                BackdropProblem.TooLarge => BackdropStrings.ProblemTooLarge,
                BackdropProblem.StorageFailed => BackdropStrings.ProblemStorage,
                _ => null,
            };
        }

        /// <summary>Whether choosing a kind first needs a file picked: a picture or video while none was added. Pure.</summary>
        public static bool NeedsFile(BackdropState state, BackdropKind kind)
        {
            return kind switch
            {
                BackdropKind.Image => (state.Images?.Count ?? 0) == 0,
                BackdropKind.Video => (state.Videos?.Count ?? 0) == 0,
                _ => false,
            };
        }

        /// <summary>
        /// The choices of a kind's added files, by their names as the user chose them; a name used twice gets its
        /// place among them, so the two can be told apart. Pure.
        /// </summary>
        public static IReadOnlyList<SelectChoice> FileChoices(IReadOnlyList<BackdropFile> files)
        {
            IReadOnlyList<BackdropFile> list = files ?? Array.Empty<BackdropFile>();
            List<string> names = list.Select(file => string.IsNullOrEmpty(file.Name) ? file.File : file.Name).ToList();
            var choices = new List<SelectChoice>();
            for (int i = 0; i < list.Count; i++)
            {
                string name = names[i];
                bool twice = names.Count(other => other == name) > 1;
                int place = names.Take(i).Count(other => other == name) + 1;
                choices.Add(SelectChoice.FromText(list[i].File, twice ? $"{name} ({place})" : name));
            }

            return choices;
        }

        private SelectField SampleChoice(BackdropKind kind)
        {
            SelectField choice = Ui.Select(null);
            choice.SetChoices(BackdropRules.SampleIds(kind).Select(id => SelectChoice.FromKey(id, BackdropStrings.SampleName(kind, id))));
            choice.RegisterValueChangedCallback(evt => Report("Choosing a backdrop sample", _backdrop.UseSample(kind, evt.newValue)));
            return choice;
        }

        private SelectField FileChoice(BackdropKind kind)
        {
            SelectField choice = Ui.Select(null);
            choice.AddToClassList(FileChoiceClass);
            choice.RegisterValueChangedCallback(evt => Report("Choosing a backdrop file", _backdrop.UseFile(kind, evt.newValue)));
            return choice;
        }

        private static VisualElement Controls(params VisualElement[] children)
        {
            var controls = new VisualElement();
            controls.AddToClassList(SettingRow.ControlsClass);
            foreach (VisualElement child in children)
            {
                controls.Add(child);
            }

            return controls;
        }

        private async Task ChooseKindAsync(BackdropKind kind)
        {
            if (NeedsFile(_backdrop.State.Value, kind))
            {
                bool picked = await PickAsync(kind);
                if (!picked)
                {
                    Show(_backdrop.State.Value);
                }

                return;
            }

            Report("Choosing the backdrop", _backdrop.Use(kind));
        }

        // True when a file was picked and shown.
        private async Task<bool> PickAsync(BackdropKind kind)
        {
            if (_files == null || _busy)
            {
                return false;
            }

            ILocalizer localizer = UiServices.Find(this)?.Localizer;
            bool image = kind == BackdropKind.Image;
            string filterKey = image ? BackdropStrings.ImageFilter : BackdropStrings.VideoFilter;
            IReadOnlyList<string> extensions = image ? BackdropRules.ImageExtensions : BackdropRules.VideoExtensions;
            string path = await _files.OpenAsync(new FileDialogOptions { Filters = new[] { new FileFilter(localizer?.Get(filterKey) ?? filterKey, extensions) } });
            if (path == null)
            {
                return false;
            }

            // A video may take some seconds to copy; the choices wait for it.
            SetBusy(true);
            try
            {
                CrudResult added = await _backdrop.AddFileAsync(kind, path);
                Report("Adding a backdrop file", added);
                return added.Ok;
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            Kind.SetEnabled(!busy);
            ImageSampleChoice.SetEnabled(!busy);
            VideoSampleChoice.SetEnabled(!busy);
            ImageFile.SetEnabled(!busy);
            VideoFile.SetEnabled(!busy);
            ShowButtons(_backdrop.State.Value);
        }

        private void ShowButtons(BackdropState state)
        {
            ChooseImage.SetEnabled(!_busy && _files != null);
            ChooseVideo.SetEnabled(!_busy && _files != null);
            RemoveImage.SetEnabled(!_busy && !string.IsNullOrEmpty(state.Image));
            RemoveVideo.SetEnabled(!_busy && !string.IsNullOrEmpty(state.Video));
        }

        private void Report(string what, CrudResult result)
        {
            if (!result.Ok)
            {
                // The state carries the problem the user sees; a wrong choice is a bug.
                UiServices.Find(this)?.Log?.Warning($"{what} failed ({result.Error}): {result.Detail}");
                Show(_backdrop.State.Value);
            }
        }

        private void Show(BackdropState state)
        {
            Kind.SetValueWithoutNotify(BackdropRules.KindId(state.Kind));
            ImageSampleChoice.SetValueWithoutNotify(state.ImageSample);
            VideoSampleChoice.SetValueWithoutNotify(state.VideoSample);
            Shown(_imageSampleRow, state.Kind == BackdropKind.ImageSample);
            Shown(_videoSampleRow, state.Kind == BackdropKind.VideoSample);
            Shown(_imageRow, state.Kind == BackdropKind.Image);
            Shown(_videoRow, state.Kind == BackdropKind.Video);
            ShowFiles(ImageFile, _imageNone, state.Images, state.Image);
            ShowFiles(VideoFile, _videoNone, state.Videos, state.Video);
            ShowButtons(state);

            string problem = ProblemKey(state.Problem);
            Shown(Problem, problem != null);
            if (problem != null)
            {
                Problem.TextKey = problem;
            }
        }

        // The added files by the names the user knows them by, the shown one chosen; "None" while there are none.
        private static void ShowFiles(SelectField choice, Label none, IReadOnlyList<BackdropFile> files, string chosen)
        {
            bool any = files != null && files.Count > 0;
            choice.SetChoices(FileChoices(files));
            choice.SetValueWithoutNotify(chosen);
            Shown(choice, any);
            Shown(none, !any);
        }

        private static void Shown(VisualElement element, bool shown)
        {
            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
