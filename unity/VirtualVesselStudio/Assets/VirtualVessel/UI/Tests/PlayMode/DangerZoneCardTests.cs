using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.ProjectData.Storage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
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

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _storage = new FakeStorage();
            _host = new GameObject(nameof(DangerZoneCardTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Storage = _storage }));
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
            yield return null;
            Assert.That(_storage.Measured, Is.Zero, "Not while another page is open.");

            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            Assert.That(_storage.Measured, Is.EqualTo(1));
            Assert.That(TextOf(card.LogRow), Does.Contain("2.0 MB"), "The space each one uses.");
            Assert.That(TextOf(card.ResetRow), Does.Contain("3.0 GB"));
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
            Assert.That(_storage.Resets, Is.Zero, "Only the logs.");
        }

        [UnityTest]
        public IEnumerator Resetting_AsksFirst_AndAFailureIsShown()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AppPage;
            yield return null;
            yield return null;
            DangerZoneCard card = screen.PageAt(SetupScreen.AppPage).Q<DangerZoneCard>();

            _storage.ResetResult = CrudResult.Fail(CrudError.StorageFailed, "disk full");
            Submit(card.ResetButton);
            yield return null;
            Assert.That(_root.Dialogs.IsOpen, Is.True);
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_storage.Resets, Is.EqualTo(1));
            Assert.That(card.Q<StatusChip>().resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "The app keeps running, and says it failed.");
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
            public int Resets;
            public CrudResult ResetResult = CrudResult.Success;

            public Task<long> DataSizeAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(3L * 1024 * 1024 * 1024);
            }

            public Task<long> LogSizeAsync(CancellationToken cancellationToken)
            {
                Measured++;
                return Task.FromResult(2L * 1024 * 1024);
            }

            public Task<CrudResult> DeleteLogsAsync()
            {
                LogsDeleted++;
                return Task.FromResult(CrudResult.Success);
            }

            public CrudResult ResetAndQuit()
            {
                Resets++;
                return ResetResult;
            }
        }
    }
}
