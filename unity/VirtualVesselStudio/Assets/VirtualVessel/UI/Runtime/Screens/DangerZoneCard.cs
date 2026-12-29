using System;
using System.Threading;
using UnityEngine.UIElements;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.VoiceLab;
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
        public const string Reset = "setup.danger.reset";
        public const string ResetHelp = "setup.danger.reset.help";
        public const string ResetButton = "setup.danger.reset.button";
        public const string ResetConfirm = "setup.danger.reset.confirm";
        public const string ResetConfirmBody = "setup.danger.reset.confirm.body";
        public const string ResetConfirmButton = "setup.danger.reset.confirm.button";
    }

    /// <summary>
    /// The last Card of the app page (user's request, 2026-12-30): deleting the logs, Voice Lab's environment, and the
    /// whole app's settings and data, each on its own with the space it uses. Sizes are measured when the Card comes
    /// into view, not when the screen is built: Voice Lab's environment can be many gigabytes of small files.
    /// </summary>
    public sealed class DangerZoneCard : Card
    {
        private readonly IAppStorage _storage;
        private readonly Label _logSize;
        private readonly Label _dataSize;
        private readonly StatusChip _failed;
        private CancellationTokenSource _measuring;
        private bool _shown;

        public DangerZoneCard(IAppStorage storage, IVoiceLab voiceLab = null)
            : base(DangerZoneStrings.Title)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));

            LogRow = Ui.SettingRow(DangerZoneStrings.Logs);
            LogRow.HelpKey = DangerZoneStrings.LogsHelp;
            _logSize = VoiceLabScreen.PlainNote();
            LogRow.TextArea.Add(_logSize);
            LogButton = Ui.Button(DangerZoneStrings.LogsDelete, ButtonVariant.Danger);
            LogButton.clicked += DeleteLogs;
            LogRow.Add(LogButton);
            Add(LogRow);

            // Voice Lab's own row, as on its screen: it measures and deletes the environment the app built.
            if (voiceLab != null)
            {
                EnvironmentRow = new VoiceLabEnvironmentRow(voiceLab);
            }

            ResetRow = Ui.SettingRow(DangerZoneStrings.Reset);
            ResetRow.HelpKey = DangerZoneStrings.ResetHelp;
            _dataSize = VoiceLabScreen.PlainNote();
            ResetRow.TextArea.Add(_dataSize);
            ResetButton = Ui.Button(DangerZoneStrings.ResetButton, ButtonVariant.Danger);
            ResetButton.clicked += Reset;
            ResetRow.Add(ResetButton);
            Add(ResetRow);

            _failed = Ui.Chip(StatusKind.Error, VoiceLabStrings.CrudStorageFailed);
            _failed.style.display = DisplayStyle.None;
            Add(_failed);

            RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _measuring?.Cancel();
                _shown = false;
            });
        }

        public SettingRow LogRow { get; }

        public ActionButton LogButton { get; }

        /// <summary>Voice Lab's environment; null without Voice Lab. Added when the Card is first seen.</summary>
        public VoiceLabEnvironmentRow EnvironmentRow { get; }

        public SettingRow ResetRow { get; }

        public ActionButton ResetButton { get; }

        /// <summary>Whether a rect is one of a Card in view: a hidden page lays its Cards out as nothing. Pure.</summary>
        public static bool InView(UnityEngine.Rect rect)
        {
            return rect.width > 0f && rect.height > 0f;
        }

        /// <summary>Measures the sizes again, such as after something was deleted.</summary>
        public async void Measure()
        {
            _measuring?.Cancel();
            var measuring = _measuring = new CancellationTokenSource();
            string calculating = UiServices.Find(this)?.Localizer?.Get(VoiceLabStrings.StorageMeasuring) ?? string.Empty;
            _logSize.text = calculating;
            _dataSize.text = calculating;
            LogButton.SetEnabled(false);
            ResetButton.SetEnabled(false);
            try
            {
                long logs = await _storage.LogSizeAsync(measuring.Token);
                _logSize.text = VoiceLabLibraryView.SizeText(logs);
                LogButton.SetEnabled(logs > 0);
                long data = await _storage.DataSizeAsync(measuring.Token);
                _dataSize.text = VoiceLabLibraryView.SizeText(data);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is UnauthorizedAccessException)
            {
                UiServices.Find(this)?.Log?.Warning($"Measuring the app's data failed: {exception.Message}");
            }

            // A reset needs no size: it is offered even when one could not be measured.
            ResetButton.SetEnabled(true);
        }

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            bool inView = InView(evt.newRect);
            if (inView && !_shown)
            {
                if (EnvironmentRow != null && EnvironmentRow.parent == null)
                {
                    // Attaching it starts its own measuring.
                    Insert(IndexOf(ResetRow), EnvironmentRow);
                }
                else
                {
                    EnvironmentRow?.Show();
                }

                Measure();
            }

            _shown = inView;
        }

        private async void DeleteLogs()
        {
            var dialogs = UiServices.Find(this)?.Dialogs;
            if (dialogs != null && !await dialogs.ConfirmAsync(DangerZoneStrings.LogsConfirm, DangerZoneStrings.LogsConfirmBody, DangerZoneStrings.Delete, ConfirmStyle.Danger))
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
            var dialogs = UiServices.Find(this)?.Dialogs;
            if (dialogs != null && !await dialogs.ConfirmAsync(DangerZoneStrings.ResetConfirm, DangerZoneStrings.ResetConfirmBody, DangerZoneStrings.ResetConfirmButton, ConfirmStyle.Danger))
            {
                return;
            }

            _failed.style.display = DisplayStyle.None;
            CrudResult asked = _storage.ResetAndQuit();
            if (!asked.Ok)
            {
                VoiceLabScreen.ShowFailure(this, _failed, "Asking for a reset", asked.Error, asked.Detail);
            }
        }
    }
}
