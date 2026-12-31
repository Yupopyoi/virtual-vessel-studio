using System;
using UnityEngine.UIElements;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// A device's choice with "Search again" beside it (setup.md 3, 4, 16), so looking for a device just plugged
    /// in is where the device is chosen, not a row of its own (user's request, 2026-12-29).
    /// </summary>
    public static class DeviceRow
    {
        /// <summary>The choice and the button: the choice keeps a control's full width, with the button beside it.</summary>
        public const string UssClass = "vv-device-row";

        /// <param name="nameKey">The row's name, such as "Device" or "Camera".</param>
        /// <param name="helpKey">The row's help, about choosing the device.</param>
        /// <param name="devices">The choice of the device.</param>
        /// <param name="refreshTooltipKey">What searching again does, shown over the button.</param>
        /// <param name="refresh">Looks for the devices again.</param>
        /// <param name="button">The "Search again" button, for tests.</param>
        public static SettingRow Build(string nameKey, string helpKey, SelectField devices, string refreshTooltipKey, Action refresh, out ActionButton button)
        {
            if (devices == null)
            {
                throw new ArgumentNullException(nameof(devices));
            }

            button = Ui.Button(CaptureStrings.RefreshButton);
            button.TooltipKey = refreshTooltipKey;
            button.clicked += refresh ?? throw new ArgumentNullException(nameof(refresh));
            var controls = new VisualElement();
            controls.AddToClassList(SettingRow.ControlsClass);
            controls.Add(devices);
            controls.Add(button);
            SettingRow row = Ui.ControlRow(nameKey, controls, helpKey: helpKey);
            row.AddToClassList(UssClass);
            return row;
        }
    }
}
