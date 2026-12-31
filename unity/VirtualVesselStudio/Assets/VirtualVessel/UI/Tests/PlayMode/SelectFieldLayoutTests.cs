using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Core.Time;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>Dropdowns laid out with the app's styles, where wrapped text once ran out of the box (2026-12-29).</summary>
    public sealed class SelectFieldLayoutTests
    {
        private const string LongText = "Automatic (light on this PC), and a few more words to wrap";

        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private VisualElement _holder;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _host = new GameObject(nameof(SelectFieldLayoutTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false));
            _root.Shell.Open("setup");
            yield return null;
            _holder = new VisualElement();
            _holder.style.width = 700;
            _root.Content.Add(_holder);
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
        public IEnumerator WrappedText_StaysInTheBox_AndTheRowGrowsWithIt()
        {
            // A setting row's control is at most 260px, so the long choice wraps.
            SelectField select = Select();
            SettingRow row = Ui.ControlRow("x", select);
            _holder.Add(row);
            yield return Frames(4);

            Label current = select.Q<Label>(className: SelectField.UssClass + "__current");
            VisualElement box = select.Q(className: SelectField.UssClass + "__box");
            float needed = current.MeasureTextSize(LongText, current.contentRect.width, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined).y;
            Assert.That(needed, Is.GreaterThan(40f), "The text wraps at this width.");
            Assert.That(box.layout.height, Is.GreaterThanOrEqualTo(needed), "The box holds every line.");
            Assert.That(select.layout.height, Is.GreaterThanOrEqualTo(box.layout.height), "The field grows with its box.");
            Assert.That(row.layout.height, Is.GreaterThanOrEqualTo(select.layout.height), "And the row with the field.");
            float tall = box.layout.height;

            select.SetValueWithoutNotify("short");
            yield return Frames(4);
            Assert.That(box.layout.height, Is.LessThan(tall), "One line again for a short choice.");

            select.SetValueWithoutNotify("long");
            yield return Frames(30);
            Assert.That(box.layout.height, Is.EqualTo(tall).Within(0.5f), "Steady, not growing frame by frame.");
        }

        [UnityTest]
        public IEnumerator ADeviceRow_GivesTheChoiceAControlsWidth_WithTheButtonBeside()
        {
            SelectField devices = Select();
            SettingRow row = DeviceRow.Build("x", "y", devices, "z", () => { }, out ActionButton button);
            _holder.Add(row);
            yield return Frames(4);
            Assert.That(devices.layout.width, Is.EqualTo(260f).Within(0.5f), "Not squeezed by the button.");
            Assert.That(button.parent, Is.SameAs(devices.parent));
            Assert.That(row.layout.height, Is.GreaterThanOrEqualTo(devices.layout.height));
        }

        private static SelectField Select()
        {
            SelectField select = Ui.Select(null);
            select.SetChoices(new[] { SelectChoice.FromText("long", LongText), SelectChoice.FromText("short", "Short") });
            select.SetValueWithoutNotify("long");
            return select;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }
    }
}
