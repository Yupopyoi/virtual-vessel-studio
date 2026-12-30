using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine.UIElements;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the danger zone Card (docs/&lt;lang&gt;/ui/screens/setup.md 19).</summary>
    [StringKeys]
    public static class DangerZoneStrings
    {
        public const string Title = "setup.danger.title";
        public const string Logs = "setup.danger.logs";
        public const string LogsHelp = "setup.danger.logs.help";
        public const string LogsDelete = "setup.danger.logs.delete";
        public const string LogsConfirm = "setup.danger.logs.confirm";
        public const string LogsConfirmBody = "setup.danger.logs.confirm.body";
        public const string Delete = "setup.danger.delete";
        public const string Parts = "setup.danger.parts";
        public const string PartsHelp = "setup.danger.parts.help";
        public const string SelectAll = "setup.danger.parts.all";
        public const string DeselectAll = "setup.danger.parts.none";
        public const string Include = "setup.danger.parts.include";
        public const string Reset = "setup.danger.reset";
        public const string ResetHelp = "setup.danger.reset.help";
        public const string ResetChosen = "setup.danger.reset.chosen";
        public const string ResetButton = "setup.danger.reset.button";
        public const string ResetNone = "setup.danger.reset.none";
        public const string ResetConfirm = "setup.danger.reset.confirm";
        public const string ResetConfirmBody = "setup.danger.reset.confirm.body";
        public const string ResetConfirmButton = "setup.danger.reset.confirm.button";
        public const string PartAvatars = "setup.danger.part.avatars";
        public const string PartMotions = "setup.danger.part.motions";
        public const string PartBgm = "setup.danger.part.bgm";
        public const string PartSoundEffects = "setup.danger.part.sound-effects";
        public const string PartStreamParts = "setup.danger.part.stream-parts";
        public const string PartVoices = "setup.danger.part.voices";
        public const string PartVoiceLabRecords = "setup.danger.part.voice-lab-records";
        public const string PartSettings = "setup.danger.part.settings";
        public const string PartStreamKeys = "setup.danger.part.stream-keys";
        public const string PartCache = "setup.danger.part.cache";
        public const string PartLogs = "setup.danger.part.logs";
        public const string PartAvatarsHelp = "setup.danger.part.avatars.help";
        public const string PartMotionsHelp = "setup.danger.part.motions.help";
        public const string PartBgmHelp = "setup.danger.part.bgm.help";
        public const string PartSoundEffectsHelp = "setup.danger.part.sound-effects.help";
        public const string PartStreamPartsHelp = "setup.danger.part.stream-parts.help";
        public const string PartVoicesHelp = "setup.danger.part.voices.help";
        public const string PartVoiceLabRecordsHelp = "setup.danger.part.voice-lab-records.help";
        public const string PartSettingsHelp = "setup.danger.part.settings.help";
        public const string PartStreamKeysHelp = "setup.danger.part.stream-keys.help";
        public const string PartCacheHelp = "setup.danger.part.cache.help";
        public const string PartLogsHelp = "setup.danger.part.logs.help";
        public const string Live = "setup.danger.live";
    }

    /// <summary>
    /// The last Card of the app page (user's request, 2026-12-30): deleting the logs now, Voice Lab's environment, and
    /// resetting the parts of the app's data the user chooses, each with the space it uses, for tests too. Sizes are
    /// measured when the Card comes into view, not when the screen is built: Voice Lab's environment can be many
    /// gigabytes of small files.
    /// </summary>
    public sealed class DangerZoneCard : Card
    {
        public const string PartButtonsClass = "vv-danger-zone__part-buttons";

        private readonly IAppStorage _storage;
        private readonly Label _logSize;
        private readonly Label _chosenSize;
        private readonly Dictionary<string, Label> _partSizes = new Dictionary<string, Label>();
        private readonly Dictionary<string, long> _sizes = new Dictionary<string, long>();
        private readonly Dictionary<string, SwitchToggle> _includes = new Dictionary<string, SwitchToggle>();
        private readonly StatusChip _failed;
        private readonly IStreamingService _streaming;
        private readonly IRecordingService _recording;
        private readonly VisualElement _body = new VisualElement();
        private CancellationTokenSource _measuring;
        private bool _shown;
        private bool _measured;

        /// <param name="streaming">Locks the Card while a stream runs; null when there is no streaming.</param>
        /// <param name="recording">Locks the Card while a recording runs; null when there is no recording.</param>
        public DangerZoneCard(IAppStorage storage, IVoiceLab voiceLab = null, IStreamingService streaming = null, IRecordingService recording = null)
            : base(DangerZoneStrings.Title, collapsible: true)
        {
            // Closed at first, so nothing here is pressed by chance (user's request, 2026-12-30).
            Expanded = false;
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _streaming = streaming;
            _recording = recording;

            // Nothing here can be used while a stream or a recording runs (user's request, 2026-12-30): a reset ends
            // the app, and with it the stream, without the usual question. The rows stay in sight, disabled.
            LiveChip = Ui.Chip(StatusKind.Warning, DangerZoneStrings.Live);
            LiveChip.style.display = DisplayStyle.None;
            Add(LiveChip);
            Add(_body);

            LogRow = Ui.SettingRow(DangerZoneStrings.Logs);
            LogRow.HelpKey = DangerZoneStrings.LogsHelp;
            _logSize = VoiceLabScreen.PlainNote();
            LogRow.TextArea.Add(_logSize);
            LogButton = Ui.Button(DangerZoneStrings.LogsDelete, ButtonVariant.Danger);
            LogButton.clicked += DeleteLogs;
            LogRow.Add(LogButton);
            _body.Add(LogRow);

            // Voice Lab's own row, as on its screen: it measures and deletes the environment the app built.
            if (voiceLab != null)
            {
                EnvironmentRow = new VoiceLabEnvironmentRow(voiceLab);
            }

            // The parts to reset, all off at first: what is deleted is always chosen.
            PartsRow = Ui.SettingRow(DangerZoneStrings.Parts);
            PartsRow.HelpKey = DangerZoneStrings.PartsHelp;
            SelectAllButton = Ui.Button(DangerZoneStrings.SelectAll);
            SelectAllButton.clicked += () => SetAll(true);
            DeselectAllButton = Ui.Button(DangerZoneStrings.DeselectAll);
            DeselectAllButton.clicked += () => SetAll(false);
            var partButtons = new VisualElement();
            partButtons.AddToClassList(PartButtonsClass);
            partButtons.Add(SelectAllButton);
            partButtons.Add(DeselectAllButton);
            PartsRow.Add(partButtons);
            _body.Add(PartsRow);
            foreach (string part in storage.Parts)
            {
                _body.Add(PartRow(part));
            }

            ResetRow = Ui.SettingRow(DangerZoneStrings.Reset);
            ResetRow.HelpKey = DangerZoneStrings.ResetHelp;
            _chosenSize = VoiceLabScreen.PlainNote();
            ResetRow.TextArea.Add(_chosenSize);
            ResetButton = Ui.Button(DangerZoneStrings.ResetButton, ButtonVariant.Danger);
            ResetButton.clicked += Reset;
            ResetRow.Add(ResetButton);
            _body.Add(ResetRow);

            _failed = Ui.Chip(StatusKind.Error, VoiceLabStrings.CrudStorageFailed);
            _failed.style.display = DisplayStyle.None;
            Add(_failed);

            ShowChosen();
            PanelLifetime.WhileAttached(this, _ => WatchLive());
            RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _measuring?.Cancel();
                _shown = false;
            });
        }

        public SettingRow LogRow { get; }

        /// <summary>Shown when deleting or asking for a reset failed.</summary>
        public StatusChip Failure => _failed;

        /// <summary>Says why nothing can be used while a stream or a recording runs.</summary>
        public StatusChip LiveChip { get; }

        /// <summary>Whether a stream or a recording runs now, when nothing here can be used.</summary>
        public bool IsLive => VoiceLabView.IsLive(_streaming?.State.Value ?? StreamingState.Idle, _recording?.State.Value ?? RecordingState.Idle);

        public ActionButton LogButton { get; }

        /// <summary>Voice Lab's environment; null without Voice Lab. Added when the Card is first seen.</summary>
        public VoiceLabEnvironmentRow EnvironmentRow { get; }

        public SettingRow PartsRow { get; }

        public ActionButton SelectAllButton { get; }

        public ActionButton DeselectAllButton { get; }

        /// <summary>The switch of each part, by its id.</summary>
        public IReadOnlyDictionary<string, SwitchToggle> Includes => _includes;

        /// <summary>The size shown for each part, by its id.</summary>
        public IReadOnlyDictionary<string, Label> PartSizes => _partSizes;

        public SettingRow ResetRow { get; }

        public ActionButton ResetButton { get; }

        /// <summary>The parts switched on, in the order shown.</summary>
        public IReadOnlyList<string> Chosen => _storage.Parts.Where(part => _includes[part].value).ToList();

        /// <summary>Whether a rect is one of a Card in view: a hidden page lays its Cards out as nothing. Pure.</summary>
        public static bool InView(UnityEngine.Rect rect)
        {
            return rect.width > 0f && rect.height > 0f;
        }

        /// <summary>The name and help keys of a part; the id itself for one not known, so it still shows. Pure.</summary>
        public static (string Name, string Help) KeysOf(string partId)
        {
            switch (partId)
            {
                case AppDataPartIds.Avatars:
                    return (DangerZoneStrings.PartAvatars, DangerZoneStrings.PartAvatarsHelp);
                case AppDataPartIds.Motions:
                    return (DangerZoneStrings.PartMotions, DangerZoneStrings.PartMotionsHelp);
                case AppDataPartIds.Bgm:
                    return (DangerZoneStrings.PartBgm, DangerZoneStrings.PartBgmHelp);
                case AppDataPartIds.SoundEffects:
                    return (DangerZoneStrings.PartSoundEffects, DangerZoneStrings.PartSoundEffectsHelp);
                case AppDataPartIds.StreamParts:
                    return (DangerZoneStrings.PartStreamParts, DangerZoneStrings.PartStreamPartsHelp);
                case AppDataPartIds.Voices:
                    return (DangerZoneStrings.PartVoices, DangerZoneStrings.PartVoicesHelp);
                case AppDataPartIds.VoiceLabRecords:
                    return (DangerZoneStrings.PartVoiceLabRecords, DangerZoneStrings.PartVoiceLabRecordsHelp);
                case AppDataPartIds.Settings:
                    return (DangerZoneStrings.PartSettings, DangerZoneStrings.PartSettingsHelp);
                case AppDataPartIds.StreamKeys:
                    return (DangerZoneStrings.PartStreamKeys, DangerZoneStrings.PartStreamKeysHelp);
                case AppDataPartIds.Cache:
                    return (DangerZoneStrings.PartCache, DangerZoneStrings.PartCacheHelp);
                case AppDataPartIds.Logs:
                    return (DangerZoneStrings.PartLogs, DangerZoneStrings.PartLogsHelp);
                default:
                    return (partId, null);
            }
        }

        /// <summary>The total of the chosen parts' sizes; those not measured count as nothing. Pure.</summary>
        public static long TotalOf(IEnumerable<string> chosen, IReadOnlyDictionary<string, long> sizes)
        {
            return chosen.Sum(part => sizes.TryGetValue(part, out long bytes) ? bytes : 0L);
        }

        /// <summary>Measures the sizes again, such as after something was deleted.</summary>
        public async void Measure()
        {
            _measuring?.Cancel();
            var measuring = _measuring = new CancellationTokenSource();
            string calculating = Text(VoiceLabStrings.StorageMeasuring);
            _measured = false;
            _logSize.text = calculating;
            foreach (Label size in _partSizes.Values)
            {
                size.text = calculating;
            }

            LogButton.SetEnabled(false);
            ShowChosen();
            try
            {
                long logs = await _storage.SizeOfAsync(AppDataPartIds.Logs, measuring.Token);
                _logSize.text = VoiceLabLibraryView.SizeText(logs);
                LogButton.SetEnabled(logs > 0);
                foreach (string part in _storage.Parts)
                {
                    long bytes = part == AppDataPartIds.Logs ? logs : await _storage.SizeOfAsync(part, measuring.Token);
                    _sizes[part] = bytes;

                    // The stream keys are not files: no size to show.
                    _partSizes[part].text = part == AppDataPartIds.StreamKeys ? string.Empty : VoiceLabLibraryView.SizeText(bytes);
                }

                _measured = true;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is UnauthorizedAccessException)
            {
                UiServices.Find(this)?.Log?.Warning($"Measuring the app's data failed: {exception.Message}");
            }

            ShowChosen();
        }

        private VisualElement PartRow(string part)
        {
            (string name, string help) = KeysOf(part);
            SettingRow row = Ui.SettingRow(name);
            row.HelpKey = help;
            Label size = VoiceLabScreen.PlainNote();
            row.TextArea.Add(size);
            _partSizes[part] = size;
            var include = new SwitchToggle(DangerZoneStrings.Include);
            include.RegisterValueChangedCallback(_ => ShowChosen());
            _includes[part] = include;
            row.Add(include);
            return row;
        }

        private void SetAll(bool on)
        {
            foreach (SwitchToggle include in _includes.Values)
            {
                include.SetValueWithoutNotify(on);
            }

            ShowChosen();
        }

        // The total of what is chosen, once measured; a reset needs no size, so it is offered while measuring too.
        private void ShowChosen()
        {
            IReadOnlyList<string> chosen = Chosen;
            ResetButton.SetEnabled(chosen.Count > 0);
            ResetButton.TooltipKey = chosen.Count > 0 ? null : DangerZoneStrings.ResetNone;
            if (chosen.Count == 0)
            {
                _chosenSize.text = string.Empty;
                return;
            }

            string total = _measured ? VoiceLabLibraryView.SizeText(TotalOf(chosen, _sizes)) : Text(VoiceLabStrings.StorageMeasuring);
            _chosenSize.text = UiServices.Find(this)?.Localizer?.Get(DangerZoneStrings.ResetChosen, ("count", chosen.Count), ("size", total)) ?? total;
        }

        private string Text(string key)
        {
            return UiServices.Find(this)?.Localizer?.Get(key) ?? string.Empty;
        }

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            bool inView = InView(evt.newRect);
            if (inView && !_shown)
            {
                if (EnvironmentRow != null && EnvironmentRow.parent == null)
                {
                    // Attaching it starts its own measuring.
                    _body.Insert(_body.IndexOf(PartsRow), EnvironmentRow);
                }
                else
                {
                    EnvironmentRow?.Show();
                }

                Measure();
            }

            _shown = inView;
        }

        private IDisposable WatchLive()
        {
            var subscriptions = new List<IDisposable>();
            if (_streaming != null)
            {
                subscriptions.Add(_streaming.State.Subscribe(_ => ShowLive()));
            }

            if (_recording != null)
            {
                subscriptions.Add(_recording.State.Subscribe(_ => ShowLive()));
            }

            ShowLive();
            return new DisposeAction(() => subscriptions.ForEach(subscription => subscription.Dispose()));
        }

        private void ShowLive()
        {
            bool live = IsLive;
            _body.SetEnabled(!live);
            LiveChip.style.display = live ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private async void DeleteLogs()
        {
            if (IsLive)
            {
                return;
            }

            var dialogs = UiServices.Find(this)?.Dialogs;
            // Asked again after the question: a stream may have started while it was open.
            if (dialogs != null && !await dialogs.ConfirmAsync(DangerZoneStrings.LogsConfirm, DangerZoneStrings.LogsConfirmBody, DangerZoneStrings.Delete, ConfirmStyle.Danger) || IsLive)
            {
                return;
            }

            _failed.style.display = DisplayStyle.None;
            LogButton.SetEnabled(false);
            CrudResult deleted = await _storage.DeleteLogsAsync();
            if (!deleted.Ok)
            {
                VoiceLabScreen.ShowFailure(this, _failed, "Deleting the logs", deleted.Error, deleted.Detail);
            }

            Measure();
        }

        private async void Reset()
        {
            IReadOnlyList<string> chosen = Chosen;
            if (chosen.Count == 0 || IsLive)
            {
                return;
            }

            // The chosen parts by name, under the body: what is deleted is said, not only counted.
            var list = new VisualElement();
            foreach (string part in chosen)
            {
                list.Add(Ui.Text(KeysOf(part).Name, "vv-text-body"));
            }

            var dialogs = UiServices.Find(this)?.Dialogs;
            if (dialogs != null && !await dialogs.ConfirmAsync(DangerZoneStrings.ResetConfirm, DangerZoneStrings.ResetConfirmBody, DangerZoneStrings.ResetConfirmButton, ConfirmStyle.Danger, details: list) || IsLive)
            {
                return;
            }

            _failed.style.display = DisplayStyle.None;
            CrudResult asked = _storage.ResetAndQuit(chosen);
            if (!asked.Ok)
            {
                VoiceLabScreen.ShowFailure(this, _failed, "Asking for a reset", asked.Error, asked.Detail);
            }
        }
    }
}
