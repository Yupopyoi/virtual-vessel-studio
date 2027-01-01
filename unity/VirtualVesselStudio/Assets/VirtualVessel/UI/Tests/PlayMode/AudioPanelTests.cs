using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Capture;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;
using VirtualVessel.Voice;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The audio Card and the live screen's meters inside the real UI root (audio detailed design 18).</summary>
    public sealed class AudioPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeAudio _audio;
        private FakeSettings _settings;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _audio = new FakeAudio();
            _settings = new FakeSettings();
            _host = new GameObject(nameof(AudioPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Audio = _audio, SystemSettings = _settings }));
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
        public IEnumerator TheCard_ChoosesTheDevice_Gain_AndMute_PerSource()
        {
            AudioCard card = OpenCard();
            yield return null;
            Assert.That(card.Groups.Count, Is.EqualTo(2));
            AudioSourceRow game = card.Groups[1];
            Assert.That(game.Devices.Choices.Select(c => c.Id), Is.EqualTo(new[] { string.Empty, "mic", "board" }), "None first, then the devices.");
            Assert.That(game.Devices.value, Is.EqualTo(string.Empty));

            game.Devices.value = "board";
            game.Gain.value = -4f;
            game.Mute.value = true;

            AudioSourceOptions options = _audio.Game.Options.Value;
            Assert.That((options.DeviceId, options.GainDb, options.Muted), Is.EqualTo(("board", -4f, true)));
            Assert.That(card.Groups[0].Devices.value, Is.EqualTo("mic"), "Each source keeps its own.");

            Assert.That(card.Delay.value, Is.EqualTo(300f), "Recording and streaming 300 ms later by default.");
            card.Delay.value = 200f;
            Assert.That(_audio.StreamDelay.Value, Is.EqualTo(TimeSpan.FromMilliseconds(200)));
        }

        [UnityTest]
        public IEnumerator TheColumns_MakeWayForTheControlsOwnNames_WhenTheCardIsNarrow()
        {
            AudioCard card = OpenCard();
            yield return null;
            card.style.width = 1000;
            yield return null;
            yield return null;
            VisualElement columns = card.Q(className: AudioCard.ColumnsClass);
            VisualElement label = card.Q(className: AudioCard.CellLabelClass);
            Assert.That(columns.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(label.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            AudioSourceRow game = card.Groups[1];
            Assert.That(game.Mute.worldBound.y, Is.EqualTo(game.Meter.worldBound.y).Within(24f), "One row per source.");
            CheckInside(card);

            card.style.width = 400;
            yield return null;
            yield return null;
            Assert.That(columns.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(label.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            CheckInside(card);
        }

        [Test]
        public void TheDevice_IsOnlyShown_WhenTheGameCaptureCardChoosesIt()
        {
            var card = new AudioCard(_audio, _settings, gameDeviceOnCapture: true);
            Assert.That(card.Groups[0].Devices.enabledSelf, Is.True, "The microphone's device is chosen here.");
            Assert.That(card.Groups[1].Devices.enabledSelf, Is.False);
        }

        [Test]
        public void TheGameAudioRow_IsLeftOut_WhenAudioDidNotStart()
        {
            // A plugin of another version left audio without sources, and the whole setup screen failed to build.
            Assert.That(GameAudioRow.CanShow(_audio), Is.True);
            _audio.Started = false;
            Assert.That(GameAudioRow.CanShow(_audio), Is.False);
            Assert.That(GameAudioRow.CanShow(null), Is.False);
        }

        [Test]
        public void Find_MatchesTheVideoDevicesName_InsideTheAudioDevicesName()
        {
            var devices = new[]
            {
                new AudioDevice("camera", "マイク (USB 2.0 Camera)", false),
                new AudioDevice("board", "デジタル オーディオ インターフェイス (MiraBox Capture)", false),
            };

            Assert.That(GameAudioRow.Find(devices, "MiraBox Capture"), Is.EqualTo("board"));
            Assert.That(GameAudioRow.Find(devices, "mirabox-capture"), Is.EqualTo("board"), "Case and punctuation do not count.");
            Assert.That(GameAudioRow.Find(devices, "Other Board"), Is.Null);
            Assert.That(GameAudioRow.Find(devices, null), Is.Null);
        }

        // A video device as the capture Card hands it over; null for none.
        private static CaptureDevice Video(string id, string name)
        {
            return id == null ? null : new CaptureDevice(id, name);
        }

        [Test]
        public void Follow_KeepsAChoiceThatIsTheUsersOwn()
        {
            var devices = new[]
            {
                new AudioDevice("line", "Line In", false),
                new AudioDevice("a", "Audio (Board A)", false),
                new AudioDevice("b", "Audio (Board B)", false),
            };

            Assert.That(GameAudioRow.Follow(devices, string.Empty, Video(null, null), Video("Board A", "Board A")), Is.EqualTo("a"), "Nothing chosen yet.");
            Assert.That(GameAudioRow.Follow(devices, "a", Video("Board A", "Board A"), Video("Board B", "Board B")), Is.EqualTo("b"), "It followed the old board.");
            Assert.That(GameAudioRow.Follow(devices, "line", Video("Board A", "Board A"), Video("Board B", "Board B")), Is.EqualTo("line"), "Chosen on purpose.");
            Assert.That(GameAudioRow.Follow(devices, "a", Video("Board A", "Board A"), Video("Webcam", "Webcam")), Is.EqualTo("a"), "No sound for the new one: nothing to go to.");
        }

        [Test]
        public void Follow_TakesAWindowsOwnSound_AndLetsItGoWithTheWindow()
        {
            var devices = new[]
            {
                new AudioDevice("line", "Line In", false),
                new AudioDevice("a", "Audio (Board A)", false),
            };

            Assert.That(GameAudioRow.Follow(devices, "a", Video("Board A", "Board A"), Video("window:game.exe", "My Game (game.exe)")), Is.EqualTo("app:game.exe"), "From a board to a game's window.");
            Assert.That(GameAudioRow.Follow(devices, string.Empty, Video(null, null), Video("window:game.exe", "My Game (game.exe)")), Is.EqualTo("app:game.exe"), "Nothing chosen yet.");
            Assert.That(GameAudioRow.Follow(devices, "app:game.exe", Video("window:game.exe", "My Game (game.exe)"), Video("window:other.exe", "Other (other.exe)")), Is.EqualTo("app:other.exe"), "From window to window.");
            Assert.That(GameAudioRow.Follow(devices, "app:game.exe", Video("window:game.exe", "My Game (game.exe)"), Video("Board A", "Board A")), Is.EqualTo("a"), "Back to a board.");
            Assert.That(GameAudioRow.Follow(devices, "app:game.exe", Video("window:game.exe", "My Game (game.exe)"), Video(null, null)), Is.Null, "A window's sound does not stay without it.");
            Assert.That(GameAudioRow.Follow(devices, "line", Video("Board A", "Board A"), Video("window:game.exe", "My Game (game.exe)")), Is.EqualTo("app:game.exe"), "A window always brings its own sound.");
            Assert.That(GameAudioRow.Follow(devices, "a", Video("window:old.exe", "Old (old.exe)"), Video("window:game.exe", "My Game (game.exe)")), Is.EqualTo("app:game.exe"), "Even when a board's sound was left from before (2026-11-20).");
        }

        [Test]
        public void ChoicesFor_OffersTheWindowsOwnSound()
        {
            var devices = new[] { new AudioDevice("a", "Audio (Board A)", false) };

            Assert.That(GameAudioRow.ChoicesFor(devices, "Board A", "unused").Select(d => d.Id), Is.EqualTo(new[] { "a" }));
            Assert.That(GameAudioRow.ChoicesFor(devices, "window:game.exe", "Sound of game.exe").Select(d => d.Id), Is.EqualTo(new[] { "a", "app:game.exe" }));
            Assert.That(GameAudioRow.ChoicesFor(devices, "window:game.exe", "Sound of game.exe").Last().Name, Is.EqualTo("Sound of game.exe"));
        }

        [Test]
        public void MonitoredAfter_LeavesOutAGameOnThisPc_WhichThePcPlaysAlready()
        {
            Assert.That(GameAudioRow.MonitoredAfter(true, "a", "app:game.exe"), Is.False, "Heard twice otherwise.");
            Assert.That(GameAudioRow.MonitoredAfter(false, "app:game.exe", "a"), Is.True, "A board is heard through the monitor.");
            Assert.That(GameAudioRow.MonitoredAfter(false, "a", "b"), Is.False, "Between boards the user's choice stays.");
            Assert.That(GameAudioRow.MonitoredAfter(true, "a", "b"), Is.True);
        }

        [Test]
        public void UnlistedName_NamesAProgramsSound()
        {
            Assert.That(AudioCard.UnlistedName(null, "app:game.exe"), Is.EqualTo("game.exe"));
            Assert.That(AudioCard.UnlistedName(null, "{gone}"), Is.EqualTo(AudioStrings.MissingDevice));
        }

        [UnityTest]
        public IEnumerator TheGameCaptureCard_ChoosesTheAudioWithTheVideo()
        {
            var video = new LiveSetupPanelTests.FakeDeviceSource("game", VirtualVessel.Capture.CaptureSourceKind.GameCapture);
            var row = new GameAudioRow(_audio);
            var card = new CaptureSourceCard(video, CaptureStrings.GameTitle, CaptureStrings.ChooseCamera, row);
            _root.Content.Add(card);
            yield return null;
            Assert.That(row.Devices.value, Is.EqualTo(string.Empty));

            card.Devices.value = "Board A";
            yield return null;
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.EqualTo("board"));
            Assert.That(row.Devices.value, Is.EqualTo("board"), "The row shows what the source now uses.");
            Assert.That(video.SelectedDeviceId, Is.EqualTo("Board A"));

            row.Devices.value = string.Empty;
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.Null, "It can be chosen by hand here too.");
        }

        [UnityTest]
        public IEnumerator AWindowChosenBefore_OffersItsOwnSound_InTheAudioRow()
        {
            // As the user found it (2026-11-20): the window saved as the game screen, the board's sound left over.
            var video = new LiveSetupPanelTests.FakeDeviceSource("game", VirtualVessel.Capture.CaptureSourceKind.GameCapture)
            {
                Devices = new[] { new CaptureDevice("window:undertale.exe", "UNDERTALE (undertale.exe)") },
            };
            video.SelectDevice("window:undertale.exe");
            _audio.Game.SetOptions(_audio.Game.Options.Value.WithDevice("board").WithMonitored(true));
            var row = new GameAudioRow(_audio);
            _root.Content.Add(new CaptureSourceCard(video, CaptureStrings.GameTitle, CaptureStrings.ChooseCamera, row, offersWindows: true));
            yield return null;
            Assert.That(row.Devices.Choices.Select(c => c.Id), Does.Contain("app:undertale.exe"));

            row.Devices.value = "app:undertale.exe";
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.EqualTo("app:undertale.exe"));
            Assert.That(_audio.Game.Options.Value.Monitored, Is.False, "Chosen by hand, it is not heard twice either.");
        }

        [UnityTest]
        public IEnumerator TheGameCaptureCard_OffersWindowsOnThisPc_WithTheGamesOwnSound()
        {
            var video = new LiveSetupPanelTests.FakeDeviceSource("game", VirtualVessel.Capture.CaptureSourceKind.GameCapture)
            {
                Devices = new[] { new CaptureDevice("Board A", "Board A"), new CaptureDevice("window:game.exe", "My Game (game.exe)") },
            };
            _audio.Game.SetOptions(_audio.Game.Options.Value.WithMonitored(true));
            var row = new GameAudioRow(_audio);
            var card = new CaptureSourceCard(video, CaptureStrings.GameTitle, CaptureStrings.ChooseCamera, row, offersWindows: true);
            _root.Content.Add(card);
            yield return null;
            Assert.That(card.Input.value, Is.EqualTo(CaptureSourceCard.BoardInput), "Capture boards at first.");
            Assert.That(card.Devices.Choices.Select(c => c.Id), Is.EqualTo(new[] { string.Empty, "Board A" }));

            // The board first, as a user who had one: its sound must not stay once a window is chosen (2026-11-20).
            card.Devices.value = "Board A";
            yield return null;
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.EqualTo("board"));

            card.Input.value = CaptureSourceCard.WindowInput;
            yield return null;
            Assert.That(video.SelectedDeviceId, Is.Null, "The board is let go.");
            Assert.That(card.Devices.Choices.Select(c => c.Id), Is.EqualTo(new[] { string.Empty, "window:game.exe" }), "Only the windows.");

            card.Devices.value = "window:game.exe";
            yield return null;
            Assert.That(video.SelectedDeviceId, Is.EqualTo("window:game.exe"));
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.EqualTo("app:game.exe"), "The game's own sound.");
            Assert.That(_audio.Game.Options.Value.Monitored, Is.False, "The PC plays it already; not heard twice.");
            Assert.That(row.Devices.Choices.Last().Id, Is.EqualTo("app:game.exe"));

            card.Input.value = CaptureSourceCard.BoardInput;
            yield return null;
            Assert.That(video.SelectedDeviceId, Is.Null, "A window is let go for a board to be chosen.");
            Assert.That(_audio.Game.Options.Value.DeviceId, Is.Null, "Its sound goes with it.");
            Assert.That(_audio.Game.Options.Value.Monitored, Is.True, "A board is heard through the monitor again.");
        }

        [UnityTest]
        public IEnumerator TheMonitor_HasItsOwnOutputAndVolume_AndEachSourceChoosesToBeHeard()
        {
            AudioCard card = OpenCard();
            yield return null;
            Assert.That(card.Monitor.Devices.value, Is.EqualTo("speakers"));

            card.Monitor.Devices.value = "phones";
            card.Monitor.Gain.value = -12f;
            Assert.That(_audio.Monitor.Options.Value.DeviceId, Is.EqualTo("phones"));
            Assert.That(_audio.Monitor.Options.Value.GainDb, Is.EqualTo(-12f));

            card.Groups[1].Monitored.value = true;
            Assert.That(_audio.Game.Options.Value.Monitored, Is.True);
            Assert.That(_audio.Microphone.Options.Value.Monitored, Is.False, "Only the chosen source.");
        }

        [UnityTest]
        public IEnumerator Explanations_AreBehindHelpHints_NotLinesUnderTheTable()
        {
            AudioCard card = OpenCard();
            yield return null;
            List<string> hints = card.Query<HelpHint>().ToList().Select(h => h.TooltipKey).Where(k => k != null).Distinct().ToList();

            Assert.That(hints, Is.EquivalentTo(new[]
            {
                AudioStrings.DeviceHelp, AudioStrings.GainHelp, AudioStrings.MonitoredHelp, AudioStrings.DenoiseHelp,
                AudioStrings.MuteHelp, AudioStrings.LevelHelp, AudioStrings.MonitorHelp, AudioStrings.DelayHelp,
            }));
            Assert.That(card.Query<HelpHint>().ToList().Where(h => h.TooltipKey != null).All(h => h.focusable), Is.True, "Reachable from the keyboard.");
            Assert.That(card.Query<Label>().ToList().Where(l => l.ClassListContains(AudioCard.NoteClass)), Is.Empty, "No notes under the table.");
        }

        [UnityTest]
        public IEnumerator NoiseRemoval_IsOnTheMicrophonesRow_Only()
        {
            AudioCard card = OpenCard();
            yield return null;
            Assert.That(card.Groups[1].Denoise, Is.Null, "The game is left as it is.");
            card.Groups[0].Denoise.value = true;

            Assert.That(_audio.Microphone.Options.Value.Denoise, Is.True);
            card.Groups[0].Denoise.value = false;
            Assert.That(_audio.Microphone.Options.Value.Denoise, Is.False);
        }

        [UnityTest]
        public IEnumerator AProblem_SaysWhatToDo_AndDeniedAccessOpensWindowsSettings()
        {
            AudioCard card = OpenCard();
            AudioSourceRow microphone = card.Groups[0];
            _audio.Microphone.Report(AudioSourceState.Running, AudioProblem.None);
            yield return null;
            Assert.That((microphone.Status.Status, microphone.Status.TextKey), Is.EqualTo((StatusKind.Success, AudioStrings.Running)));
            Assert.That(microphone.PrivacyButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            _audio.Microphone.Report(AudioSourceState.Error, AudioProblem.AccessDenied);
            yield return null;
            Assert.That((microphone.Status.Status, microphone.ProblemKey), Is.EqualTo((StatusKind.Error, AudioStrings.ProblemAccessDenied)), "A shape and text, never color alone.");
            Assert.That(microphone.PrivacyButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Submit(microphone.PrivacyButton);
            yield return null;
            Assert.That(_settings.Opened, Is.EqualTo(1));

            _audio.Microphone.Report(AudioSourceState.Unavailable, AudioProblem.None);
            yield return null;
            Assert.That(microphone.ProblemKey, Is.EqualTo(AudioStrings.ProblemNotFound));
            Assert.That(microphone.PrivacyButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator TheLiveScreen_ShowsTheLevels_AndMutesFromTheButton()
        {
            _root.Shell.Open("live");
            yield return null;
            AudioStrip strip = _root.Content.Q<LiveScreen>().Audio;
            Assert.That(strip, Is.Not.Null);
            Assert.That(strip.MuteButtons.Count, Is.EqualTo(3), "The microphone, the game, and the monitor.");

            _audio.Microphone.Peak = -6f;
            yield return new WaitForSeconds(0.25f);
            Assert.That(strip.Meters[0].Level, Is.EqualTo(0.9f).Within(0.01f));

            IconButton mute = strip.MuteButtons[0];
            Assert.That(mute.IconName, Is.EqualTo(IconName.Mic));
            Submit(mute);
            yield return null;
            Assert.That(_audio.Microphone.Options.Value.Muted, Is.True);
            Assert.That(mute.IconName, Is.EqualTo(IconName.MicOff), "Muted shows by the icon's shape.");
            Assert.That(mute.TooltipKey, Is.EqualTo(AudioStrings.LiveUnmute));
        }

        [UnityTest]
        public IEnumerator TheLiveScreen_ChangesTheVolumeOfEachSource()
        {
            _root.Shell.Open("live");
            yield return null;
            AudioStrip strip = _root.Content.Q<LiveScreen>().Audio;
            strip.Volumes[0].value = -6f;
            strip.Volumes[1].value = -10f;
            yield return null;
            Assert.That((_audio.Microphone.Options.Value.GainDb, _audio.Game.Options.Value.GainDb), Is.EqualTo((-6f, -10f)));
            Assert.That(_audio.Monitor.Options.Value.GainDb, Is.Zero, "Each on its own.");
            Assert.That(strip.Volumes[0].LabelKey, Is.EqualTo(AudioStrings.LiveNameOf(AudioSourceRole.Microphone)));

            _audio.Microphone.SetOptions(_audio.Microphone.Options.Value.WithGain(2f));
            Assert.That(strip.Volumes[0].value, Is.EqualTo(2f), "It follows the mixer on the setup screen.");
        }

        [UnityTest]
        public IEnumerator TheBgmAndTheSoundEffects_HaveTheirOwnVolumes()
        {
            var music = new FakeSource("music", AudioSourceRole.Music, null);
            var effects = new FakeSource("se", AudioSourceRole.SoundEffect, null);
            var strip = new AudioStrip(new FakeAudio { More = new IAudioSource[] { music, effects } });
            _root.Content.Add(strip);
            yield return null;

            strip.Volumes[3].value = -12f;
            Assert.That((music.Options.Value.GainDb, effects.Options.Value.GainDb), Is.EqualTo((0f, -12f)), "Each slider sets its own source.");
            strip.Volumes[2].value = -20f;
            Assert.That((music.Options.Value.GainDb, effects.Options.Value.GainDb), Is.EqualTo((-20f, -12f)));
            Assert.That(strip.Volumes[2].worldBound.width, Is.GreaterThan(0f), "Shown also while nothing plays.");
        }

        [UnityTest]
        public IEnumerator TheLiveScreen_ShowsTheGameOnlyWhileItsSoundGoesIn()
        {
            _root.Shell.Open("live");
            yield return null;
            VisualElement game = _root.Content.Q<LiveScreen>().Audio.MuteButtons[1].parent;
            Assert.That(game.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "No device is chosen.");

            _audio.Game.Report(AudioSourceState.Running, AudioProblem.None);
            yield return null;
            Assert.That(game.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

            _audio.Game.Report(AudioSourceState.Unavailable, AudioProblem.None);
            yield return null;
            Assert.That(game.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "The program or the board is gone.");
        }

        [UnityTest]
        public IEnumerator TheLiveScreen_MutesWhatTheUserHears_AndSaysWhenThereIsNoOutput()
        {
            _root.Shell.Open("live");
            yield return null;
            AudioStrip strip = _root.Content.Q<LiveScreen>().Audio;
            IconButton mute = strip.MuteButtons[2];
            Assert.That(mute.IconName, Is.EqualTo(IconName.Headphones));
            yield return new WaitForSeconds(0.25f);
            Assert.That(strip.Meters[2].Level, Is.GreaterThan(0f));

            Submit(mute);
            yield return null;
            Assert.That(_audio.Monitor.Options.Value.Muted, Is.True);
            Assert.That(_audio.Microphone.Options.Value.Muted, Is.False, "The stream keeps its sound.");
            Assert.That((mute.IconName, mute.TooltipKey), Is.EqualTo((IconName.HeadphonesOff, AudioStrings.LiveMonitorUnmute)));

            ValueSlider volume = strip.Volumes[2];
            volume.value = -12f;
            yield return null;
            Assert.That(_audio.Monitor.Options.Value.GainDb, Is.EqualTo(-12f));
            Assert.That(_audio.Monitor.Options.Value.Muted, Is.True, "Only the volume changes.");
            _audio.Monitor.SetOptions(_audio.Monitor.Options.Value.WithGain(-3f));
            Assert.That(volume.value, Is.EqualTo(-3f), "It follows the mixer on the setup screen.");
            Assert.That(volume.worldBound.yMax, Is.LessThanOrEqualTo(strip.Meters[2].worldBound.yMin + 0.5f), "Over the level (the user's request, 2026-12-31).");
            Assert.That(volume.worldBound.xMax, Is.LessThanOrEqualTo(strip.worldBound.xMax + 0.5f));

            ((FakeMonitor)_audio.Monitor).Report(AudioSourceState.Off);
            yield return null;
            Assert.That(volume.enabledSelf, Is.False);
            Assert.That(mute.enabledSelf, Is.False);
            Assert.That(mute.TooltipKey, Is.EqualTo(AudioStrings.LiveMonitorOff));
        }

        [Test]
        public void TheGamesRow_StaysAsItIs_WhileItsDeviceIsTriedAgain()
        {
            Assert.That(AudioStrip.Shows(AudioSourceRole.GameAudio, AudioSourceState.Starting, shown: false), Is.False);
            Assert.That(AudioStrip.Shows(AudioSourceRole.GameAudio, AudioSourceState.Starting, shown: true), Is.True);
            Assert.That(AudioStrip.Shows(AudioSourceRole.GameAudio, AudioSourceState.Error, shown: false), Is.True, "A problem is not hidden.");
            Assert.That(AudioStrip.Shows(AudioSourceRole.Microphone, AudioSourceState.Off, shown: false), Is.True);
        }

        [UnityTest]
        public IEnumerator TheCard_KeepsItsControlsInside_AndThePrivacyMessageReadable()
        {
            AudioCard card = OpenCard();
            card.Q<Card>().Expanded = true;
            _audio.Microphone.Report(AudioSourceState.Error, AudioProblem.AccessDenied);
            yield return null;
            yield return null;
            CheckInside(card);
            card.style.width = 900;
            card.style.flexShrink = 0;
            yield return null;
            yield return null;
            CheckInside(card);
        }

        [Test]
        public void Levels_States_AndChoices_AreShownAsTheyAre()
        {
            Assert.That(AudioCard.LevelOf(float.NegativeInfinity), Is.EqualTo(0f));
            Assert.That(AudioCard.LevelOf(-60f), Is.EqualTo(0f));
            Assert.That(AudioCard.LevelOf(0f), Is.EqualTo(1f));
            Assert.That(AudioCard.LevelOf(6f), Is.EqualTo(1f));
            Assert.That(AudioCard.Describe(AudioSourceState.Running, AudioProblem.None, muted: true).Kind, Is.EqualTo(StatusKind.Warning), "Muted is not mistaken for silence.");
            Assert.That(AudioCard.Describe(AudioSourceState.Error, AudioProblem.InUse, false).ProblemKey, Is.EqualTo(AudioStrings.ProblemInUse));
            Assert.That(AudioCard.Describe(AudioSourceState.Off, AudioProblem.None, false), Is.EqualTo((StatusKind.Idle, AudioStrings.Off, (string)null)));

            var devices = new[] { new AudioDevice("a", "A", true) };
            Assert.That(AudioCard.Choices(devices, "gone", "Not connected").Select(c => c.Id), Is.EqualTo(new[] { string.Empty, "a", "gone" }), "An unplugged choice is kept.");
            Assert.That(AudioCard.Choices(devices, "a", "Not connected").Count, Is.EqualTo(2));
        }

        // The setup screen again, with the voice conversion beside the audio.
        private IEnumerator WithVoice(FakeVoice voice, bool labOn = true)
        {
            Object.Destroy(_host);
            yield return null;
            _host = new GameObject(nameof(AudioPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Audio = _audio, SystemSettings = _settings, Voice = voice }));
            if (labOn)
            {
                _root.Settings.SetVoiceLab(true);
            }

            yield return null;
            OpenCard();
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheVoiceCard_ChoosesTheVoiceForTheStream_AndShowsTheConvertedPitch()
        {
            var voice = new FakeVoice();
            voice.Voices.Add(new VoiceConversionVoice("", null, 0, true));
            voice.Voices.Add(new VoiceConversionVoice("voice-a", "Poyapoya", 285, true));
            voice.Voices.Add(new VoiceConversionVoice("voice-b", "Fuwari", 353, true));
            yield return WithVoice(voice);
            VoiceCard card = _root.Content.Q<VoiceCard>();

            Assert.That(card.VoiceChoice.Choices.Select(c => c.Id), Is.EqualTo(new[] { "voice-a", "voice-b" }), "The prototype's voice is for developers.");
            card.VoiceChoice.value = "voice-b";
            Assert.That(voice.InUseVoiceId, Is.EqualTo("voice-b"));

            card.Adjustment.value = 3f;
            Assert.That(voice.Semitones, Is.EqualTo(3f));
            Assert.That(card.EnabledToggle.enabledInHierarchy, Is.True);

            card.ToneKnobs.BrightnessKnob.value = 4f;
            Assert.That(voice.Tone.Brightness, Is.EqualTo(4f), "The chosen voice keeps its finish.");
            Submit(card.ToneKnobs.ResetButton);
            Assert.That(voice.Tone.IsFlat, Is.True);
        }

        [UnityTest]
        public IEnumerator TheVoiceCard_WithoutAVoiceOrAGpu_SaysWhy_AndCannotBeTurnedOn()
        {
            var voice = new FakeVoice();
            yield return WithVoice(voice);
            VoiceCard card = _root.Content.Q<VoiceCard>();
            ActionButton openLab = card.Query<ActionButton>().Where(b => b.TextKey == VoiceCardStrings.OpenLab).First();
            Assert.That((card.Status.Status, card.Status.TextKey), Is.EqualTo((StatusKind.Error, VoiceCardStrings.StateUnavailable)));
            Assert.That(openLab.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.EnabledToggle.enabledInHierarchy, Is.False);

            var noGpu = new FakeVoice { GpuAvailable = false };
            noGpu.Voices.Add(new VoiceConversionVoice("voice-a", "Poyapoya", 285, true));
            yield return WithVoice(noGpu);
            card = _root.Content.Q<VoiceCard>();
            Assert.That(card.EnabledToggle.enabledInHierarchy, Is.False);
            Assert.That(card.Query<StatusChip>().Where(c => c.TextKey == VoiceCardStrings.NoGpu).ToList().Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TheVoiceCard_AndItsLink_ShowOnlyWhileVoiceLabIsOn()
        {
            yield return WithVoice(new FakeVoice(), labOn: false);
            VoiceCard card = _root.Content.Q<VoiceCard>();
            ActionButton link = VoiceLink();
            Assert.That((card.resolvedStyle.display, link.resolvedStyle.display), Is.EqualTo((DisplayStyle.None, DisplayStyle.None)));
            Assert.That(_root.Settings.Current.VoiceLab, Is.False, "Nothing converts, so it stays off.");

            _root.Settings.SetVoiceLab(true);
            yield return null;
            Assert.That((card.resolvedStyle.display, link.resolvedStyle.display), Is.EqualTo((DisplayStyle.Flex, DisplayStyle.Flex)));

            _root.Settings.SetVoiceLab(false);
            yield return null;
            Assert.That((card.resolvedStyle.display, link.resolvedStyle.display), Is.EqualTo((DisplayStyle.None, DisplayStyle.None)));
        }

        [UnityTest]
        public IEnumerator TheConversionOnAtStart_TurnsVoiceLabOn_SoItIsNeverHidden()
        {
            var voice = new FakeVoice();
            voice.SetEnabled(true);
            yield return WithVoice(voice, labOn: false);
            Assert.That(_root.Settings.Current.VoiceLab, Is.True);
            Assert.That(_root.Content.Q<VoiceCard>().resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(voice.State.Value, Is.Not.EqualTo(VoiceConversionState.Off), "It goes on.");
        }

        [UnityTest]
        public IEnumerator TurningVoiceLabOff_WhileConverting_Asks_ThenTurnsTheConversionOff()
        {
            var voice = new FakeVoice();
            yield return WithVoice(voice);
            voice.SetEnabled(true);
            SwitchToggle toggle = _root.Content.Q<AppSettingsCard>().VoiceLab;
            ((SetupScreen)_root.Shell.Host.GetScreen("setup")).Tabs.value = SetupScreen.AppPage;
            yield return null;

            toggle.value = false;
            yield return null;
            Assert.That(_root.Dialogs.IsOpen, Is.True, "One's own voice would reach the stream.");
            Submit(_root.Dialogs.Current.Cancel);
            yield return null;
            Assert.That((toggle.value, _root.Settings.Current.VoiceLab), Is.EqualTo((true, true)));
            Assert.That(voice.State.Value, Is.Not.EqualTo(VoiceConversionState.Off));

            voice.BeginTrial("run");
            toggle.value = false;
            yield return null;
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            Assert.That(_root.Settings.Current.VoiceLab, Is.False);
            Assert.That((voice.InTrial, voice.State.Value), Is.EqualTo((false, VoiceConversionState.Off)));

            toggle.value = true;
            yield return null;
            toggle.value = false;
            yield return null;
            Assert.That(_root.Dialogs.IsOpen, Is.False, "Nothing converts, so nothing to ask.");
            Assert.That(_root.Settings.Current.VoiceLab, Is.False);
        }

        private ActionButton VoiceLink()
        {
            return _root.Content.Query<PageIndex>().ToList().SelectMany(index => index.Links).Single(link => link.TextKey == VoiceCardStrings.Title);
        }

        private AudioCard OpenCard()
        {
            _root.Shell.Open("setup");
            ((SetupScreen)_root.Shell.Host.GetScreen("setup")).Tabs.value = SetupScreen.AudioPage;
            return _root.Content.Q<AudioCard>();
        }

        private static void CheckInside(AudioCard card)
        {
            float right = card.Q<Card>().contentContainer.worldBound.xMax;
            Assert.That(card.Delay.worldBound.xMax, Is.LessThanOrEqualTo(right + 0.5f), "The delay slider reaches past the Card.");
            foreach (AudioSourceRow group in card.Groups)
            {
                foreach (VisualElement element in new VisualElement[] { group.Devices, group.Gain, group.Mute, group.Meter, group.Problem, group.PrivacyButton, group.Status })
                {
                    if (element.resolvedStyle.display == DisplayStyle.Flex)
                    {
                        Assert.That(element.worldBound.xMax, Is.LessThanOrEqualTo(right + 0.5f), $"{element.GetType().Name} reaches past the Card.");
                    }
                }

                Assert.That(group.Problem.resolvedStyle.color, Is.Not.EqualTo(Color.black), "The message is in a text color.");
            }
        }

        private static void Submit(VisualElement target)
        {
            using (NavigationSubmitEvent evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = target;
                target.SendEvent(evt);
            }
        }

        internal sealed class FakeSource : IAudioSource
        {
            private readonly ObservableValue<AudioSourceState> _state = new ObservableValue<AudioSourceState>(AudioSourceState.Off);
            private readonly ObservableValue<AudioProblem> _problem = new ObservableValue<AudioProblem>(AudioProblem.None);
            private readonly ObservableValue<AudioSourceOptions> _options;

            public FakeSource(string id, AudioSourceRole role, string deviceId)
            {
                Id = id;
                Role = role;
                _options = new ObservableValue<AudioSourceOptions>(new AudioSourceOptions(deviceId, 0f, false, 0f));
            }

            public string Id { get; }

            public AudioSourceRole Role { get; }

            public IReadOnlyObservable<AudioSourceState> State => _state;

            public IReadOnlyObservable<AudioProblem> Problem => _problem;

            public IReadOnlyObservable<AudioSourceOptions> Options => _options;

            public float Peak { get; set; } = float.NegativeInfinity;

            public float PeakDb => Peak;

            public void SetOptions(AudioSourceOptions options)
            {
                _options.Set(options);
            }

            public void Report(AudioSourceState state, AudioProblem problem)
            {
                _problem.Set(problem);
                _state.Set(state);
            }
        }

        internal sealed class FakeMonitor : IAudioMonitor
        {
            private readonly ObservableValue<AudioSourceState> _state = new ObservableValue<AudioSourceState>(AudioSourceState.Running);
            private readonly ObservableValue<AudioProblem> _problem = new ObservableValue<AudioProblem>(AudioProblem.None);
            private readonly ObservableValue<AudioMonitorOptions> _options = new ObservableValue<AudioMonitorOptions>(new AudioMonitorOptions("speakers", 0f, false));

            public IReadOnlyObservable<AudioSourceState> State => _state;

            public IReadOnlyObservable<AudioProblem> Problem => _problem;

            public IReadOnlyObservable<AudioMonitorOptions> Options => _options;

            public float PeakDb => -20f;

            public void SetOptions(AudioMonitorOptions options)
            {
                _options.Set(options);
            }

            public void Report(AudioSourceState state)
            {
                _state.Set(state);
            }
        }

        internal sealed class FakeAudio : IAudioService
        {
            private readonly ObservableValue<IReadOnlyList<AudioDevice>> _devices = new ObservableValue<IReadOnlyList<AudioDevice>>(new[]
            {
                new AudioDevice("mic", "Microphone", true),
                new AudioDevice("board", "Digital Audio Interface (Board A)", false),
            });

            public FakeAudio()
            {
                Microphone = new FakeSource("m", AudioSourceRole.Microphone, "mic");
                Game = new FakeSource("g", AudioSourceRole.GameAudio, null);
            }

            public FakeSource Microphone { get; }

            public FakeSource Game { get; }

            /// <summary>False as for an audio service that did not start: it has no sources.</summary>
            public bool Started { get; set; } = true;

            /// <summary>Sources after the microphone and the game.</summary>
            public IAudioSource[] More { get; set; } = Array.Empty<IAudioSource>();

            public IReadOnlyList<IAudioSource> Sources => Started ? new IAudioSource[] { Microphone, Game }.Concat(More).ToArray() : Array.Empty<IAudioSource>();

            public IReadOnlyObservable<IReadOnlyList<AudioDevice>> InputDevices => _devices;

            public IReadOnlyObservable<IReadOnlyList<AudioDevice>> OutputDevices { get; } = new ObservableValue<IReadOnlyList<AudioDevice>>(new[] { new AudioDevice("speakers", "Speakers", true), new AudioDevice("phones", "Headphones", false) });

            public IAudioMonitor Monitor { get; } = new FakeMonitor();

            public TimeSpan StreamLatency => TimeSpan.FromMilliseconds(30);

            public AudioStreamTap RecordingTap => default;

            public AudioStreamTap StreamingTap => default;

            private readonly ObservableValue<TimeSpan> _delay = new ObservableValue<TimeSpan>(TimeSpan.FromMilliseconds(300));

            public IReadOnlyObservable<TimeSpan> StreamDelay => _delay;

            public void SetStreamDelay(TimeSpan delay)
            {
                _delay.Set(delay);
            }

            private readonly ObservableValue<BgmMixOptions> _bgmMix = new ObservableValue<BgmMixOptions>(BgmMixOptions.Default);

            public IReadOnlyObservable<BgmMixOptions> BgmMix => _bgmMix;

            public void SetBgmMix(BgmMixOptions options)
            {
                _bgmMix.Set(options);
            }

            /// <summary>Set by a test, as the engine would every tenth of a second.</summary>
            public ObservableValue<bool> DuckingNow { get; } = new ObservableValue<bool>(false);

            public IReadOnlyObservable<bool> Ducking => DuckingNow;

            public void RefreshDevices()
            {
            }
        }

        internal sealed class FakeSettings : ISystemSettings
        {
            public int Opened { get; private set; }

            public void OpenMicrophonePrivacy()
            {
                Opened++;
            }
        }
    }
}
