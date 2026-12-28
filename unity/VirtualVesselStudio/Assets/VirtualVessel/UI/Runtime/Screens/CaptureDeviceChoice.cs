using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Capture;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Choosing a capture source's device, for its Card and the quick settings (setup.md 3, 16): the input,
    /// capture boards or windows on this PC, the devices of that input, and the sound that follows a video
    /// device the user chooses. One per source on a screen, shared by the places that offer it: a source
    /// tells nothing when a device is chosen while it is stopped, so each place hears of the others' choices
    /// here (<see cref="Changed"/>), and all show the same input while no device is chosen.
    /// </summary>
    public sealed class CaptureDeviceChoice
    {
        private readonly ICaptureDeviceSource _source;
        private readonly bool _offersWindows;
        private readonly string _emptyChoiceKey;
        private readonly Action<CaptureDevice, CaptureDevice> _videoChanged;

        // Which devices are offered while none is chosen: capture boards, or windows on this PC (setup.md 3).
        private bool _windows;

        // The device the input let go of. The next choice follows on from it, so the sound that followed the
        // board moves to the window's (a board's sound stayed when a window was chosen, user's report 2026-11-20).
        private string _letGo;

        /// <param name="offersWindows">Whether the source also captures windows on this PC, so there is an input to choose.</param>
        /// <param name="emptyChoiceKey">The device choice with no device: "Choose a camera" or "Automatic".</param>
        /// <param name="videoChanged">Told the previous and the next video device the user chose, for the sound to follow; null for none.</param>
        public CaptureDeviceChoice(ICaptureDeviceSource source, bool offersWindows, string emptyChoiceKey, Action<CaptureDevice, CaptureDevice> videoChanged)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _offersWindows = offersWindows;
            _emptyChoiceKey = emptyChoiceKey;
            _videoChanged = videoChanged;
        }

        /// <summary>Raised after a device or an input was chosen, in any of the places, for each to show it.</summary>
        public event Action Changed;

        /// <summary>Whether windows on this PC are offered rather than capture boards.</summary>
        public bool Windows => _windows;

        /// <summary>The input shown: the chosen device tells it; with none chosen, the input last picked stays.</summary>
        public void FollowChosen()
        {
            if (_offersWindows && _source.SelectedDeviceId != null)
            {
                _windows = CaptureWindow.IsWindow(_source.SelectedDeviceId);
            }
        }

        /// <summary>Offers the devices of the input in <paramref name="devices"/>, the chosen one selected.</summary>
        public void ShowDevices(SelectField devices)
        {
            IReadOnlyList<CaptureDevice> offered = _offersWindows ? CaptureSourceCard.DevicesOf(_source.Devices, _windows) : _source.Devices;
            string emptyKey = _offersWindows && _windows ? CaptureStrings.ChooseWindow : _emptyChoiceKey;
            string noneKey = _offersWindows && _windows ? CaptureStrings.NoWindow : CaptureStrings.NoDevice;
            devices.SetChoices(offered.Count > 0
                ? new[] { SelectChoice.FromKey(string.Empty, emptyKey) }.Concat(offered.Select(device => SelectChoice.FromText(device.Id, device.DisplayName)))
                : new[] { SelectChoice.FromKey(string.Empty, noneKey) });
            devices.SetValueWithoutNotify(_source.SelectedDeviceId ?? string.Empty);
        }

        /// <summary>The user chose <paramref name="nextId"/> after <paramref name="previousId"/> (empty or null for none).</summary>
        public void Choose(string previousId, string nextId)
        {
            Select(previousId, nextId);
            Changed?.Invoke();
        }

        /// <summary>Another input: a device of the other kind is let go, so the user chooses one of this kind.</summary>
        public void ChooseInput(bool windows)
        {
            _windows = windows;
            string chosen = _source.SelectedDeviceId;
            if (chosen != null && CaptureWindow.IsWindow(chosen) != windows)
            {
                Select(chosen, null);
                _letGo = chosen;
            }

            Changed?.Invoke();
        }

        private void Select(string previousId, string nextId)
        {
            string previous = string.IsNullOrEmpty(previousId) ? _letGo : previousId;
            _letGo = null;
            _videoChanged?.Invoke(DeviceOf(previous), DeviceOf(nextId));
            _source.SelectDevice(string.IsNullOrEmpty(nextId) ? null : nextId);
        }

        // A capture board's ID is its name, so one that is not plugged in now is still a device by that name; a window
        // that is gone is known by its ID, which names its program.
        private CaptureDevice DeviceOf(string deviceId)
        {
            return string.IsNullOrEmpty(deviceId) ? null : _source.Devices.FirstOrDefault(device => device.Id == deviceId) ?? new CaptureDevice(deviceId, null);
        }
    }
}
