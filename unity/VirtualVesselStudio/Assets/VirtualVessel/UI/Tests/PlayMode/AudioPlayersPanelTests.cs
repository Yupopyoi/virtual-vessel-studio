using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Audio.Playback;
using VirtualVessel.Core.Time;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>BGM and SE on the live screen (BGM and SE detailed design; live.md 2).</summary>
    public sealed class AudioPlayersPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private AudioClipCardTests.FakeClips _clips;
        private AudioClipCardTests.FakeBgm _bgm;
        private AudioClipCardTests.FakeEffects _effects;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _clips = new AudioClipCardTests.FakeClips();
            _clips.Add(AudioClipKind.Bgm, "bgm-1", "Fluffy afternoon", 47);
            _clips.Add(AudioClipKind.Bgm, "bgm-2", "Waltz", 72);
            _clips.Add(AudioClipKind.SoundEffect, "se-1", "<b>Ding</b>", 2);
            _bgm = new AudioClipCardTests.FakeBgm();
            _effects = new AudioClipCardTests.FakeEffects();
            _host = new GameObject(nameof(AudioPlayersPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices
            {
                AudioClips = _clips,
                Bgm = _bgm,
                SoundEffects = _effects,
            }));
            _root.Shell.Open("live");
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
        public IEnumerator ATrack_IsChosen_Played_AndStopped()
        {
            AudioPlayersPanel panel = _root.Content.Q<AudioPlayersPanel>();
            yield return null;

            Assert.That(panel.Tracks.Choices.Select(c => c.Id), Is.EqualTo(new[] { "bgm-1", "bgm-2" }));
            Assert.That(panel.Tracks.value, Is.EqualTo("bgm-1"), "The first, until another is chosen.");
            panel.Tracks.value = "bgm-2";
            Submit(panel.PlayButton);
            Assert.That(_bgm.Played, Is.EqualTo(("bgm-2", true)));

            _bgm.Set(new BgmStatus(BgmPlayState.Playing, "bgm-2"));
            yield return null;
            Assert.That(panel.PlayButton.TextKey, Is.EqualTo(AudioPlayersStrings.Stop));
            Assert.That(panel.State.style.visibility.value, Is.EqualTo(Visibility.Visible), "Playing, by shape and text.");

            // Another track can be chosen while one plays: the button switches to it (BGM and SE detailed design 8.5).
            Assert.That(panel.Tracks.enabledSelf, Is.True);
            panel.Tracks.value = "bgm-1";
            yield return null;
            Assert.That(panel.PlayButton.TextKey, Is.EqualTo(AudioPlayersStrings.Switch));
            Submit(panel.PlayButton);
            Assert.That(_bgm.Played, Is.EqualTo(("bgm-1", true)), "Switched, not stopped.");
            _bgm.Set(new BgmStatus(BgmPlayState.Playing, "bgm-1"));
            yield return null;
            Assert.That(panel.PlayButton.TextKey, Is.EqualTo(AudioPlayersStrings.Stop));

            Submit(panel.PlayButton);
            Assert.That(_bgm.Stopped, Is.True);
            _bgm.Set(new BgmStatus(BgmPlayState.Idle, null));
            yield return null;
            Assert.That(panel.State.style.visibility.value, Is.EqualTo(Visibility.Hidden), "Hidden, keeping its place.");
            Assert.That(panel.State.style.display.value, Is.Not.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator EachEffect_HasAButton_ThatPlaysOnceLoaded()
        {
            AudioPlayersPanel panel = _root.Content.Q<AudioPlayersPanel>();
            yield return null;

            ActionButton ding = panel.EffectButtons.Single();
            Assert.That(ding.DisplayedText, Is.EqualTo("<b>Ding</b>"), "The user's name, as it is.");
            Assert.That(ding.enabledSelf, Is.False, "Not loaded yet.");
            _effects.Ready.Add("se-1");
            yield return new WaitForSeconds(0.35f);
            Assert.That(ding.enabledSelf, Is.True);
            Submit(ding);
            Submit(ding);
            Assert.That(_effects.Played, Is.EqualTo(new[] { "se-1", "se-1" }));
            Submit(panel.StopEffectsButton);
            Assert.That(_effects.Stops, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TheEffects_AreNotUnderTheButtonThatStopsThem([Values("ja", "en")] string locale)
        {
            AudioPlayersPanel panel = _root.Content.Q<AudioPlayersPanel>();
            _clips.Add(AudioClipKind.SoundEffect, "se-2", "Applause", 1);
            _clips.Add(AudioClipKind.SoundEffect, "se-3", "Drum roll", 1);

            // Another language reads the library again.
            _root.Localizer.SetLocale(locale == "ja" ? "en" : "ja");
            _root.Localizer.SetLocale(locale);
            yield return null;
            yield return null;

            Assert.That(panel.EffectButtons.Count, Is.EqualTo(3));
            foreach (ActionButton effect in panel.EffectButtons)
            {
                Assert.That(effect.worldBound.width, Is.GreaterThan(0f));
                Assert.That(effect.worldBound.Overlaps(panel.StopEffectsButton.worldBound), Is.False, effect.PlainText);
                Assert.That(effect.worldBound.xMax, Is.LessThanOrEqualTo(effect.parent.worldBound.xMax + 0.5f), $"{effect.PlainText} {effect.worldBound} in {effect.parent.worldBound}, panel {panel.worldBound}");
            }
        }

        [UnityTest]
        public IEnumerator AnEffectsKeys_AreInItsTooltip()
        {
            AudioPlayersPanel panel = _root.Content.Q<AudioPlayersPanel>();
            _clips.Add(AudioClipKind.SoundEffect, "se-2", "Chime", 1, shortcut: "ctrl+alt+2");
            _root.Localizer.SetLocale("en");
            yield return null;

            Assert.That(panel.EffectButtons.Select(b => b.Shortcut), Is.EqualTo(new[] { null, "Ctrl+Alt+2" }));
        }

        [UnityTest]
        public IEnumerator ABuiltInsName_FollowsTheScreensLanguage()
        {
            AudioPlayersPanel panel = _root.Content.Q<AudioPlayersPanel>();
            _clips.Add(AudioClipKind.SoundEffect, "se-2", "キラキラ１", 1, new Dictionary<string, string> { ["ja"] = "キラキラ１", ["en"] = "Sparkle 1" });
            _root.Localizer.SetLocale("en");
            yield return null;
            Assert.That(panel.EffectButtons.Select(b => b.PlainText), Is.EqualTo(new[] { "<b>Ding</b>", "Sparkle 1" }));

            _root.Localizer.SetLocale("ja");
            yield return null;
            Assert.That(panel.EffectButtons[1].PlainText, Is.EqualTo("キラキラ１"));
        }

        [UnityTest]
        public IEnumerator ATrackStartedOnTheSetupScreen_IsShownAsChosen()
        {
            AudioPlayersPanel panel = _root.Content.Q<AudioPlayersPanel>();
            yield return null;
            Assert.That(panel.Tracks.value, Is.EqualTo("bgm-1"));

            _bgm.Set(new BgmStatus(BgmPlayState.Playing, "bgm-2"));
            yield return null;
            Assert.That(panel.Tracks.value, Is.EqualTo("bgm-2"));
            Assert.That(panel.PlayButton.TextKey, Is.EqualTo(AudioPlayersStrings.Stop));
        }

        [UnityTest]
        public IEnumerator Ducking_IsTurnedOnAndOff_FromTheLiveScreen()
        {
            var audio = new AudioPanelTests.FakeAudio();
            var panel = new AudioPlayersPanel(_clips, _bgm, _effects, audio);
            _root.Content.Add(panel);
            yield return null;
            Assert.That(panel.DuckingToggle.value, Is.False, "Off by default (2026-11-23).");

            panel.DuckingToggle.value = true;
            Assert.That(audio.BgmMix.Value.Ducking, Is.True);
            audio.SetBgmMix(audio.BgmMix.Value.WithDucking(false));
            Assert.That(panel.DuckingToggle.value, Is.False, "A change on the setup screen shows here too.");
            Assert.That(new AudioPlayersPanel(_clips, _bgm, _effects).DuckingToggle, Is.Null, "Left out without audio.");
        }

        [Test]
        public void TheButton_Plays_Stops_OrSwitches()
        {
            Assert.That(AudioPlayersPanel.ActionFor(false, null, "a"), Is.EqualTo(BgmAction.Play));
            Assert.That(AudioPlayersPanel.ActionFor(true, "a", "a"), Is.EqualTo(BgmAction.Stop));
            Assert.That(AudioPlayersPanel.ActionFor(true, "a", "b"), Is.EqualTo(BgmAction.Switch));
            Assert.That(AudioPlayersPanel.ActionFor(true, "a", null), Is.EqualTo(BgmAction.Stop));
        }

        [Test]
        public void TheTime_AndTheTrackShown()
        {
            Assert.That(AudioPlayersPanel.TimeText(0.25f, TimeSpan.FromSeconds(48)), Is.EqualTo("0:12 / 0:48"));
            Assert.That(AudioPlayersPanel.TimeText(null, TimeSpan.FromSeconds(48)), Is.Empty);
            Assert.That(AudioPlayersPanel.ChosenTrack(new[] { "a", "b" }, "b", "a"), Is.EqualTo("b"), "The one playing.");
            Assert.That(AudioPlayersPanel.ChosenTrack(new[] { "a", "b" }, null, "b"), Is.EqualTo("b"), "The one chosen.");
            Assert.That(AudioPlayersPanel.ChosenTrack(new[] { "a", "b" }, null, "gone"), Is.EqualTo("a"), "Else the first.");
            Assert.That(AudioPlayersPanel.ChosenTrack(Array.Empty<string>(), null, null), Is.Null);
        }

        private static void Submit(VisualElement target)
        {
            using (NavigationSubmitEvent evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = target;
                target.SendEvent(evt);
            }
        }
    }
}
