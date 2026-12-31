using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.Shortcuts;

namespace VirtualVessel.UI.Tests
{
    /// <summary>Going between scenes, and making them (docs/&lt;lang&gt;/ui/screens/stream-screen.md 6).</summary>
    public sealed class ScenesPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeStageScenes _scenes;
        private FakeSceneKeys _keys;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _scenes = new FakeStageScenes();
            _keys = new FakeSceneKeys();
            _host = new GameObject(nameof(ScenesPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { StreamPreview = new LiveSetupPanelTests.BlankPreview(), FrameSources = LiveSetupPanelTests.PlacedSource.Samples(), StreamParts = new FakeStreamParts(), Scenes = _scenes, Shortcuts = _keys }));
            _root.Settings.SetLanguage("ja");
            _root.Shell.Open("live");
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

        private LiveScreen Live => (LiveScreen)_root.Shell.Host.GetScreen("live");

        private ScenesPanel Panel => Editor.Scenes;

        [UnityTest]
        public IEnumerator AnAddedScene_IsShown_AndBothScreensGoBetweenThem()
        {
            Assert.That(Panel.Buttons.Buttons.Select(Text), Is.EqualTo(new[] { "シーン 1" }));
            Assert.That(Panel.Settings.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "One scene has nothing to set.");
            Assert.That(Panel.Contents.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Nor another scene's contents to tell apart.");
            Assert.That(Live.Scenes.GetFirstAncestorOfType<Card>().style.display.value, Is.EqualTo(DisplayStyle.None), "One scene has nothing to choose.");

            Press(Panel.AddButton);
            yield return null;
            Assert.That(Panel.Buttons.Buttons.Select(Text), Is.EqualTo(new[] { "シーン 1", "シーン 2" }));
            Assert.That(Checked(Panel.Buttons), Is.EqualTo(new[] { false, true }), "By a mark, not by color alone.");
            Assert.That(Panel.NameInput.value, Is.EqualTo("シーン 2"));
            Assert.That(Panel.Contents.Label.text, Is.EqualTo("「シーン 2」の中身"));

            _root.Shell.Open("live");
            yield return null;
            Assert.That(Live.Scenes.GetFirstAncestorOfType<Card>().resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Press(Live.Scenes.Buttons[0]);
            yield return null;
            Assert.That(_scenes.Current.Value, Is.EqualTo(SceneRules.FirstId));
            Assert.That(Checked(Live.Scenes), Is.EqualTo(new[] { true, false }));
            Assert.That(Checked(Panel.Buttons), Is.EqualTo(new[] { true, false }));
        }

        [UnityTest]
        public IEnumerator TheSceneShown_IsNamed_Moved_AndDeletedOnceConfirmed()
        {
            Press(Panel.AddButton);
            yield return null;
            Panel.NameInput.value = "雑談 ";
            yield return null;
            Assert.That(Text(Panel.Buttons.Buttons[1]), Is.EqualTo("雑談"));
            Assert.That(Panel.NameInput.value, Is.EqualTo("雑談 "), "The space just typed stays, so the next word can follow.");

            Assert.That((Panel.EarlierButton.enabledSelf, Panel.LaterButton.enabledSelf), Is.EqualTo((true, false)));
            Press(Panel.EarlierButton);
            yield return null;
            Assert.That(Panel.Buttons.Buttons.Select(Text), Is.EqualTo(new[] { "雑談", "シーン 1" }));
            Panel.NameInput.value = string.Empty;
            yield return null;
            Assert.That(Panel.Buttons.Buttons.Select(Text), Is.EqualTo(new[] { "シーン 1", "シーン 1" }), "One without a name still says something.");
            Assert.That(Panel.Contents.Label.text, Is.EqualTo("「シーン 1」の中身"));
            Panel.NameInput.value = "雑談";
            yield return null;
            Assert.That((Panel.EarlierButton.enabledSelf, Panel.LaterButton.enabledSelf), Is.EqualTo((false, true)));

            Assert.That(Panel.DeleteButton.Variant, Is.EqualTo(ButtonVariant.Danger));
            Press(Panel.DeleteButton);
            yield return null;
            Assert.That(_scenes.Scenes.Value.Count, Is.EqualTo(2), "Not before the answer.");
            Press(_root.Dialogs.Current.Confirm);
            yield return new WaitForSeconds(0.5f);
            Assert.That(Panel.Buttons.Buttons.Select(Text), Is.EqualTo(new[] { "シーン 1" }));
            Assert.That(Panel.Settings.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator AtTheLimit_NoneCanBeAdded_AndTheButtonsWrap()
        {
            while (_scenes.Scenes.Value.Count < SceneRules.MaxScenes)
            {
                _scenes.Add("A scene with a long name " + _scenes.Scenes.Value.Count);
            }

            yield return null;
            yield return null;
            Assert.That(Panel.AddButton.enabledSelf, Is.False);
            Assert.That(Panel.Buttons.Buttons.All(button => button.worldBound.xMax <= Panel.worldBound.xMax + 1f), Is.True);
            Assert.That(Panel.AddButton.worldBound.xMax, Is.LessThanOrEqualTo(Panel.worldBound.xMax + 1f));
        }

        [UnityTest]
        public IEnumerator KeysGoToOneScene_AndAreToldWhenAnotherAppHasThem()
        {
            Press(Panel.AddButton);
            yield return null;
            Give("Alpha1");
            yield return null;
            Assert.That(_scenes.Scenes.Value[1].Shortcut, Is.EqualTo("Ctrl+1"));
            Assert.That(Panel.Shortcut.Button.PlainText, Is.EqualTo("Ctrl+1"));
            Assert.That(Panel.ShortcutProblem.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            Press(Panel.AddButton);
            yield return null;
            Assert.That(_scenes.Scenes.Value[2].Shortcut, Is.Null, "A copy does not take the keys.");
            Give("Alpha1");
            yield return null;
            Assert.That(_scenes.Scenes.Value[2].Shortcut, Is.Null);
            Assert.That((Panel.ShortcutProblem.TextKey, Panel.ShortcutProblem.resolvedStyle.display), Is.EqualTo((SceneStrings.ShortcutTaken, DisplayStyle.Flex)));

            _scenes.Use(_scenes.Scenes.Value[1].Id);
            yield return null;
            Assert.That(Panel.ShortcutProblem.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "It was about the other scene.");
            _keys.Refused = new[] { KeyChord.Parse("Ctrl+1").Value };
            yield return new WaitForSeconds(0.8f);
            Assert.That((Panel.ShortcutProblem.TextKey, Panel.ShortcutProblem.resolvedStyle.display), Is.EqualTo((ShortcutStrings.HeldElsewhere, DisplayStyle.Flex)));

            Panel.Shortcut.Start();
            Panel.Shortcut.Take(KeyCode.Delete, false, false, false);
            yield return null;
            Assert.That(_scenes.Scenes.Value[1].Shortcut, Is.Null);
            Assert.That(Panel.ShortcutProblem.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator TheShortcut_StaysWhereItIs_WhateverItSays()
        {
            Press(Panel.AddButton);
            yield return null;
            yield return null;
            Rect none = Panel.Shortcut.Button.worldBound;
            Rect next = Panel.EarlierButton.worldBound;
            Panel.Shortcut.Start();
            yield return null;
            yield return null;
            Assert.That((Panel.Shortcut.Button.worldBound, Panel.EarlierButton.worldBound), Is.EqualTo((none, next)), "Waiting for keys.");

            // The longest keys there are.
            Panel.Shortcut.Take(KeyCode.F12, true, true, true);
            yield return null;
            yield return null;
            Assert.That(Panel.Shortcut.Button.PlainText, Does.StartWith("Ctrl+Alt+Shift+"));
            Assert.That((Panel.Shortcut.Button.worldBound, Panel.EarlierButton.worldBound), Is.EqualTo((none, next)));
            TextElement text = Panel.Shortcut.Button.Query<TextElement>().ToList().Single(element => element.text == Panel.Shortcut.Button.PlainText);
            Assert.That(text.MeasureTextSize(text.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x, Is.LessThanOrEqualTo(text.contentRect.width + 1f), "It fits.");
        }

        private void Give(string key)
        {
            Panel.Shortcut.Start();
            Panel.Shortcut.Take((KeyCode)Enum.Parse(typeof(KeyCode), key), true, false, false);
        }

        [Test]
        public void ANewName_HasTheFirstNumberNotTaken()
        {
            Assert.That(ScenesPanel.NewName("Scene", new[] { string.Empty }), Is.EqualTo("Scene 2"));
            Assert.That(ScenesPanel.NewName("Scene", new[] { "Scene 2", "Scene 4" }), Is.EqualTo("Scene 3"));
        }

        private static bool[] Checked(SceneButtons buttons)
        {
            return buttons.Buttons.Select(button => button.Q(className: SceneButtons.CheckClass).style.display.value == DisplayStyle.Flex).ToArray();
        }

        private static string Text(ActionButton button)
        {
            return button.DisplayedText;
        }

        private static void Press(VisualElement target)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = target;
            target.SendEvent(submit);
        }
    }

    /// <summary>Keys no one presses.</summary>
    internal sealed class FakeSceneKeys : IGlobalShortcuts
    {
        public event Action<KeyChord> Pressed
        {
            add
            {
            }

            remove
            {
            }
        }

        public event Action RefusedChanged
        {
            add
            {
            }

            remove
            {
            }
        }

        public IReadOnlyCollection<KeyChord> Refused { get; set; } = Array.Empty<KeyChord>();

        public bool Paused { get; set; }

        public void Listen(IReadOnlyCollection<KeyChord> chords)
        {
        }

        public void Dispose()
        {
        }
    }

    /// <summary>Scenes with Stage's own rules, over settings only.</summary>
    internal sealed class FakeStageScenes : IStageScenes
    {
        private readonly ObservableValue<IReadOnlyList<StageScene>> _scenes = new ObservableValue<IReadOnlyList<StageScene>>(SceneRules.ListOf(new StageSettings()));
        private readonly ObservableValue<string> _current = new ObservableValue<string>(SceneRules.FirstId);
        private StageSettings _settings = new StageSettings();

        public event Action Changing;

        public IReadOnlyObservable<IReadOnlyList<StageScene>> Scenes => _scenes;

        public IReadOnlyObservable<string> Current => _current;

        public IReadOnlyObservable<string> Target => _current;

        /// <summary>Two scenes, for screens that are only looked at.</summary>
        public static FakeStageScenes Samples()
        {
            var scenes = new FakeStageScenes();
            scenes.Rename(SceneRules.FirstId, "ゲーム");
            scenes.Add("雑談");
            return scenes;
        }

        public CrudResult Use(string id)
        {
            Changing?.Invoke();
            return Take(SceneRules.Switched(_settings, id));
        }

        public CrudResult<StageScene> Add(string name)
        {
            string id = SceneRules.NewId(Guid.NewGuid());
            Changing?.Invoke();
            Take(SceneRules.Added(_settings, id, name));
            return CrudResult<StageScene>.Success(_scenes.Value.Single(scene => scene.Id == id));
        }

        public CrudResult Rename(string id, string name) => Take(SceneRules.Renamed(_settings, id, name));

        public CrudResult SetTransition(string id, string transition) => Take(SceneRules.WithTransition(_settings, id, transition));

        public CrudResult SetTransitionOfAll(string transition) => Take(SceneRules.WithTransitionOfAll(_settings, transition));

        public CrudResult SetShortcut(string id, string shortcut) => Take(SceneRules.WithShortcut(_settings, id, shortcut));

        public CrudResult Move(string id, int step) => Take(SceneRules.Moved(_settings, id, step));

        public CrudResult Delete(string id)
        {
            if (id == _current.Value)
            {
                Use(SceneRules.NeighborOf(_scenes.Value, id));
            }

            return Take(SceneRules.Without(_settings, id));
        }

        private CrudResult Take(StageSettings settings)
        {
            _settings = settings;
            _scenes.Value = SceneRules.ListOf(settings);
            _current.Value = SceneRules.CurrentOf(settings);
            return CrudResult.Success;
        }
    }
}
