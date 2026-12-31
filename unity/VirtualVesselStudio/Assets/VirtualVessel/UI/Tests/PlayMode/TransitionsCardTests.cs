using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Screens;

namespace VirtualVessel.UI.Tests
{
    /// <summary>Choosing and registering the transitions between scenes (docs/&lt;lang&gt;/ui/screens/stream-screen.md 7).</summary>
    public sealed class TransitionsCardTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeStageScenes _scenes;
        private FakeStageTransitions _transitions;
        private FakeFiles _files;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _scenes = new FakeStageScenes();
            _transitions = new FakeStageTransitions();
            _files = new FakeFiles { Path = "C:/swoosh.webm" };
            _host = new GameObject(nameof(TransitionsCardTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { StreamPreview = new LiveSetupPanelTests.BlankPreview(), FrameSources = LiveSetupPanelTests.PlacedSource.Samples(), StreamParts = new FakeStreamParts(), Scenes = _scenes, Transitions = _transitions, FileDialog = _files }));
            _root.Settings.SetLanguage("ja");
            _root.Shell.Open("stream-screen");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            // The settings save in the background, and a file being written cannot be deleted.
            _root.Settings.FlushAsync().Wait();
            UnityEngine.Object.Destroy(_host);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        private StreamScreenEditor Editor => (StreamScreenEditor)_root.Shell.Host.GetScreen("stream-screen");

        private TransitionsCard Card => Editor.Transitions;

        [UnityTest]
        public IEnumerator AVideo_IsRegistered_Set_Tried_AndDeletedOnceConfirmed()
        {
            Assert.That(Card.Usual.DisplayedText, Is.EqualTo("フェード"));
            Assert.That(Visible(Card.Item), Is.False, "Nothing is registered.");
            _transitions.Next = FakeStageTransitions.Video("swoosh", 2);
            Press(Card.RegisterButton);
            yield return null;
            Assert.That(_files.Extensions, Is.EquivalentTo(new[] { ".png", ".jpg", ".jpeg", ".mp4", ".webm" }));
            Assert.That((Visible(Card.Item), Visible(Card.Length), Visible(Card.SwapAt), Visible(Card.Volume)), Is.EqualTo((true, false, true, true)));
            Assert.That(Visible(Card.Told), Is.False);
            Assert.That((Card.NameInput.value, Card.SwapAt.HighValue, Card.SwapAt.value), Is.EqualTo(("swoosh", 2f, 1f)));

            Card.SwapAt.value = 0.7f;
            Card.Volume.value = -10f;
            Card.NameInput.value = "シュッ ";
            yield return null;
            SavedTransition item = _transitions.Items.Value.Single();
            Assert.That((item.Name, Math.Round(item.SwapAt, 3), item.GainDb), Is.EqualTo(("シュッ", 0.7, -10f)));
            Assert.That(Card.NameInput.value, Is.EqualTo("シュッ "), "The space just typed stays.");

            Card.Usual.value = item.Id;
            yield return null;
            Assert.That((_transitions.Usual.Value, Card.Usual.DisplayedText), Is.EqualTo((item.Id, "シュッ")));
            Press(Card.TryButton);
            Assert.That(_transitions.Tried, Is.EqualTo(new[] { item.Id }));

            Press(Card.DeleteButton);
            yield return null;
            Assert.That(_transitions.Items.Value.Count, Is.EqualTo(1), "Not before the answer.");
            Press(_root.Dialogs.Current.Confirm);
            yield return new WaitForSeconds(0.5f);
            Assert.That(_transitions.Items.Value, Is.Empty);
            Assert.That(Card.Usual.DisplayedText, Is.EqualTo("フェード"));
            Assert.That(Visible(Card.Item), Is.False);
        }

        [UnityTest]
        public IEnumerator Registering_SaysThatItTakesTime_AndWhyItFailed()
        {
            _transitions.Pending = new TaskCompletionSource<TransitionRegistration>();
            Press(Card.RegisterButton);
            yield return null;
            Assert.That((Visible(Card.Told), Card.Told.TextKey, Card.RegisterButton.enabledSelf), Is.EqualTo((true, TransitionStrings.Registering, false)));
            _transitions.Pending.SetResult(new TransitionRegistration(TransitionProblem.TooLong, "31 s"));
            yield return null;
            Assert.That((Card.Told.TextKey, Card.Told.Status, Card.RegisterButton.enabledSelf), Is.EqualTo((TransitionStrings.ProblemTooLong, StatusKind.Error, true)));

            _transitions.Pending = null;
            _transitions.Next = FakeStageTransitions.Video("quiet", 2, hasSound: false);
            _transitions.SoundLost = true;
            Press(Card.RegisterButton);
            yield return null;
            Assert.That((Card.Told.TextKey, Card.Told.Status, Visible(Card.Volume)), Is.EqualTo((TransitionStrings.SoundLost, StatusKind.Warning, false)));

            _files.Path = null;
            Press(Card.RegisterButton);
            yield return null;
            Assert.That(_transitions.Items.Value.Count, Is.EqualTo(1), "Cancelled.");
        }

        [UnityTest]
        public IEnumerator AScene_CanComeWithItsOwn()
        {
            _transitions.Add(FakeStageTransitions.Picture("cat", 1.5));
            _scenes.Add("雑談");
            yield return null;
            SelectField choice = Editor.Scenes.TransitionChoice;
            Assert.That(choice.DisplayedText, Is.EqualTo("いつもの演出"));
            Assert.That(choice.Choices.Count, Is.EqualTo(4));

            string cat = _transitions.Items.Value.Single().Id;
            choice.value = cat;
            yield return null;
            Assert.That(_scenes.Scenes.Value.Select(scene => scene.Transition), Is.EqualTo(new[] { null, cat }));
            Task<CrudResult> deleting = _transitions.DeleteAsync(cat);
            yield return new WaitUntil(() => deleting.IsCompleted);
            Assert.That(choice.DisplayedText, Is.EqualTo("いつもの演出"), "Its own is gone.");

            _scenes.SetTransition(_scenes.Current.Value, TransitionRules.None);
            yield return null;
            Assert.That(choice.DisplayedText, Is.EqualTo("なし（すぐ切り替え）"));
            choice.value = choice.Choices[0].Id;
            Assert.That(_scenes.Scenes.Value[1].Transition, Is.Null);
        }

        [Test]
        public void ThoseNamedAlike_AreToldApart()
        {
            SavedTransition[] items = { FakeStageTransitions.Picture("a", 1), FakeStageTransitions.Picture("a", 1), FakeStageTransitions.Picture(string.Empty, 1) };
            Assert.That(TransitionsCard.ItemChoices(items).Select(choice => choice.Text ?? choice.TextKey), Is.EqualTo(new[] { "a", "a (2)", TransitionStrings.UnnamedPicture }));
        }

        private static bool Visible(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }

            return true;
        }

        private static void Press(VisualElement target)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = target;
            target.SendEvent(submit);
        }

        private sealed class FakeFiles : IFileDialog
        {
            public string Path { get; set; }

            public IReadOnlyList<string> Extensions { get; private set; }

            public Task<string> OpenAsync(FileDialogOptions options)
            {
                Extensions = options.Filters.Single().Extensions;
                return Task.FromResult(Path);
            }

            public Task<string> PickFolderAsync(string title)
            {
                return Task.FromResult<string>(null);
            }
        }
    }

    /// <summary>Transitions kept in memory only.</summary>
    internal sealed class FakeStageTransitions : IStageTransitions
    {
        private readonly ObservableValue<IReadOnlyList<SavedTransition>> _items = new ObservableValue<IReadOnlyList<SavedTransition>>(Array.Empty<SavedTransition>());
        private readonly ObservableValue<string> _usual = new ObservableValue<string>(TransitionRules.Fade);

        public IReadOnlyObservable<IReadOnlyList<SavedTransition>> Items => _items;

        public IReadOnlyObservable<string> Usual => _usual;

        public List<string> Tried { get; } = new List<string>();

        /// <summary>What the next file is registered as.</summary>
        public SavedTransition Next { get; set; }

        public bool SoundLost { get; set; }

        /// <summary>Answers a registration later.</summary>
        public TaskCompletionSource<TransitionRegistration> Pending { get; set; }

        /// <summary>A picture and a video, for screens that are only looked at.</summary>
        public static FakeStageTransitions Samples()
        {
            var transitions = new FakeStageTransitions();
            transitions.Add(Video("シュッと横切る動画", 2));
            transitions.Add(Picture("休憩中の画像", 1.5));
            transitions.SetUsual(transitions.Items.Value[0].Id);
            return transitions;
        }

        public static SavedTransition Picture(string name, double seconds)
        {
            return new SavedTransition(TransitionRules.NewId(Guid.NewGuid()), TransitionKind.Picture, name, "file.png", seconds, 0, 0f, false, default);
        }

        public static SavedTransition Video(string name, double seconds, bool hasSound = true)
        {
            return new SavedTransition(TransitionRules.NewId(Guid.NewGuid()), TransitionKind.Video, name, "file.webm", seconds, seconds / 2, 0f, hasSound, default);
        }

        public void Add(SavedTransition item)
        {
            _items.Value = _items.Value.Append(item).ToArray();
        }

        public CrudResult SetUsual(string choice)
        {
            _usual.Value = choice;
            return CrudResult.Success;
        }

        public Task<TransitionRegistration> RegisterAsync(string path)
        {
            if (Pending != null)
            {
                return Pending.Task;
            }

            Add(Next);
            return Task.FromResult(new TransitionRegistration(Next, SoundLost));
        }

        public CrudResult Update(SavedTransition item)
        {
            _items.Value = _items.Value.Select(other => other.Id == item.Id ? item : other).ToArray();
            return CrudResult.Success;
        }

        public Task<CrudResult> DeleteAsync(string id)
        {
            _items.Value = _items.Value.Where(item => item.Id != id).ToArray();
            _usual.Value = TransitionRules.UsualOf(_usual.Value, _items.Value.Select(item => item.Id));
            return Task.FromResult(CrudResult.Success);
        }

        public CrudResult Try(string choice)
        {
            Tried.Add(choice);
            return CrudResult.Success;
        }
    }
}
