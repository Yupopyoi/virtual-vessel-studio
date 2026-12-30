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
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Frames;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Screens;

namespace VirtualVessel.UI.Tests
{
    /// <summary>Adding and changing the parts on the stream screen (docs/&lt;lang&gt;/ui/screens/stream-screen.md 4).</summary>
    public sealed class StreamPartsPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeStreamParts _parts;
        private PickedFile _files;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _parts = new FakeStreamParts();
            _files = new PickedFile();
            _host = new GameObject(nameof(StreamPartsPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { StreamPreview = new LiveSetupPanelTests.BlankPreview(), StreamParts = _parts, FileDialog = _files }));
            _root.Settings.SetLanguage("ja");
            _root.Shell.Open("live");
            _root.Shell.Open("stream-screen");
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.Destroy(_host);
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        private StreamScreenEditor Editor => (StreamScreenEditor)_root.Shell.Host.GetScreen("stream-screen");

        private StreamPartsCard Card => Editor.Parts;

        [UnityTest]
        public IEnumerator AnAddedPart_IsSelected_AndShowsItsOwnSettings_OnBothScreens()
        {
            Assert.That(Shown(Card.NameInput), Is.False, "Nothing to set yet.");
            Press(Card.AddTelop);
            yield return null;

            StreamPart telop = _parts.Parts.Value.Single();
            Assert.That((telop.Kind, telop.Text), Is.EqualTo((StreamPartKind.Telop, "ここに文字を入力")));
            Assert.That(Editor.Placement.Canvas.Selected.Id, Is.EqualTo(telop.Id));
            Assert.That((Shown(Card.NameInput), Shown(Card.TextInput), Shown(Card.WeekdayChoice)), Is.EqualTo((true, true, false)));
            Assert.That(Card.TextInput.value, Is.EqualTo(telop.Text));
            Assert.That(_root.Content.Q<LiveScreen>().Canvas.Frames.Select(frame => frame.Source.Id), Is.EqualTo(new[] { telop.Id }));

            Press(Card.AddClock);
            yield return null;
            Assert.That((Card.Selected.Kind, Card.Selected.Weekday), Is.EqualTo((StreamPartKind.Clock, PartWeekday.Japanese)));
            Assert.That((Shown(Card.TextInput), Shown(Card.WeekdayChoice)), Is.EqualTo((false, true)));
            Assert.That(Card.DesignChoice.Choices.Select(choice => choice.Id), Is.EqualTo(new[] { "builtin-clock-dark", "builtin-clock-light" }), "Its kind's designs only.");
            Assert.That(Card.DesignChoice.value, Is.EqualTo("builtin-clock-dark"));

            Editor.Placement.Canvas.Select(null);
            yield return null;
            Assert.That(Shown(Card.NameInput), Is.False);
        }

        [UnityTest]
        public IEnumerator AChange_ReachesThePart_AndTypingIsLeftAlone()
        {
            Press(Card.AddTelop);
            yield return null;
            Card.NameInput.value = "Title ";
            Card.TextInput.value = "Hello";
            Card.DesignChoice.value = "builtin-telop-light";
            StreamPart part = _parts.Parts.Value.Single();
            Assert.That((part.Name, part.Text, part.DesignId), Is.EqualTo(("Title", "Hello", "builtin-telop-light")));
            Assert.That(Card.NameInput.value, Is.EqualTo("Title "), "The space just typed stays, so the next word can follow.");

            Press(Card.AddClock);
            yield return null;
            Card.WeekdayChoice.value = "en";
            Assert.That(_parts.Parts.Value[1].Weekday, Is.EqualTo(PartWeekday.English));

            Editor.Placement.Canvas.Select(_parts.Screens.Value[0]);
            yield return null;
            Assert.That((Card.NameInput.value, Card.TextInput.value), Is.EqualTo(("Title", "Hello")), "Each part its own.");
        }

        [UnityTest]
        public IEnumerator TheSwatch_OpensAPicker_ThatSetsTheChosenColor()
        {
            Press(Card.AddClock);
            yield return null;
            ColorSwatchButton swatch = Card.Colors.Swatch;
            Press(swatch);
            yield return null;
            yield return null;
            ColorPicker picker = swatch.Picker;
            Assert.That(picker, Is.Not.Null);
            Rect window = picker.parent.worldBound;
            Assert.That(picker.worldBound.xMin >= window.xMin && picker.worldBound.xMax <= window.xMax && picker.worldBound.yMin >= window.yMin && picker.worldBound.yMax <= window.yMax, Is.True, "Inside the window.");
            Assert.That(picker.Presets.Select(preset => preset.worldBound.yMin).Distinct().Count(), Is.EqualTo(3), "Three rows of eight.");

            Press(picker.Presets[16]);
            Assert.That(Card.Selected.Colors.Background, Is.EqualTo("#E5395B"));
            Assert.That(swatch.Picker, Is.SameAs(picker), "It stays open to try another.");

            // Down to black and up again: the hue stays, though black has none.
            Drag(picker.Area, new Vector2(1f, 1f));
            Assert.That(Card.Selected.Colors.Background, Is.EqualTo("#000000"));
            Drag(picker.Area, new Vector2(1f, 0f));
            Color.RGBToHSV(swatch.style.backgroundColor.value, out float hue, out float saturation, out float value);
            Assert.That(hue, Is.EqualTo(349f / 360f).Within(0.01f));
            Assert.That((saturation, value), Is.EqualTo((1f, 1f)));
            Drag(picker.Hue, new Vector2(1f / 3f, 0.5f));
            Assert.That(Card.Selected.Colors.Background, Does.Match("^#0[0-3]FF0[0-3]$"), "Green.");

            Card.Colors.Target.value = 1;
            Press(picker.Presets[0]);
            Assert.That((Card.Selected.Colors.Text, Card.Selected.Colors.Accent), Is.EqualTo(("#FFFFFF", (string)null)), "The one chosen beside it.");

            Press(swatch);
            Assert.That(swatch.Picker, Is.Null);
            Assert.That(picker.panel, Is.Null);
        }

        [Test]
        public void ThePicker_OpensBelow_OrAboveWithoutRoom_AlwaysInside()
        {
            var window = new Rect(0, 0, 1000, 600);
            var size = new Vector2(260, 280);
            Assert.That(ColorPicker.Place(new Rect(100, 100, 32, 32), size, window, 8), Is.EqualTo(new Vector2(100, 140)));
            Assert.That(ColorPicker.Place(new Rect(900, 500, 32, 32), size, window, 8), Is.EqualTo(new Vector2(732, 212)));
            Assert.That(ColorPicker.Place(new Rect(100, 270, 32, 32), size, window, 8), Is.EqualTo(new Vector2(100, 310)));
            Assert.That(ColorPicker.Place(new Rect(100, 150, 32, 32), new Vector2(260, 500), window, 8), Is.EqualTo(new Vector2(100, 92)));
        }

        private static void Drag(VisualElement surface, Vector2 to)
        {
            Vector2 position = surface.LocalToWorld(Vector2.Scale(to, surface.contentRect.size));
            foreach (EventType type in new[] { EventType.MouseDown, EventType.MouseUp })
            {
                var system = new Event { type = type, mousePosition = position, button = 0 };
                using EventBase evt = type == EventType.MouseDown ? PointerDownEvent.GetPooled(system) : (EventBase)PointerUpEvent.GetPooled(system);
                evt.target = surface;
                surface.SendEvent(evt);
            }
        }

        [UnityTest]
        public IEnumerator ATelop_CanFlow_AtASpeed()
        {
            Press(Card.AddTelop);
            yield return null;
            Assert.That((Shown(Card.TextModeChoice), Card.TextModeChoice.value, Shown(Card.FlowSpeed)), Is.EqualTo((true, "lines", false)));
            Card.TextModeChoice.value = "flow";
            yield return null;
            Assert.That(Shown(Card.FlowSpeed), Is.True);
            Card.FlowSpeed.value = 200f;
            StreamPart part = _parts.Parts.Value.Single();
            Assert.That((part.TextMode, part.FlowSpeed), Is.EqualTo((PartTextMode.Flow, 200)));

            Press(Card.AddClock);
            yield return null;
            Assert.That((Shown(Card.TextModeChoice), Shown(Card.FlowSpeed)), Is.EqualTo((false, false)));
        }

        [UnityTest]
        public IEnumerator Colors_AreSetOneAtATime_AndGoBackToTheDesigns()
        {
            Press(Card.AddClock);
            yield return null;
            PartColorsPanel colors = Card.Colors;
            Assert.That(Shown(colors), Is.True);
            Assert.That(colors.Input.CodeField.value, Is.EqualTo("#14121C"), "The design's color to start from.");
            Assert.That((colors.Opacity.value, colors.ResetButton.enabledSelf), Is.EqualTo((80f, false)));

            colors.Opacity.value = 0f;
            colors.Target.value = 1;
            yield return null;
            Assert.That(Shown(colors.Opacity), Is.False, "Only the background has one.");
            colors.Input.FirstSlider.value = 16f;
            colors.Target.value = 2;
            colors.Input.ThirdSlider.value = 255f;
            Assert.That(_parts.Parts.Value.Single().Colors, Is.EqualTo(new PartColors(null, 0, "#10FFFF", "#D92DFF")));
            Assert.That(colors.Swatch.style.backgroundColor.value, Is.EqualTo((Color)new Color32(0xD9, 0x2D, 0xFF, 255)));

            Press(colors.ResetButton);
            yield return null;
            Assert.That(_parts.Parts.Value.Single().Colors, Is.EqualTo(PartColors.None));
            Assert.That(colors.Input.CodeField.value, Is.EqualTo("#D92D3A"));
        }

        [UnityTest]
        public IEnumerator APickedPicture_IsAddedAndSelected_AndHasNoDesign()
        {
            _files.Path = null;
            Press(Card.AddPicture);
            yield return null;
            Assert.That(_parts.Parts.Value, Is.Empty, "Cancelled.");

            _files.Path = "C:/art/frame.png";
            Press(Card.AddPicture);
            yield return null;
            Assert.That(_files.Extensions, Is.EquivalentTo(BackdropRules.ImageExtensions));
            Assert.That((Card.Selected.Kind, Card.Selected.Name), Is.EqualTo((StreamPartKind.Picture, "frame")));
            Assert.That((Shown(Card.NameInput), Shown(Card.DesignChoice), Shown(Card.Colors), Shown(Card.TextInput), Shown(Card.Problem)), Is.EqualTo((true, false, false, false, false)));

            _parts.PictureError = CrudError.Invalid;
            Press(Card.AddPicture);
            yield return null;
            Assert.That(Shown(Card.Problem), Is.True);
            Assert.That(Card.Problem.TextKey, Is.EqualTo(StreamPartsStrings.PictureInvalid));
            Assert.That(StreamPartsCard.ProblemKey(CrudError.StorageFailed), Is.EqualTo(StreamPartsStrings.PictureStorage));
            Assert.That(Card.AddPicture.enabledSelf, Is.True, "Another one can be tried.");

            _parts.PictureError = CrudError.None;
            Press(Card.AddPicture);
            yield return null;
            Assert.That(Shown(Card.Problem), Is.False);
        }

        [UnityTest]
        public IEnumerator APart_IsRegistered_AndAddedAgainFromTheList()
        {
            Assert.That(Shown(Card.Saved), Is.False, "Nothing registered yet.");
            Press(Card.AddClock);
            yield return null;
            Press(Card.RegisterButton);
            yield return null;
            Assert.That(Card.Saved.Rows.Select(row => row.Item.Name), Is.EqualTo(new[] { "時計" }), "Without a name, its kind's.");
            Card.NameInput.value = "とても長い名前のついた時計なのでボタンの横で切れるはず";
            Press(Card.RegisterButton);
            yield return null;
            yield return null;
            Assert.That(Shown(Card.Saved), Is.True);
            foreach (SavedPartsPanel.Row row in Card.Saved.Rows)
            {
                Assert.That(row.DeleteButton.worldBound.xMax, Is.LessThanOrEqualTo(Card.Saved.worldBound.xMax + 0.5f), "In the column.");
                Assert.That(row.AddButton.worldBound.width, Is.GreaterThan(30f));
            }

            Press(Card.Saved.Rows[0].AddButton);
            yield return null;
            Assert.That(_parts.Parts.Value.Count, Is.EqualTo(2));
            Assert.That((Card.Selected.Id, Card.Selected.Name), Is.EqualTo((_parts.Parts.Value[1].Id, "時計")));

            _parts.SavedError = CrudError.StorageFailed;
            Press(Card.Saved.Rows[0].AddButton);
            yield return null;
            Assert.That((Shown(Card.Problem), Card.Problem.TextKey), Is.EqualTo((true, StreamPartsStrings.SavedAddFailed)));
            Press(Card.RegisterButton);
            yield return null;
            Assert.That(Card.Problem.TextKey, Is.EqualTo(StreamPartsStrings.RegisterFailed));
            _parts.SavedError = CrudError.None;

            Press(Card.Saved.Rows[0].DeleteButton);
            yield return null;
            Assert.That(Card.Saved.Rows.Count, Is.EqualTo(2), "Not before the answer.");
            Press(_root.GetComponent<UIDocument>().rootVisualElement.Query<ActionButton>().Where(button => button.TextKey == StreamPartsStrings.RemoveConfirm).First());
            yield return new WaitForSeconds(0.5f);
            Assert.That(Card.Saved.Rows.Count, Is.EqualTo(1));
            Assert.That(_parts.Parts.Value.Count, Is.EqualTo(2), "The parts stay.");
        }

        [UnityTest]
        public IEnumerator Deleting_IsConfirmedFirst_AndForgetsTheUndo()
        {
            Press(Card.AddElapsed);
            yield return null;
            Editor.Placement.Canvas.Run(FrameAction.ToggleLock);
            Editor.Placement.Canvas.Run(FrameAction.ToggleLock);
            Assert.That(Editor.UndoButton.enabledSelf, Is.True);

            Press(Card.RemoveButton);
            yield return null;
            Assert.That(_parts.Parts.Value.Count, Is.EqualTo(1), "Not before the answer.");
            ActionButton confirm = _root.GetComponent<UIDocument>().rootVisualElement.Query<ActionButton>().Where(button => button.TextKey == StreamPartsStrings.RemoveConfirm).First();
            Press(confirm);
            yield return new WaitForSeconds(0.5f);
            Assert.That(_parts.Parts.Value, Is.Empty);
            Assert.That(Editor.Placement.Canvas.Frames, Is.Empty);
            Assert.That(Editor.UndoButton.enabledSelf, Is.False, "What could be undone is gone.");
        }

        [UnityTest]
        public IEnumerator AtTheLimit_NothingMoreCanBeAdded()
        {
            for (int i = 0; i < StreamPartRules.MaxParts; i++)
            {
                _parts.Add(new StreamPart(null, StreamPartKind.Clock));
            }

            yield return null;
            _ = _parts.SaveAsync(_parts.Parts.Value[0].Id, "a");
            yield return null;
            Assert.That(new[] { Card.AddClock, Card.AddElapsed, Card.AddTelop, Card.AddPicture, Card.Saved.Rows.Single().AddButton }.Any(button => button.enabledSelf), Is.False);
        }

        [Test]
        public void EveryDesignThatComesWithTheApp_HasAName()
        {
            string file = File.ReadAllText("Assets/VirtualVessel/UI/Strings/en.json");
            TextAsset[] designs = Resources.LoadAll<TextAsset>("StreamParts/Designs");
            Assert.That(designs.Length, Is.GreaterThan(2));
            Assert.That(designs.Select(design => StreamPartsStrings.DesignName(design.name)).Where(key => !file.Contains("\"" + key + "\"")), Is.Empty);
        }

        private sealed class PickedFile : IFileDialog
        {
            public string Path { get; set; }

            public IReadOnlyList<string> Extensions { get; private set; }

            public Task<string> OpenAsync(FileDialogOptions options)
            {
                Extensions = options.Filters.Single().Extensions;
                return Task.FromResult(Path);
            }

            public Task<string> PickFolderAsync(string title) => Task.FromResult<string>(null);
        }

        private static bool Shown(VisualElement element)
        {
            for (VisualElement at = element; at != null; at = at.parent)
            {
                if (at.resolvedStyle.display == DisplayStyle.None)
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
    }

    /// <summary>Parts kept in memory, with frames that hold their placement.</summary>
    internal sealed class FakeStreamParts : IStreamParts, ISavedParts
    {
        private readonly ObservableValue<IReadOnlyList<SavedPart>> _saved = new ObservableValue<IReadOnlyList<SavedPart>>(Array.Empty<SavedPart>());
        private readonly ObservableValue<IReadOnlyList<StreamPart>> _parts = new ObservableValue<IReadOnlyList<StreamPart>>(Array.Empty<StreamPart>());
        private readonly ObservableValue<IReadOnlyList<IFrameSource>> _screens = new ObservableValue<IReadOnlyList<IFrameSource>>(Array.Empty<IFrameSource>());

        public IReadOnlyObservable<IReadOnlyList<StreamPart>> Parts => _parts;

        public IReadOnlyObservable<IReadOnlyList<IFrameSource>> Screens => _screens;

        public IReadOnlyList<PartDesignInfo> Designs { get; } = new[]
        {
            new PartDesignInfo("builtin-clock-dark", StreamPartKind.Clock, new PartColors("#14121C", 80, "#FFFFFF", "#D92D3A")),
            new PartDesignInfo("builtin-clock-light", StreamPartKind.Clock),
            new PartDesignInfo("builtin-elapsed-dark", StreamPartKind.Elapsed),
            new PartDesignInfo("builtin-telop-dark", StreamPartKind.Telop, new PartColors("#14121C", 80, "#FFFFFF", "#D92D3A")),
            new PartDesignInfo("builtin-telop-light", StreamPartKind.Telop),
        };

        /// <summary>A clock and a telop, for screens that are only looked at.</summary>
        public static FakeStreamParts Samples()
        {
            var parts = new FakeStreamParts();
            parts.Add(new StreamPart(null, StreamPartKind.Clock));
            parts.Add(new StreamPart(null, StreamPartKind.Telop, text: "今日のお題：雑談しながらお絵かき"));
            _ = parts.SaveAsync(parts._parts.Value[1].Id, "今日のお題");
            return parts;
        }

        public CrudResult<StreamPart> Add(StreamPart part)
        {
            StreamPart added = part.WithId("part-" + _parts.Value.Count);
            _parts.Value = _parts.Value.Append(added).ToArray();
            _screens.Value = _screens.Value.Append(new LiveSetupPanelTests.PlacedSource(added.Id, "stage.part." + StreamPartRules.KindId(part.Kind), new FrameLayout(new NormalizedRect(0.02, 0.02 + (0.2 * _screens.Value.Count), 0.25, 0.14), NormalizedRect.Full, order: 5 + _screens.Value.Count))).ToArray();
            return CrudResult<StreamPart>.Success(added);
        }

        /// <summary>What adding a picture fails with; None adds it.</summary>
        public CrudError PictureError { get; set; }

        public Task<CrudResult<StreamPart>> AddPictureAsync(string path)
        {
            return Task.FromResult(PictureError == CrudError.None
                ? Add(new StreamPart(null, StreamPartKind.Picture, name: Path.GetFileNameWithoutExtension(path)))
                : CrudResult<StreamPart>.Fail(PictureError, "test"));
        }

        /// <summary>What registering, and adding a registered part, fail with; None does it.</summary>
        public CrudError SavedError { get; set; }

        public ISavedParts Saved => this;

        IReadOnlyObservable<IReadOnlyList<SavedPart>> ISavedParts.Items => _saved;

        public Task<CrudResult<SavedPart>> SaveAsync(string id, string name)
        {
            if (SavedError != CrudError.None)
            {
                return Task.FromResult(CrudResult<SavedPart>.Fail(SavedError, "test"));
            }

            var saved = new SavedPart(SavedPartRules.NewId(Guid.NewGuid()), _parts.Value.Single(part => part.Id == id).WithName(name), null, default);
            _saved.Value = _saved.Value.Append(saved).ToArray();
            return Task.FromResult(CrudResult<SavedPart>.Success(saved));
        }

        public Task<CrudResult<StreamPart>> AddSavedAsync(string savedId)
        {
            return Task.FromResult(SavedError == CrudError.None
                ? Add(_saved.Value.Single(saved => saved.Id == savedId).Part)
                : CrudResult<StreamPart>.Fail(SavedError, "test"));
        }

        CrudResult ISavedParts.Delete(string id)
        {
            _saved.Value = _saved.Value.Where(saved => saved.Id != id).ToArray();
            return CrudResult.Success;
        }

        public CrudResult Update(StreamPart part)
        {
            _parts.Value = _parts.Value.Select(before => before.Id == part.Id ? StreamPartRules.Normalized(part) : before).ToArray();
            return CrudResult.Success;
        }

        public CrudResult Remove(string id)
        {
            _parts.Value = _parts.Value.Where(part => part.Id != id).ToArray();
            _screens.Value = _screens.Value.Where(screen => screen.Id != id).ToArray();
            return CrudResult.Success;
        }
    }
}
