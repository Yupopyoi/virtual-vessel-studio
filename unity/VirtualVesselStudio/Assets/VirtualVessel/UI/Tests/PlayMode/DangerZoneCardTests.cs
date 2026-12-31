using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
using VirtualVessel.Video.Recording;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The danger zone at the end of the app page (docs/&lt;lang&gt;/ui/screens/setup.md 19).</summary>
    public sealed class DangerZoneCardTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeStorage _storage;
        private StreamPanelTests.FakeStreaming _streaming;
        private RecordPanelTests.FakeRecording _recording;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _storage = new FakeStorage();
            _streaming = new StreamPanelTests.FakeStreaming();
            _recording = new RecordPanelTests.FakeRecording();
            _host = new GameObject(nameof(DangerZoneCardTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Storage = _storage, Streaming = _streaming, Recording = _recording }));
            _root.Shell.Open("setup");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_host);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator TheCard_IsLastOnTheAppPage_AndMeasuresOnlyWhenSeen()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();
            Assert.That(card, Is.Not.Null);
            Assert.That(card.parent.IndexOf(card), Is.EqualTo(card.parent.childCount - 1), "Below the licenses.");
            Assert.That(card.Collapsible, Is.True);
            Assert.That(card.Expanded, Is.False, "Closed at first, for safety.");
            yield return null;
            Assert.That(_storage.Measured, Is.Zero, "Not while another page is open.");

            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            Assert.That(_storage.Measured, Is.EqualTo(1));
            Assert.That(TextOf(card.LogRow), Does.Contain("2.0 MB"), "The space each one uses.");
            Assert.That(card.PartSizes[AppDataPartIds.Avatars].text, Is.EqualTo("3.0 GB"));
            Assert.That(card.PartSizes[AppDataPartIds.StreamKeys].text, Is.Empty, "Not files.");
            Assert.That(card.LogButton.enabledSelf, Is.True);
            Assert.That(card.ResetButton.Variant, Is.EqualTo(ButtonVariant.Danger));
            Assert.That(card.EnvironmentRow, Is.Null, "Without Voice Lab, no environment row.");

            screen.Tabs.value = SetupScreen.QuickPage;
            yield return null;
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            Assert.That(_storage.Measured, Is.EqualTo(2), "Again each time it is opened.");
        }

        [UnityTest]
        public IEnumerator EachPart_IsChosenOnItsOwn_AndNothingIsChosenAtFirst()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();
            Assert.That(card.Includes.Keys, Is.EqualTo(_storage.Parts), "A switch per part, in order.");
            Assert.That(card.Chosen, Is.Empty);
            Assert.That(card.ResetButton.enabledSelf, Is.False, "Nothing to reset yet.");
            Assert.That(card.ResetButton.TooltipKey, Is.EqualTo(DangerZoneStrings.ResetNone));
            foreach (string part in _storage.Parts)
            {
                Assert.That(DangerZoneCard.KeysOf(part).Name, Does.StartWith("setup.danger.part."), part + " has a name.");
            }

            card.Includes[AppDataPartIds.Bgm].value = true;
            card.Includes[AppDataPartIds.Avatars].value = true;
            Assert.That(card.Chosen, Is.EqualTo(new[] { AppDataPartIds.Avatars, AppDataPartIds.Bgm }), "In the order shown.");
            Assert.That(card.ResetButton.enabledSelf, Is.True);
            Assert.That(TextOf(card.ResetRow), Does.Contain("6.0 GB"), "The total of what is chosen.");

            Submit(card.ResetButton);
            yield return null;
            Assert.That(_root.Dialogs.IsOpen, Is.True, "Asks first.");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_storage.ResetParts, Is.EqualTo(new[] { AppDataPartIds.Avatars, AppDataPartIds.Bgm }));

            Submit(card.SelectAllButton);
            Assert.That(card.Chosen, Is.EqualTo(_storage.Parts));
            Submit(card.DeselectAllButton);
            Assert.That(card.Chosen, Is.Empty);
        }

        [UnityTest]
        public IEnumerator NothingCanBeUsed_WhileAStreamOrARecordingRuns()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();
            card.Includes[AppDataPartIds.Avatars].value = true;
            Assert.That(card.LiveChip.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(card.ResetButton.enabledInHierarchy, Is.True);

            _streaming.SetState(StreamingState.Live);
            yield return null;
            Assert.That(card.LiveChip.style.display.value, Is.EqualTo(DisplayStyle.Flex), "Says why, with its icon and text.");
            Assert.That(card.ResetButton.enabledInHierarchy, Is.False);
            Assert.That(card.LogButton.enabledInHierarchy, Is.False);
            Assert.That(card.Includes[AppDataPartIds.Avatars].enabledInHierarchy, Is.False);

            _streaming.SetState(StreamingState.Idle);
            _recording.SetState(RecordingState.Recording);
            yield return null;
            Assert.That(card.ResetButton.enabledInHierarchy, Is.False, "Recording too.");

            _recording.SetState(RecordingState.Idle);
            yield return null;
            Assert.That(card.ResetButton.enabledInHierarchy, Is.True);
            Assert.That(card.LiveChip.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator AStreamStartedWhileAsking_StopsTheReset()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();
            card.Includes[AppDataPartIds.Avatars].value = true;

            Submit(card.ResetButton);
            yield return null;
            _streaming.SetState(StreamingState.Live);
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_storage.ResetParts, Is.Null, "The stream is not ended by a reset.");
        }

        [UnityTest]
        public IEnumerator DeletingTheLogs_AsksFirst()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();

            Submit(card.LogButton);
            yield return null;
            Assert.That(_root.Dialogs.IsOpen, Is.True);
            Submit(_root.Dialogs.Current.Cancel);
            yield return null;
            Assert.That(_storage.LogsDeleted, Is.Zero, "Cancelled.");

            Submit(card.LogButton);
            yield return null;
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;
            Assert.That(_storage.LogsDeleted, Is.EqualTo(1));
            Assert.That(_storage.ResetParts, Is.Null, "Only the logs.");
        }

        [UnityTest]
        public IEnumerator AResetThatCannotBeAskedFor_IsShown()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();
            card.Includes[AppDataPartIds.Settings].value = true;

            _storage.ResetResult = CrudResult.Fail(CrudError.StorageFailed, "disk full");
            Submit(card.ResetButton);
            yield return null;
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_storage.ResetParts, Is.EqualTo(new[] { AppDataPartIds.Settings }));
            Assert.That(card.Failure.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "The app keeps running, and says it failed.");
        }

        private static string TextOf(VisualElement element)
        {
            return string.Join(" ", element.Query<Label>().ToList().ConvertAll(label => label.text));
        }

        private static void Submit(VisualElement target)
        {
            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = target;
                target.SendEvent(submit);
            }
        }

        internal sealed class FakeStorage : IAppStorage
        {
            public int Measured;
            public int LogsDeleted;
            public List<string> ResetParts;
            public CrudResult ResetResult = CrudResult.Success;

            public IReadOnlyList<string> Parts { get; } = new[]
            {
                AppDataPartIds.Avatars, AppDataPartIds.Motions, AppDataPartIds.Bgm, AppDataPartIds.SoundEffects, AppDataPartIds.StreamParts, AppDataPartIds.Voices,
                AppDataPartIds.VoiceLabRecords, AppDataPartIds.Settings, AppDataPartIds.StreamKeys, AppDataPartIds.Cache, AppDataPartIds.Logs,
            };

            public Task<long> SizeOfAsync(string partId, CancellationToken cancellationToken)
            {
                if (partId == AppDataPartIds.Logs)
                {
                    Measured++;
                    return Task.FromResult(2L * 1024 * 1024);
                }

                return Task.FromResult(partId == AppDataPartIds.StreamKeys ? 0L : 3L * 1024 * 1024 * 1024);
            }

            public Task<CrudResult> DeleteLogsAsync()
            {
                LogsDeleted++;
                return Task.FromResult(CrudResult.Success);
            }

            public CrudResult ResetAndQuit(IEnumerable<string> partIds)
            {
                ResetParts = partIds.ToList();
                return ResetResult;
            }
        }
    }
}
