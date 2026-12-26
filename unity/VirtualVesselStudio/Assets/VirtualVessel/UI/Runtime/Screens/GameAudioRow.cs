using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Capture;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The game audio's device on the game capture Card (setup.md 3): the board's sound is chosen where its
    /// video is, and follows it; a game's window on this PC brings that game's own sound (audio detailed design
    /// 8.7). Capture stays video only; the UI is what joins the two (audio detailed design 18).
    /// </summary>
    public sealed class GameAudioRow : VisualElement
    {
        private readonly IAudioService _audio;
        private readonly IAudioSource _source;
        private UiServices _services;
        private string _video;

        public GameAudioRow(IAudioService audio)
        {
            _audio = audio ?? throw new ArgumentNullException(nameof(audio));
            _source = audio.Sources.First(source => source.Role == AudioSourceRole.GameAudio);
            Devices = Ui.Select(null);
            Devices.RegisterValueChangedCallback(evt => Choose(evt.newValue));
            SettingRow row = Ui.SettingRow(CaptureStrings.Audio, helpKey: CaptureStrings.AudioHelp);
            row.Add(Devices);
            Add(row);
            PanelLifetime.WhileAttached(this, Attach);
            PanelLifetime.OnLocaleChanged(this, ShowDevices);
        }

        public SelectField Devices { get; }

        /// <summary>Whether <paramref name="audio"/> has the game audio's source to choose a device for. Pure.</summary>
        public static bool CanShow(IAudioService audio)
        {
            return audio?.Sources != null && audio.Sources.Any(source => source.Role == AudioSourceRole.GameAudio);
        }

        /// <summary>
        /// The input device that belongs to a video device, or null. Windows names a board's sound after the
        /// board, as in "Digital Audio Interface (MiraBox Capture)", in the system's language. Pure.
        /// </summary>
        public static string Find(IReadOnlyList<AudioDevice> devices, string videoName)
        {
            string video = Comparable(videoName);
            return video.Length == 0 ? null : devices.Where(device => Comparable(device.Name).Contains(video)).Select(device => device.Id).FirstOrDefault();
        }

        /// <summary>
        /// The sound that belongs to a video device: a window's program's own sound, or the input device named
        /// after a capture board; null when there is none or no video device. Pure.
        /// </summary>
        public static string Belonging(IReadOnlyList<AudioDevice> devices, CaptureDevice video)
        {
            if (video == null)
            {
                return null;
            }

            string program = CaptureWindow.ProgramOf(video.Id);
            return program != null ? AudioApplication.IdOf(program) : Find(devices, video.DisplayName);
        }

        /// <summary>
        /// The audio device after the video device changed. A game's window always brings its own sound: the
        /// sound left from a capture board would not be the game's (user's report, 2026-11-20); the user can still
        /// choose another after. Otherwise a choice that has nothing to do with the old video device is the user's
        /// own, and stays, and a window's sound does not stay without its window. A null video device is none. Pure.
        /// </summary>
        public static string Follow(IReadOnlyList<AudioDevice> devices, string chosen, CaptureDevice previous, CaptureDevice next)
        {
            if (CaptureWindow.IsWindow(next?.Id))
            {
                return Belonging(devices, next);
            }

            bool followed = string.IsNullOrEmpty(chosen) || chosen == Belonging(devices, previous);
            if (!followed)
            {
                return chosen;
            }

            string belonging = Belonging(devices, next);
            return belonging ?? (AudioApplication.IsApplication(chosen) ? null : chosen);
        }

        /// <summary>
        /// Whether the game audio is heard on the monitor after its device changed. A game on this PC is heard from
        /// the PC already, so its sound is not sent again, or it would be heard twice; back on a capture board it is
        /// heard again (audio detailed design 8.7). Otherwise the user's choice stays. Pure.
        /// </summary>
        public static bool MonitoredAfter(bool monitored, string previousDevice, string nextDevice)
        {
            bool wasApplication = AudioApplication.IsApplication(previousDevice);
            bool isApplication = AudioApplication.IsApplication(nextDevice);
            return isApplication ? false : wasApplication ? true : monitored;
        }

        /// <summary>
        /// The choices of the audio device: the input devices, and with a game's window as the video, that game's
        /// own sound, so it can be chosen here too. Pure.
        /// </summary>
        public static IReadOnlyList<AudioDevice> ChoicesFor(IReadOnlyList<AudioDevice> devices, string videoId, string applicationName)
        {
            string program = CaptureWindow.ProgramOf(videoId);
            if (program == null)
            {
                return devices;
            }

            var choices = new List<AudioDevice>(devices) { new AudioDevice(AudioApplication.IdOf(program), applicationName, false) };
            return choices;
        }

        /// <summary>Tells the row which video device is chosen, for the game's own sound among the choices.</summary>
        public void ShowVideo(string videoId)
        {
            if (_video == videoId)
            {
                return;
            }

            _video = videoId;
            ShowDevices();
        }

        /// <summary>Called when the user chooses another video device; null for none.</summary>
        public void VideoChanged(CaptureDevice previous, CaptureDevice next)
        {
            FollowVideo(_audio, previous, next);
        }

        /// <summary>
        /// Moves the game audio of <paramref name="audio"/> to the sound that belongs to the video device the
        /// user chose (<see cref="Follow"/>), wherever it was chosen: on the game capture Card or the quick
        /// settings (setup.md 16). Without a game audio source, nothing.
        /// </summary>
        public static void FollowVideo(IAudioService audio, CaptureDevice previous, CaptureDevice next)
        {
            IAudioSource source = audio?.Sources?.FirstOrDefault(s => s.Role == AudioSourceRole.GameAudio);
            if (source == null)
            {
                return;
            }

            AudioSourceOptions options = source.Options.Value;
            string chosen = Follow(audio.InputDevices.Value, options.DeviceId, previous, next);
            if (chosen != options.DeviceId)
            {
                source.SetOptions(options.WithDevice(chosen).WithMonitored(MonitoredAfter(options.Monitored, options.DeviceId, chosen)));
            }
        }

        private static string Comparable(string name)
        {
            return new string((name ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }

        private IDisposable Attach(UiServices services)
        {
            _services = services;
            ShowDevices();
            return new DisposeAll(new List<IDisposable>
            {
                _audio.InputDevices.Subscribe(_ => ShowDevices()),
                _source.Options.Subscribe(_ => ShowDevices()),
            });
        }

        private void ShowDevices()
        {
            string chosen = _source.Options.Value.DeviceId;
            string program = CaptureWindow.ProgramOf(_video);
            string application = program != null ? AudioCard.UnlistedName(_services?.Localizer, AudioApplication.IdOf(program)) : null;
            IReadOnlyList<AudioDevice> devices = ChoicesFor(_audio.InputDevices.Value, _video, application);
            Devices.SetChoices(AudioCard.Choices(devices, chosen, AudioCard.UnlistedName(_services?.Localizer, chosen)));
            Devices.SetValueWithoutNotify(chosen ?? string.Empty);
        }

        // Chosen here by hand: a game's own sound is not sent to the monitor, as when it follows its window.
        private void Choose(string deviceId)
        {
            AudioSourceOptions options = _source.Options.Value;
            string chosen = string.IsNullOrEmpty(deviceId) ? null : deviceId;
            _source.SetOptions(options.WithDevice(chosen).WithMonitored(MonitoredAfter(options.Monitored, options.DeviceId, chosen)));
        }
    }
}
