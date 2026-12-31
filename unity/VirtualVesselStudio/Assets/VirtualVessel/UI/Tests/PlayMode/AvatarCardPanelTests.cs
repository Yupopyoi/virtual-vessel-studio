using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Screens;
using Object = UnityEngine.Object;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The avatar Card on the setup screen (docs/&lt;lang&gt;/ui/screens/setup.md 5).</summary>
    public sealed class AvatarCardPanelTests
    {
        private string _directory;
        private GameObject _host;
        private UiRoot _root;
        private FakeAvatars _avatars;
        private FakeFiles _files;
        private FakeLighting _lighting;
        private FakeStageView _stageView;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "VirtualVesselTests", Guid.NewGuid().ToString("N"));
            _avatars = new FakeAvatars();
            _files = new FakeFiles();
            _lighting = new FakeLighting();
            _stageView = new FakeStageView();
            Build(sample: null);
            yield return null;
        }

        private void Build(string sample)
        {
            if (_host != null)
            {
                Object.DestroyImmediate(_host);
            }

            _host = new GameObject(nameof(AvatarCardPanelTests));
            _host.AddComponent<UIDocument>();
            _root = _host.AddComponent<UiRoot>();
            _root.SetAssets(UnityEditor.AssetDatabase.LoadAssetAtPath<UiAssets>("Assets/VirtualVessel/UI/UiAssets.asset"));
            _root.Build(new UiRootContext(_directory, new StopwatchMonotonicClock(), new UtcSystemClock(), null, null, false, screens: new ScreenServices { Avatars = _avatars, FileDialog = _files, SampleAvatar = sample, Lighting = _lighting, StageView = _stageView }));
            _root.Shell.Open("setup");
            var setup = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            setup.Tabs.value = SetupScreen.AvatarPage;
            setup.AvatarTabs.value = SetupScreen.AvatarInUseTab;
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
        public IEnumerator Registering_ShowsTheModelsTerms_BeforeRegistering()
        {
            AvatarCard card = _root.Content.Q<AvatarCard>();
            AvatarRegistrationCard registration = ShowRegistration();
            _files.Path = "C:\\models\\a.vrm";

            Submit(registration.RegisterButton);
            yield return null;
            yield return null;

            ConfirmDialog dialog = _root.Dialogs.Current;
            Assert.That(dialog, Is.Not.Null, "Asked before registering.");
            var lines = dialog.Query<Label>(className: AvatarCard.LicenseLineClass).ToList().Select(l => l.text).ToList();
            Assert.That(lines, Does.Contain("Author A"));
            Submit(dialog.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Imported, Is.EqualTo(new[] { "C:\\models\\a.vrm" }));
            Assert.That(card.Choice.value, Is.EqualTo("a"), "The first avatar is put into use.");
            Assert.That(card.License.Query<Label>(className: AvatarCard.LicenseLineClass).ToList().Select(l => l.text), Does.Contain("Author A"));
            Assert.That(card.LicenseGroup.Collapsible, Is.True, "The terms fold (user's decision, 2026-12-26).");
            Assert.That(card.LicenseGroup.Expanded, Is.True, "Open at first, as they are what to check.");
            Assert.That(card.License.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        }

        [UnityTest]
        public IEnumerator Motions_AreNotOffered_WithoutALibrary()
        {
            ShowMotionsPage();
            yield return null;

            Assert.That(_root.Content.Q<AvatarMotionsView>(), Is.Null);
            Assert.That(_root.Content.Q<AvatarCard>().Q<AvatarMotionsView>(), Is.Null, "Not on the avatar Card either.");
        }

        [UnityTest]
        public IEnumerator Motions_AreListedWithSwitches_AndTurningOneOffIsSaved()
        {
            var motions = new FakeMotions();
            motions.Records.Add(Motion("motion-a", "Dance", true));
            motions.Records.Add(Motion("motion-b", "Wave", true));
            _avatars.MotionsValue = motions;
            Build(sample: null);
            ShowMotionsPage();
            yield return null;
            AvatarMotionsView view = _root.Content.Q<AvatarMotionsView>();
            Assert.That(_root.Content.Q<AvatarCard>().Q<AvatarMotionsView>(), Is.Null, "Not on the avatar Card.");

            // User's request, 2026-12-29: with the desktop mascot, on its tab.
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            Assert.That(screen.AvatarTabAt(SetupScreen.MascotTab).Q<AvatarMotionsView>(), Is.SameAs(view));

            Assert.That(view.Rows.childCount, Is.EqualTo(2));
            Assert.That(view.None.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            view.UseToggles["motion-b"].value = false;
            yield return null;

            Assert.That(motions.Records.Single(r => r.Id == "motion-b").Enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator TheMotionList_FoldsClosedWithItsCount_AndTurnsAllOnOrOffAtOnce()
        {
            var motions = new FakeMotions();
            motions.Records.Add(Motion("motion-a", "Dance", true));
            motions.Records.Add(Motion("motion-b", "Wave", false));
            motions.Records.Add(Motion("motion-c", "Bow", true));
            _avatars.MotionsValue = motions;
            Build(sample: null);
            ShowMotionsPage();
            yield return null;
            AvatarMotionsView view = _root.Content.Q<AvatarMotionsView>();

            // One fold for the whole list, closed at first, its count in the title band (user's decision, 2026-12-26).
            Assert.That(view.ListCard.Collapsible, Is.True);
            Assert.That(view.ListCard.Expanded, Is.False);
            Assert.That(view.Rows.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "Built, but under the closed fold.");
            Assert.That(view.Rows.worldBound.height, Is.Zero);
            Assert.That(view.CountArgs, Is.EqualTo(new (string, object)[] { ("on", 2), ("total", 3) }));
            Assert.That(view.ListCard.HeaderEnd.Q<Label>(className: AvatarMotionsView.CountClass).text, Does.Contain("3").And.Contain("2"));

            Submit(view.DeselectAllButton);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(motions.Records.Select(r => r.Enabled), Is.All.False);
            Assert.That(view.CountArgs, Is.EqualTo(new (string, object)[] { ("on", 0), ("total", 3) }));
            Assert.That(view.UseToggles.Values.Select(t => t.value), Is.All.False, "The switches follow.");

            Submit(view.SelectAllButton);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(motions.Records.Select(r => r.Enabled), Is.All.True);
            Assert.That(view.CountArgs, Is.EqualTo(new (string, object)[] { ("on", 3), ("total", 3) }));
        }

        [Test]
        public void TurningAllOnOrOff_ChangesOnlyTheMotionsNotAlreadySo_AndCounts()
        {
            var records = new[] { Motion("motion-a", "Dance", true), Motion("motion-b", "Wave", false), Motion("motion-c", "Bow", true) };

            Assert.That(AvatarMotionsView.ToChange(records, true), Is.EqualTo(new[] { "motion-b" }));
            Assert.That(AvatarMotionsView.ToChange(records, false), Is.EqualTo(new[] { "motion-a", "motion-c" }));
            Assert.That(AvatarMotionsView.CountOf(records), Is.EqualTo((2, 3)));
            Assert.That(AvatarMotionsView.CountOf(Array.Empty<MotionRecord>()), Is.EqualTo((0, 0)));
        }

        [UnityTest]
        public IEnumerator AddingMotions_RemindsOfTheTermsWithTheReadmesNames_BeforeAdding()
        {
            var motions = new FakeMotions();
            _avatars.MotionsValue = motions;
            Build(sample: null);
            ShowMotionsPage();
            yield return null;
            AvatarMotionsView view = _root.Content.Q<AvatarMotionsView>();
            Assert.That(view.None.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(view.ListCard.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "No list without motions.");
            _files.Path = "C:\\motions\\dance.zip";
            _files.Extensions = new[] { ".vmd", ".zip" };

            Submit(view.AddButton);
            yield return null;
            yield return null;

            ConfirmDialog dialog = _root.Dialogs.Current;
            Assert.That(dialog, Is.Not.Null, "Asked before adding.");
            var lines = dialog.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.That(lines.Any(l => l.Contains("readme.txt")), Is.True, string.Join(" | ", lines));
            Assert.That(motions.Records, Is.Empty);
            Submit(dialog.Confirm);
            yield return null;
            yield return null;
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.That(motions.Records.Count, Is.EqualTo(1));
            Assert.That(view.Rows.childCount, Is.EqualTo(1));
            Assert.That(view.ListCard.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        }

        private void ShowMotionsPage()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AvatarPage;
            screen.AvatarTabs.value = SetupScreen.MascotTab;
        }

        private static MotionRecord Motion(string id, string name, bool enabled)
        {
            return new MotionRecord(id, name, enabled, name + ".vmd", name + ".zip", null, DateTimeOffset.UnixEpoch, id);
        }

        [UnityTest]
        public IEnumerator FingerTuning_SlidersTuneIt_AndResetBringsTheDefaultsBack()
        {
            FaceTuningCard card = _root.Content.Q<FaceTuningCard>();
            yield return null;
            Assert.That((card.Fingers.value, card.Thumb.value), Is.EqualTo((100f, 100f)));

            card.Fingers.value = 150f;
            card.Thumb.value = 70f;
            Assert.That(_avatars.FingerTuning.Value.Bend, Is.EqualTo(1.5f));
            Assert.That(_avatars.FingerTuning.Value.Thumb, Is.EqualTo(0.7f).Within(0.001f));

            _avatars.SetFingerTuning(new FingerTuning { Bend = 1.2f });
            Assert.That(card.Fingers.value, Is.EqualTo(120f).Within(0.01f), "The slider follows the service.");

            using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = card.ResetButton;
                card.ResetButton.SendEvent(submit);
            }

            yield return null;
            Assert.That(_avatars.FingerTuning.Value, Is.EqualTo(new FingerTuning()));
        }

        [UnityTest]
        public IEnumerator FaceTuning_SlidersTuneEachPart_FollowChanges_AndShowTheAvatarsMovement()
        {
            FaceTuningCard card = _root.Content.Q<FaceTuningCard>();
            Assert.That(card, Is.Not.Null, "Placed with the avatar Card.");
            card.Q<Card>().Expanded = true;
            yield return null;
            Assert.That(card.Sliders[(int)FaceTuningPart.Eyes].value, Is.EqualTo(100f), "100% is the default.");

            card.Sliders[(int)FaceTuningPart.Eyes].value = 200f;
            Assert.That(_avatars.FaceTuning.Value.Eyes, Is.EqualTo(2f));
            Assert.That(_avatars.FaceTuning.Value.Mouth, Is.EqualTo(1f), "Only that part changes.");

            _avatars.SetFaceTuning(_avatars.FaceTuning.Value.With(FaceTuningPart.Mouth, 0.5f));
            Assert.That(card.Sliders[(int)FaceTuningPart.Mouth].value, Is.EqualTo(50f), "Follows a change made elsewhere.");

            var face = new FaceTarget();
            face[FacePart.MouthA] = 0.4f;
            face[FacePart.MouthO] = 0.3f;
            face[FacePart.EyeCloseLeft] = 1f;
            face.LookYaw = -0.6f;
            _avatars.Face = face;
            yield return new WaitForSeconds(0.2f);
            Assert.That(card.Meters[(int)FaceTuningPart.Mouth].Progress, Is.EqualTo(0.7f).Within(1e-4f), "The mouth's shapes together.");
            Assert.That(card.Meters[(int)FaceTuningPart.Wink].Progress, Is.EqualTo(1f), "One eye closed alone.");
            Assert.That(card.Meters[(int)FaceTuningPart.Gaze].Progress, Is.EqualTo(0.6f).Within(1e-4f));
            Assert.That(card.Meters[(int)FaceTuningPart.Smile].Progress, Is.EqualTo(0f));

            Assert.That(card.WinksToggle.value, Is.False, "Winks are off by default.");
            Assert.That(card.Sliders[(int)FaceTuningPart.Wink].enabledSelf, Is.False, "The wink slider matters only with winks on.");
            card.WinksToggle.value = true;
            Assert.That(_avatars.FaceTuning.Value.Winks, Is.True);
            Assert.That(card.Sliders[(int)FaceTuningPart.Wink].enabledSelf, Is.True);

            Submit(card.ResetButton);
            Assert.That(_avatars.FaceTuning.Value, Is.EqualTo(new FaceTuning()));
            Assert.That(card.Sliders[(int)FaceTuningPart.Eyes].value, Is.EqualTo(100f));
        }

        [UnityTest]
        public IEnumerator FaceTuning_OnANarrowWindow_PutsTheSlidersUnderThePicture()
        {
            FaceTuningCard card = _root.Content.Q<FaceTuningCard>();
            card.Q<Card>().Expanded = true;
            VisualElement picture = card.Q(className: FaceTuningCard.PictureClass);
            VisualElement parts = card.Q(className: FaceTuningCard.PartsClass);

            // The least layout the UI keeps (UiPanelScale): beside the picture.
            _root.Content.style.width = UiPanelScale.MinWidth;
            yield return null;
            yield return null;
            Assert.That(parts.worldBound.xMin, Is.GreaterThanOrEqualTo(picture.worldBound.xMax), "Beside the picture.");
            Assert.That(parts.worldBound.width, Is.GreaterThanOrEqualTo(320f), "With room for its text.");

            // Narrower than that, as on a 1024 window at 100%: under it, the whole width.
            _root.Content.style.width = 1024f;
            yield return null;
            yield return null;
            Assert.That(parts.worldBound.yMin, Is.GreaterThanOrEqualTo(picture.worldBound.yMax), "Under the picture.");
            Assert.That(parts.worldBound.width, Is.GreaterThanOrEqualTo(picture.worldBound.width), "The whole width.");

            // Narrower still: nothing is squeezed into a column of single characters.
            _root.Content.style.width = 760f;
            yield return null;
            yield return null;
            Assert.That(parts.worldBound.width, Is.GreaterThanOrEqualTo(240f));
            VisualElement winksText = card.WinksToggle.GetFirstAncestorOfType<SettingRow>().Q(className: SettingRow.UssClass + "__text");
            Assert.That(winksText.worldBound.width, Is.GreaterThanOrEqualTo(240f), "A setting's name and description keep their width; the switch goes under them if need be.");
        }

        [UnityTest]
        public IEnumerator ThePicture_MovesUpAndDown_KeepingItsShape()
        {
            FaceTuningCard card = _root.Content.Q<FaceTuningCard>();
            yield return null;
            card.Q<Card>().Expanded = true;
            yield return null;
            Rect frame = card.Frame.worldBound;
            float topAtDefault = card.Preview.worldBound.yMin;

            card.PictureHeight.value = 0f;
            yield return null;
            Assert.That(card.Preview.worldBound.yMax, Is.EqualTo(frame.yMax).Within(0.5f), "The bottom of the stream fills the frame's bottom.");
            Assert.That(card.Preview.worldBound.yMin, Is.LessThan(topAtDefault), "The picture moved.");

            card.PictureHeight.value = 100f;
            yield return null;
            Assert.That(card.Preview.worldBound.yMin, Is.EqualTo(frame.yMin).Within(0.5f), "The top of the stream at the frame's top.");
            Assert.That(card.Preview.worldBound.width, Is.EqualTo(frame.width * FaceTuningCard.DefaultZoom / 100f).Within(1f), "Enlarged, and only moved.");
            Assert.That(FaceTuningCard.Crop(250f, FaceTuningCard.DefaultZoom), Is.EqualTo(FaceTuningCard.Crop(100f, FaceTuningCard.DefaultZoom)), "Kept within the stream.");

            (float left, float top, float width, float height) = FaceTuningCard.Layout(new Rect(0.25f, 0.5f, 0.5f, 0.5f));
            Assert.That((left, top, width, height), Is.EqualTo((-50f, 0f, 200f, 200f)), "The top middle quarter, twice as large.");
        }

        [UnityTest]
        public IEnumerator ThePicture_ZoomsAboutTheStreamsMiddle_WithinTheStream()
        {
            FaceTuningCard card = _root.Content.Q<FaceTuningCard>();
            card.Q<Card>().Expanded = true;
            yield return null;
            Rect frame = card.Frame.worldBound;
            Assert.That(card.PictureZoom.value, Is.EqualTo(FaceTuningCard.DefaultZoom));

            card.PictureZoom.value = 100f;
            yield return null;
            Assert.That(card.Preview.worldBound.width, Is.EqualTo(frame.width).Within(0.5f), "100% shows the whole stream.");
            Assert.That(card.Preview.worldBound.xMin, Is.EqualTo(frame.xMin).Within(0.5f));

            card.PictureZoom.value = 400f;
            yield return null;
            Assert.That(card.Preview.worldBound.width, Is.EqualTo(frame.width * 4f).Within(1f));
            Assert.That(card.Preview.worldBound.center.x, Is.EqualTo(frame.center.x).Within(0.5f), "About the middle.");

            Assert.That(FaceTuningCard.Crop(100f, 200f), Is.EqualTo(new Rect(0.25f, 0.5f, 0.5f, 0.5f)), "The top middle quarter.");
            Assert.That(FaceTuningCard.Crop(0f, 50f), Is.EqualTo(new Rect(0f, 0f, 1f, 1f)), "Never smaller than the stream.");
        }

        [Test]
        public void ThePicture_LooksAtTheAvatarFrame_WhereverAndHoweverLargeItIs()
        {
            // The avatar in the stream's bottom right quarter; values exact in binary.
            var area = new Rect(0.5f, 0f, 0.5f, 0.5f);
            Assert.That(FaceTuningCard.Crop(100f, 100f, area), Is.EqualTo(new Rect(0.5f, 0f, 0.5f, 0.5f)), "100% shows the frame's whole height, about its middle.");
            Assert.That(FaceTuningCard.Crop(100f, 200f, area), Is.EqualTo(new Rect(0.625f, 0.25f, 0.25f, 0.25f)), "The top of the frame, enlarged against its height.");
            Assert.That(FaceTuningCard.Crop(0f, 200f, area), Is.EqualTo(new Rect(0.625f, 0f, 0.25f, 0.25f)), "The bottom of the frame.");
            Assert.That(FaceTuningCard.Crop(100f, 200f, new Rect(0.75f, 0f, 0.25f, 1f)), Is.EqualTo(new Rect(0.5f, 0.5f, 0.5f, 0.5f)), "Kept within the stream at its edge.");
            Assert.That(FaceTuningCard.Crop(100f, 200f, new Rect(0f, 0f, 1f, 1f)), Is.EqualTo(FaceTuningCard.Crop(100f, 200f)), "A full-stream frame looks as without one.");

            var frame = new AvatarFrameStub(new NormalizedRect(0.5, 0.5, 0.5, 0.5));
            Assert.That(FaceTuningCard.AreaOf(frame), Is.EqualTo(area), "The placement, from the top left, as UV from the bottom left.");
            frame.Shown.Value = false;
            Assert.That(FaceTuningCard.AreaOf(frame), Is.Null, "Without the avatar, the whole stream.");
            Assert.That(FaceTuningCard.AreaOf(null), Is.Null);
        }

        /// <summary>Stands in for the avatar's frame (Stage detailed design 7.2).</summary>
        private sealed class AvatarFrameStub : IFrameSource
        {
            private readonly ObservableValue<FrameLayout> _layout;
            private readonly ObservableValue<string> _name = new ObservableValue<string>(string.Empty);

            public AvatarFrameStub(NormalizedRect placement)
            {
                _layout = new ObservableValue<FrameLayout>(FrameLayout.Create(placement));
            }

            public ObservableValue<bool> Shown { get; } = new ObservableValue<bool>(true);

            public string Id => "avatar";

            public string NameKey => null;

            public IReadOnlyObservable<string> DisplayName => _name;

            public IReadOnlyObservable<bool> Visible => Shown;

            public double SourceAspect => 1.0;

            public Texture Video => null;

            public IReadOnlyObservable<FrameLayout> Layout => _layout;

            public void PreviewLayout(FrameLayout layout)
            {
            }

            public Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }
        }

        [UnityTest]
        public IEnumerator TheLightingCard_ChangesTheChosenLight_AndFollowsTheStage()
        {
            LightingCard card = ShowLighting();
            Assert.That(card, Is.Not.Null, "On the stage page.");
            yield return null;
            Assert.That(card.Intensity.value, Is.EqualTo(70f).Within(1e-3f), "70% by default.");
            Assert.That(card.Kind.value, Is.EqualTo(0), "The whole stage, as the light always was.");
            Assert.That(card.Distance.enabledSelf, Is.False, "A whole-stage light has no distance.");
            Assert.That(card.Query<SettingRow>().ToList().Where(row => string.IsNullOrEmpty(row.HelpKey)), Is.Empty, "Every row is explained.");
            Assert.That(card.Query<ValueSlider>().ToList().Where(slider => string.IsNullOrEmpty(slider.HelpKey)), Is.Empty, "Every slider too.");

            // Measured on the real styles: the settings scroll beside the picture, so the avatar stays in view
            // however long the list is (user's report, 2026-11-22).
            Rect picture = card.Q(className: LightingCard.PictureClass).worldBound;
            Rect settings = card.Settings.worldBound;
            Assert.That(settings.xMin >= picture.xMax - 0.5f || settings.yMin >= picture.yMax - 0.5f, Is.True, "Beside the picture, or under it on a narrow window.");
            Assert.That(settings.height, Is.LessThanOrEqualTo(480.5f), "Scrolled, not as long as the list.");
            Assert.That(card.Settings.contentContainer.worldBound.height, Is.GreaterThan(settings.height), "The list is longer than what shows.");

            card.Intensity.value = 60f;
            Assert.That(_lighting.Lighting.Value.Lights[0].Intensity, Is.EqualTo(0.6f).Within(1e-5f));
            card.Kind.value = 1;
            Assert.That(_lighting.Lighting.Value.Lights[0].Kind, Is.EqualTo(StageLightKind.Spot));
            Assert.That(card.Distance.enabledSelf, Is.True);
            card.Yaw.value = 40f;
            Assert.That(_lighting.Lighting.Value.Lights[0].Yaw, Is.EqualTo(40f));

            // A stage color has no temperature.
            Assert.That(card.Temperature.enabledSelf, Is.True);
            card.ColorChoice.value = StageLightColors.Pink;
            Assert.That(_lighting.Lighting.Value.Lights[0].ColorId, Is.EqualTo(StageLightColors.Pink));
            Assert.That(card.Temperature.enabledSelf, Is.False);
            Assert.That(card.Temperature.TooltipKey, Is.EqualTo(LightingStrings.WhiteOnly), "Says why.");
            Assert.That(card.Swatch.style.backgroundColor.value, Is.EqualTo(StageLightColors.ColorOf(_lighting.Lighting.Value.Lights[0])));

            _lighting.SetLighting(_lighting.Lighting.Value.WithAmbient(0.4f).WithLight(0, StageLight.Default.WithIntensity(1.2f)));
            Assert.That(card.Intensity.value, Is.EqualTo(120f).Within(1e-3f), "Follows a change made elsewhere.");
            Assert.That(card.Ambient.value, Is.EqualTo(40f).Within(1e-3f));
            Assert.That(card.Kind.value, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator ACustomColor_IsSetByItsCode_OrByItsChannels()
        {
            LightingCard card = ShowLighting();
            yield return null;
            Assert.That(card.CustomColor.CodeField.enabledSelf, Is.False, "Only for a custom color.");
            Assert.That(card.CustomColor.CodeField.value, Is.EqualTo(StageLightColors.ToCode(StageLightColors.ColorOf(StageLight.Default))), "A named color's code can be read.");

            card.ColorChoice.value = StageLightColors.Pink;
            card.ColorChoice.value = StageLightColors.Custom;
            Assert.That(_lighting.Lighting.Value.Lights[0].ColorId, Is.EqualTo(StageLightColors.ToCode(StageLightColors.ColorOf(StageLight.Default.WithColor(StageLightColors.Pink)))), "Starts from the color it had.");
            Assert.That(card.CustomColor.CodeField.enabledSelf, Is.True);
            Assert.That(card.Temperature.enabledSelf, Is.False);

            card.CustomColor.CodeField.value = "#nope";
            PressEnter(card.CustomColor.CodeField);

            yield return null;
            Assert.That(card.CustomColor.CodeField.ErrorKey, Is.EqualTo(ColorInputStrings.CodeInvalid));
            card.CustomColor.CodeField.value = "#00ff80";
            PressEnter(card.CustomColor.CodeField);

            yield return null;
            Assert.That(card.CustomColor.CodeField.ErrorKey, Is.Null);
            Assert.That(_lighting.Lighting.Value.Lights[0].ColorId, Is.EqualTo("#00FF80"));
            Assert.That(card.CustomColor.SecondSlider.value, Is.EqualTo(255f));

            card.CustomColor.FirstSlider.value = 16f;
            Assert.That(_lighting.Lighting.Value.Lights[0].ColorId, Is.EqualTo("#10FF80"));
            Assert.That(ColorInput.WithChannel(new Color(1f, 0f, 0f), 2, 255), Is.EqualTo("#FF00FF"));

            // The same sliders as hue, saturation, and value.
            card.CustomColor.ChannelMode.value = "hsv";
            Assert.That(card.CustomColor.FirstSlider.LabelKey, Is.EqualTo(ColorInputStrings.Hue));
            Assert.That(card.CustomColor.FirstSlider.HighValue, Is.EqualTo(360f));
            card.CustomColor.CodeField.value = "#FF0000";
            PressEnter(card.CustomColor.CodeField);
            Assert.That(card.CustomColor.ThirdSlider.value, Is.EqualTo(100f), "Full value.");
            card.CustomColor.FirstSlider.value = 120f;
            Assert.That(_lighting.Lighting.Value.Lights[0].ColorId, Is.EqualTo("#00FF00"), "Hue 120° is green.");
            Assert.That(ColorInput.WithHsvChannel(new Color(1f, 0f, 0f), 1, 0f), Is.EqualTo("#FFFFFF"), "No saturation is white.");
            Assert.That(ColorInput.ToHsv(new Color(0f, 0f, 1f)), Is.EqualTo(new Vector3(240f, 100f, 100f)));
        }

        private static void PressEnter(VisualElement target)
        {
            using KeyDownEvent enter = KeyDownEvent.GetPooled('\n', KeyCode.Return, EventModifiers.None);
            enter.target = target;
            target.SendEvent(enter);
        }

        [UnityTest]
        public IEnumerator ThePlacementView_IsOpenOnlyWhileShown_AndFollowsTheChosenLight()
        {
            LightingCard card = ShowLighting();
            Assert.That(card.View, Is.Not.Null);
            Assert.That(card.PictureTabs.value, Is.EqualTo(0), "Placement first.");

            // The view checks now and then whether it is shown.
            yield return new WaitForSeconds(0.4f);
            Assert.That(card.View.IsOpen, Is.True);
            Assert.That(_stageView.Opens, Is.EqualTo(1));
            Assert.That(_stageView.Selected, Is.EqualTo(Stage.StageViewItems.Light(0)));

            Submit(card.AddButton);
            Assert.That(_stageView.Selected, Is.EqualTo(Stage.StageViewItems.Light(1)), "The new light is chosen in the view too.");

            // Which way a drag turns the view, kept with the UI settings.
            Assert.That(card.InvertXToggle, Is.Not.Null);
            card.InvertXToggle.value = true;
            Assert.That(_root.Settings.StageViewInvertX, Is.True);
            Assert.That(_root.Settings.StageViewInvertY, Is.False);
            card.InvertYToggle.value = true;
            Assert.That(_root.Settings.StageViewInvertY, Is.True);
            Assert.That(card.View.Preferences, Is.SameAs(_root.Settings));

            card.PictureTabs.value = 1;
            Assert.That(card.View.IsOpen, Is.False, "The stream Tab closes it.");
            Assert.That(_stageView.Opens, Is.Zero);
            Assert.That(card.ViewOptions.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Only with Placement.");
            yield return null;
            Assert.That(card.Preview.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(card.Preview.resolvedStyle.width, Is.GreaterThan(100f), "Fills the frame (it had no width, user's report).");

            card.PictureTabs.value = 0;
            ((SetupScreen)_root.Shell.Host.GetScreen("setup")).Tabs.value = SetupScreen.AudioPage;
            yield return new WaitForSeconds(0.4f);
            Assert.That(_stageView.Opens, Is.Zero, "Another page closes it.");
        }

        [UnityTest]
        public IEnumerator ControlsOnOneRow_AreSApart()
        {
            // Measured on the real styles (components.md 3.9): the space never reached them before (2026-11-22).
            LightingCard card = ShowLighting();
            yield return null;
            Assert.That(card.RemoveButton.worldBound.xMin - card.AddButton.worldBound.xMax, Is.EqualTo(8f).Within(0.5f), "The title band's buttons.");
            Assert.That(card.ColorChoice.worldBound.xMin - card.Swatch.worldBound.xMax, Is.EqualTo(8f).Within(0.5f), "The swatch and the color.");
            Assert.That(card.ColorChoice.worldBound.xMax, Is.LessThanOrEqualTo(card.Settings.contentContainer.worldBound.xMax + 0.5f), "Still inside, though the row is pulled left.");
        }

        [UnityTest]
        public IEnumerator AMarkersNumber_CanBeRead_WhateverTheLightsColor()
        {
            // A dark custom color made the number unreadable on a filled marker (2026-11-23): the color is now its ring.
            LightingCard card = ShowLighting();
            yield return new WaitForSeconds(0.4f);
            var dark = new Color(0.1f, 0.05f, 0.2f);
            _stageView.SetMarkers(
                new Stage.StageViewMarker("light:0", "1", new Vector2(0.5f, 0.5f), true, dark),
                new Stage.StageViewMarker("light:1", "2", new Vector2(0.3f, 0.5f), true, Color.white));
            yield return null;

            foreach (Label marker in card.View.MarkerLabels)
            {
                Color fill = marker.resolvedStyle.backgroundColor;
                Color text = marker.resolvedStyle.color;
                float Luminance(Color c) => (0.2126f * c.linear.r) + (0.7152f * c.linear.g) + (0.0722f * c.linear.b);
                float lighter = Mathf.Max(Luminance(fill), Luminance(text));
                float darker = Mathf.Min(Luminance(fill), Luminance(text));
                Assert.That((lighter + 0.05f) / (darker + 0.05f), Is.GreaterThanOrEqualTo(4.5f), $"Marker {marker.text}: the number on its fill.");
            }

            Assert.That(card.View.MarkerLabels[0].resolvedStyle.borderTopColor, Is.EqualTo(dark), "The light's color is the ring.");
        }

        [Test]
        public void AMarker_IsPickedNearItsCenter_AndTheNearestWins()
        {
            var markers = new[]
            {
                new Stage.StageViewMarker("light:0", "1", new Vector2(0.5f, 0.5f), true, Color.white),
                new Stage.StageViewMarker("light:1", "2", new Vector2(0.55f, 0.5f), true, Color.white),
                new Stage.StageViewMarker("light:2", "3", new Vector2(0.2f, 0.2f), false, Color.white),
            };
            var size = new Vector2(400f, 200f);
            Assert.That(StageEditing.StageViewPanel.Pick(markers, new Vector2(204f, 100f), size), Is.EqualTo("light:0"));
            Assert.That(StageEditing.StageViewPanel.Pick(markers, new Vector2(218f, 100f), size), Is.EqualTo("light:1"));
            Assert.That(StageEditing.StageViewPanel.Pick(markers, new Vector2(80f, 40f), size), Is.Null, "Not one out of view.");
            Assert.That(StageEditing.StageViewPanel.Pick(markers, new Vector2(300f, 100f), size), Is.Null);
        }

        [UnityTest]
        public IEnumerator Lights_AreAddedUpToFour_AndTheLastOneStays()
        {
            LightingCard card = ShowLighting();
            yield return null;
            Assert.That(card.RemoveButton.enabledSelf, Is.False, "Never without a light.");
            Assert.That(card.RemoveButton.resolvedStyle.opacity, Is.EqualTo(1f), "Disabled but opaque, so it reads on the title band.");
            Assert.That(card.LightChoice.IsItemEnabled(1), Is.False);

            Submit(card.AddButton);
            Assert.That(_lighting.Lighting.Value.Lights.Count, Is.EqualTo(2));
            Assert.That(card.Selected, Is.EqualTo(1), "The new light is the one being set.");
            Assert.That(card.Kind.value, Is.EqualTo(1), "Added as a spot.");
            card.Intensity.value = 50f;
            Assert.That(_lighting.Lighting.Value.Lights[1].Intensity, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(_lighting.Lighting.Value.Lights[0].Intensity, Is.EqualTo(StageLight.Default.Intensity), "The first is left as it was.");

            Submit(card.AddButton);
            Submit(card.AddButton);
            Assert.That(_lighting.Lighting.Value.Lights.Count, Is.EqualTo(StageLighting.MaxLights));
            Assert.That(card.AddButton.enabledSelf, Is.False);
            Assert.That(card.AddButton.TooltipKey, Is.EqualTo(LightingStrings.AddFull));

            Submit(card.RemoveButton);
            Assert.That(_lighting.Lighting.Value.Lights.Count, Is.EqualTo(3));
            Assert.That(card.Selected, Is.EqualTo(2), "The light before the removed one.");

            card.LightChoice.value = 0;
            Submit(card.ResetButton);
            Assert.That(_lighting.Lighting.Value, Is.EqualTo(StageLighting.Default));
            Assert.That(card.Selected, Is.EqualTo(0));
        }

        [Test]
        public void TheChosenLight_IsTheLastOne_WhenItIsGone()
        {
            StageLighting two = StageLighting.Default.WithAdded(StageLight.Added);
            Assert.That(LightingCard.SelectedIn(two, 1), Is.EqualTo(1));
            Assert.That(LightingCard.SelectedIn(two, 3), Is.EqualTo(1));
            Assert.That(LightingCard.SelectedIn(StageLighting.Default, 1), Is.EqualTo(0));
            Assert.That(LightingCard.SelectedIn(StageLighting.Default, -1), Is.EqualTo(0));
        }

        [Test]
        public void Movement_IsNothing_WithoutAnAvatar()
        {
            Assert.That(FaceTuningCard.Movement(null, FaceTuningPart.Eyes), Is.EqualTo(0f));
            var face = new FaceTarget();
            face[FacePart.EyeCloseLeft] = 0.8f;
            face[FacePart.EyeCloseRight] = 0.8f;
            face[FacePart.BrowDown] = 0.5f;
            Assert.That(FaceTuningCard.Movement(face, FaceTuningPart.Eyes), Is.EqualTo(0.8f));
            Assert.That(FaceTuningCard.Movement(face, FaceTuningPart.Brows), Is.EqualTo(0.5f));
        }

        [UnityTest]
        public IEnumerator TheSample_IsRegisteredWithoutTheFileScreen_AfterItsTermsAreShown()
        {
            ShowRegistration();
            yield return null;
            Assert.That(_root.Content.Q<AvatarRegistrationCard>().SampleButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Hidden without a sample.");

            Build(sample: "C:\\app\\Samples\\otoha-chan.vrm");
            AvatarRegistrationCard card = ShowRegistration();
            yield return null;
            Assert.That(card.SampleButton.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

            // Measured on the real styles: one above the other, both inside the Card (user's report, 2026-11-22).
            Rect register = card.RegisterButton.worldBound;
            Rect sampleButton = card.SampleButton.worldBound;
            Rect body = card.Q<Card>().worldBound;
            Assert.That(sampleButton.yMin - register.yMax, Is.EqualTo(8f).Within(0.5f), "Under the register button, S (8px) apart.");
            Assert.That(sampleButton.xMax, Is.LessThanOrEqualTo(body.xMax + 0.5f), "Not past the Card.");
            Assert.That(sampleButton.xMax, Is.EqualTo(register.xMax).Within(0.5f), "Right-aligned like a row's control.");

            Submit(card.SampleButton);
            yield return null;
            yield return null;
            ConfirmDialog dialog = _root.Dialogs.Current;
            Assert.That(dialog, Is.Not.Null, "Its terms are asked about as for any model.");
            Submit(dialog.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Imported, Is.EqualTo(new[] { "C:\\app\\Samples\\otoha-chan.vrm" }));
            Assert.That(_files.Opened, Is.Zero, "No file screen.");
        }

        [UnityTest]
        public IEnumerator CancelingTheFileScreen_RegistersNothing()
        {
            AvatarRegistrationCard card = ShowRegistration();
            _files.Path = null;

            Submit(card.RegisterButton);
            yield return null;

            Assert.That(_avatars.Imported, Is.Empty);
            Assert.That(_root.Dialogs.Current, Is.Null);
        }

        [UnityTest]
        public IEnumerator Adjustments_ShowOnlyWhatTheAvatarOffers_AndSendTheUsersChanges()
        {
            _avatars.Add("a", "A");
            yield return null;
            AvatarCard card = _root.Content.Q<AvatarCard>();
            AvatarAdjustmentsView view = card.Adjustments;

            Assert.That(view.Softness.resolvedStyle.display == DisplayStyle.None || view.Softness.worldBound.height == 0f, Is.True, "nothing without an avatar on the stream");

            var chosen = new Dictionary<AvatarExpression, string> { [AvatarExpression.Happy] = "Smile", [AvatarExpression.Sad] = null };
            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(
                true, new SwayTuning { Softness = 0.3f }, new[] { AvatarExpression.Happy, AvatarExpression.Sad }, new[] { "Smile", "Upset" }, chosen);
            yield return null;

            AvatarCard owner = _root.Content.Q<AvatarCard>();
            Assert.That(owner.Advanced.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the group shows once the avatar offers something");
            Assert.That(owner.Advanced.Expanded, Is.False, "closed at first (user's decision, 2026-12-01)");
            Assert.That(AvatarCard.OffersAny(null), Is.False);
            Assert.That(AvatarCard.OffersAny(new AvatarAdjustments(false, new SwayTuning(), null, null, null)), Is.True, "every avatar's body motion can be tuned");
            Assert.That(view.Softness.value, Is.EqualTo(30f));
            Assert.That(view.Breathing.value, Is.EqualTo(100f), "the default amount");
            Assert.That(view.Follow.value, Is.EqualTo(100f));
            Assert.That(view.ExpressionChoices[AvatarExpression.Happy].value, Is.EqualTo("Smile"));
            Assert.That(view.ExpressionChoices[AvatarExpression.Sad].value, Is.EqualTo(string.Empty), "none");

            view.Weight.value = 50f;
            view.Shift.value = 50f;
            view.ExpressionChoices[AvatarExpression.Sad].value = "Upset";
            view.ExpressionChoices[AvatarExpression.Happy].value = string.Empty;

            Assert.That(_avatars.SwaysSet.Last().Softness, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(_avatars.SwaysSet.Last().Weight, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(_avatars.ClipsSet, Is.EqualTo(new[] { (AvatarExpression.Sad, "Upset"), (AvatarExpression.Happy, (string)null) }));
            Assert.That(_avatars.IdlesSet, Is.EqualTo(new[] { new IdleTuning { Shift = 0.5f } }), "only the moved slider changes");

            // A VRM avatar has sway but no clips: the expression section goes.
            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(true, new SwayTuning(), null, null, null);
            yield return null;
            Assert.That(view.ExpressionChoices[AvatarExpression.Happy].worldBound.height, Is.EqualTo(0f).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator Adjustments_MadeWhileTheCardIsOffScreen_ShowWhenItComesBack()
        {
            _avatars.Add("a", "A");
            yield return null;
            AvatarCard card = _root.Content.Q<AvatarCard>();
            Assert.That(card.Advanced.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "nothing to tune yet: no group");

            // The avatar finishes loading while the user is on another page.
            VisualElement parent = card.parent;
            int index = parent.IndexOf(card);
            card.RemoveFromHierarchy();
            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(true, new SwayTuning { Softness = 0.4f }, null, null, null);
            yield return null;
            parent.Insert(index, card);
            yield return null;

            Assert.That(card.Advanced.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "the group shows what came while away");
            Assert.That(card.Adjustments.Softness.value, Is.EqualTo(40f));
        }

        [UnityTest]
        public IEnumerator SwayParts_ShowOnlyWithTwoOrMore_AndChangeOnePartOnTopOfTheWhole()
        {
            _avatars.Add("a", "A");
            yield return null;
            AvatarAdjustmentsView view = _root.Content.Q<AvatarCard>().Adjustments;

            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(true, new SwayTuning(), null, null, null, swayParts: new[] { "髪" });
            yield return null;
            Assert.That(view.SwayPart.worldBound.height, Is.EqualTo(0f).Within(0.5f), "one part sways as the whole");

            SwayTuning saved = new SwayTuning { Softness = 0.2f }.WithPart("耳", 0f, 0.4f);
            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(true, saved, null, null, null, swayParts: new[] { "髪", "耳" });
            yield return null;
            Assert.That(view.SwayPart.value, Is.EqualTo("髪"), "the first part at first");
            Assert.That(view.PartSoftness.value, Is.EqualTo(0f));
            Assert.That(view.PartReset.enabledSelf, Is.False, "nothing to reset");

            view.SwayPart.value = "耳";
            Assert.That(view.PartWeight.value, Is.EqualTo(40f).Within(1e-3f));
            Assert.That(view.PartReset.enabledSelf, Is.True);

            view.PartSoftness.value = 50f;
            SwayTuning sent = _avatars.SwaysSet.Last();
            Assert.That(sent.Softness, Is.EqualTo(0.2f).Within(1e-5f), "the whole stays");
            Assert.That(sent.PartOf("耳").Softness, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(sent.PartOf("耳").Weight, Is.EqualTo(0.4f).Within(1e-5f));

            view.Softness.value = 60f;
            Assert.That(_avatars.SwaysSet.Last().PartOf("耳").Weight, Is.EqualTo(0.4f).Within(1e-5f), "changing the whole keeps the parts");

            Submit(view.PartReset);

            Assert.That(_avatars.SwaysSet.Last().Parts.ContainsKey("耳"), Is.False, "reset: the part sways as the whole");
        }

        [UnityTest]
        public IEnumerator SwayParts_ShowTheAppsOwnPartInTheScreensLanguage_AndTuneIt()
        {
            _avatars.Add("a", "A");
            yield return null;
            AvatarAdjustmentsView view = _root.Content.Q<AvatarCard>().Adjustments;
            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(true, new SwayTuning(), null, null, null, swayParts: new[] { "髪", SwayParts.Other });
            yield return null;

            view.SwayPart.value = SwayParts.Other;
            _root.Localizer.SetLocale("en");
            yield return null;
            Assert.That(view.SwayPart.DisplayedText, Is.EqualTo("Other"));
            _root.Localizer.SetLocale("ja");
            yield return null;
            Assert.That(view.SwayPart.DisplayedText, Is.EqualTo("その他"));

            view.PartSoftness.value = 50f;
            Assert.That(_avatars.SwaysSet.Last().PartOf(SwayParts.Other).Softness, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(_avatars.SwaysSet.Last().PartOf("髪").IsNeutral, Is.True, "the authors' parts stay");
        }

        [UnityTest]
        public IEnumerator Look_ShowsToonControlsOnlyForToon_AndSendsTheUsersChanges()
        {
            _avatars.Add("a", "A");
            yield return null;
            AvatarLookView look = _root.Content.Q<AvatarCard>().Adjustments.Look;
            var materials = new[]
            {
                new AvatarMaterialState("m1", "_body", AvatarShaderChoice.Toon, 0.6f, 0.08f, 0f, false),
                new AvatarMaterialState("m2", "_hair", AvatarShaderChoice.Unlit, 1f, 0f, 0f, true),
            };
            var meshes = new[] { new AvatarMeshState("Body", "Body", true), new AvatarMeshState("Armature/Glasses", "Glasses", false) };
            _avatars.AdjustmentsValue.Value = new AvatarAdjustments(true, new SwayTuning(), null, null, null, materials, meshes);
            yield return null;

            Assert.That(look.Material.value, Is.EqualTo("m1"));
            Assert.That(look.Shadow.value, Is.EqualTo(60f).Within(1e-3f));
            Assert.That(look.Shadow.resolvedStyle.display == DisplayStyle.None, Is.False);
            Assert.That(look.Reset.enabledSelf, Is.False, "nothing changed yet");

            look.Outline.value = 20f;
            Assert.That(_avatars.LooksSet.Last().Key, Is.EqualTo("m1"));
            Assert.That(_avatars.LooksSet.Last().Change.OutlineWidth, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(_avatars.LooksSet.Last().Change.ShadowStrength, Is.EqualTo(0.6f).Within(1e-5f), "the others as shown");

            look.Material.value = "m2";
            yield return null;
            Assert.That(look.Shader.value, Is.EqualTo("unlit"));
            Assert.That(look.Shadow.worldBound.height, Is.EqualTo(0f).Within(0.5f), "no toon controls for Unlit");
            Assert.That(look.Reset.enabledSelf, Is.True);
            Submit(look.Reset);
            Assert.That(_avatars.LooksSet.Last(), Is.EqualTo(("m2", (MaterialLookOverride)null)));

            Assert.That(look.MeshToggles["Armature/Glasses"].value, Is.False);
            look.MeshToggles["Armature/Glasses"].value = true;
            Assert.That(_avatars.MeshesSet.Last(), Is.EqualTo(("Armature/Glasses", true)));
        }

        [Test]
        public void ClipChoices_StartWithNone_AndKeepTheAuthorsNames()
        {
            IReadOnlyList<SelectChoice> choices = AvatarAdjustmentsView.ClipChoices(new[] { "Smile", "怒り" });

            Assert.That(choices.Select(c => c.Id), Is.EqualTo(new[] { string.Empty, "Smile", "怒り" }));
            Assert.That(choices[0].TextKey, Is.EqualTo(AvatarStrings.ExpressionNone));
            Assert.That(choices[2].Text, Is.EqualTo("怒り"));
        }

        [UnityTest]
        public IEnumerator RegisteringAPackage_AsksWhichAvatar_ThenShowsItsReportAndTheTermsReminder()
        {
            var full = new AvatarCandidate("p1", "Pack_PC", "Assets/Pack_PC.prefab", false, new AvatarImportReport(
                new[] { new AvatarImportFinding(AvatarImportTopic.HumanBones, 55, string.Empty) },
                new[] { new AvatarImportFinding(AvatarImportTopic.Contacts, 3, string.Empty) }));
            var quest = new AvatarCandidate("p2", "Pack_Quest", "Assets/Pack_Quest.prefab", true, full.Report);
            _avatars.NextCandidates = new[] { full, quest };
            _avatars.NextInfo = new AvatarModelInfo("Pack_Quest", "vrchat", "1", false, new AvatarLicense(), null, full.Report, new[] { "利用規約.txt" });
            _files.Path = @"C:\avatars\Pack.unitypackage";
            AvatarRegistrationCard card = ShowRegistration();

            Submit(card.RegisterButton);
            yield return null;
            yield return null;

            // The choice: the full version first and chosen; Quest picked here.
            Assert.That(_root.Dialogs.Current, Is.Not.Null);
            SelectField choice = _root.Dialogs.Current.Q<SelectField>();
            Assert.That(choice.value, Is.EqualTo("p1"));
            Assert.That(_root.Dialogs.Current.Q<Label>(className: "vv-dialog__body").text, Does.Contain("2"), "the count of avatars");
            choice.value = "p2";
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Chosen?.Id, Is.EqualTo("p2"));
            Assert.That(_root.Dialogs.Current, Is.Not.Null, "then the confirmation");
            var lines = _root.Dialogs.Current.Query<Label>(className: AvatarImportView.LineClass).ToList().Select(l => l.text).ToList();
            Assert.That(lines.Any(l => l.Contains("55")), Is.True, "what can be used, with counts");
            Assert.That(lines.Any(l => l.Contains("3")), Is.True, "what cannot yet");
            Assert.That(lines.Any(l => l.Contains("利用規約.txt")), Is.True, "the terms file");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Imported, Is.Not.Empty);
        }

        [UnityTest]
        public IEnumerator Outfits_ShowOnlyForAvatarsThatCanWearThem_AndTheirSwitchesChangeTheAvatar()
        {
            _avatars.Add("a", "A");
            AvatarOutfitsView view = _root.Content.Q<AvatarCard>().Outfits;
            yield return null;
            Assert.That(view.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Hidden for a VRM avatar.");

            _avatars.CanWearOutfitsValue.Value = true;
            _avatars.OutfitsValue.Value = new[]
            {
                new AvatarOutfitView("o1", "Dress", AvatarOutfitStatus.Worn, new[] { new AvatarOutfitShapeView("Shrink_Chest", true, true) }),
                new AvatarOutfitView("o2", "Coat", AvatarOutfitStatus.Failed, Array.Empty<AvatarOutfitShapeView>()),
                new AvatarOutfitView("o3", "Hat", AvatarOutfitStatus.Missing, Array.Empty<AvatarOutfitShapeView>()),
                new AvatarOutfitView("o4", "Scarf", AvatarOutfitStatus.Loading, Array.Empty<AvatarOutfitShapeView>()),
            };
            yield return null;
            Assert.That(view.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(view.Query(className: AvatarOutfitsView.RowClass).ToList(), Has.Count.EqualTo(4));
            Assert.That(view.WornToggles["o1"].value, Is.True);
            Assert.That(view.WornToggles["o2"].value, Is.True, "A failed outfit is still asked to be worn.");
            Assert.That(view.WornToggles.ContainsKey("o3"), Is.False, "A missing outfit cannot be put on, only removed.");
            Assert.That(view.Rows.Query<StatusChip>().ToList().Select(c => c.Status), Is.EqualTo(new[] { StatusKind.Error, StatusKind.Warning, StatusKind.Idle }), "Status by shape, color, and text; one being put on is loading, not failed.");
            Assert.That(view.Adding.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Nothing is being read.");
            Assert.That(view.Query(className: AvatarOutfitsView.ShapeRowClass).ToList(), Has.Count.EqualTo(1));

            view.WornToggles["o1"].value = false;
            view.Q(className: AvatarOutfitsView.ShapeRowClass).Q<SwitchToggle>().value = false;
            Assert.That(_avatars.OutfitCalls, Is.EqualTo(new[] { "wear o1 False", "shape o1 Shrink_Chest False" }));
        }

        [UnityTest]
        public IEnumerator AddingAnOutfit_AsksWhichOne_ThenShowsItsReport_BeforeAdding()
        {
            _avatars.Add("a", "A");
            _avatars.CanWearOutfitsValue.Value = true;
            var report = new AvatarImportReport(
                new[] { new AvatarImportFinding(AvatarImportTopic.OutfitBones, 63, string.Empty) },
                new[] { new AvatarImportFinding(AvatarImportTopic.OutfitMenus, 1, string.Empty) });
            _avatars.NextOutfits = new[]
            {
                new OutfitCandidate("c1", "Dress", "Assets/Outfit/Pack/Dress.prefab", 1f, report),
                new OutfitCandidate("c2", "Dress", "Assets/Outfit/Other/Dress.prefab", 0.5f, report),
            };
            _files.Path = @"C:\outfits\Dress.unitypackage";
            _files.Extension = ".unitypackage";
            AvatarOutfitsView view = _root.Content.Q<AvatarCard>().Outfits;
            yield return null;

            Submit(view.AddButton);
            yield return null;
            yield return null;

            Assert.That(view.Adding.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "Shows the package is being read.");
            SelectField choice = _root.Dialogs.Current.Q<SelectField>();
            Assert.That(choice.value, Is.EqualTo("c1"), "The best fitting first.");
            choice.value = "c2";
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            var lines = _root.Dialogs.Current.Query<Label>(className: AvatarImportView.LineClass).ToList().Select(l => l.text).ToList();
            Assert.That(lines.Any(l => l.Contains("63")), Is.True, "What is fitted.");
            Assert.That(lines.Any(l => l.Contains("1")), Is.True, "What cannot be used yet.");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.OutfitsAdded, Is.EqualTo(new[] { @"C:\outfits\Dress.unitypackage" }));
            Assert.That(view.Adding.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Done reading.");
        }

        [UnityTest]
        public IEnumerator RemovingAnOutfit_AsksFirst()
        {
            _avatars.Add("a", "A");
            _avatars.CanWearOutfitsValue.Value = true;
            _avatars.OutfitsValue.Value = new[] { new AvatarOutfitView("o1", "Dress", AvatarOutfitStatus.Off, Array.Empty<AvatarOutfitShapeView>()) };
            AvatarOutfitsView view = _root.Content.Q<AvatarCard>().Outfits;
            yield return null;
            ActionButton remove = view.Q(className: AvatarOutfitsView.RowClass).Q<ActionButton>();

            Submit(remove);
            yield return null;
            Assert.That(_root.Dialogs.Current, Is.Not.Null);
            Assert.That(_avatars.OutfitCalls, Is.Empty, "Nothing removed before the answer.");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.OutfitCalls, Is.EqualTo(new[] { "remove o1" }));
        }

        [Test]
        public void OutfitCandidates_AreNamedWithTheirFolder()
        {
            var report = new AvatarImportReport(Array.Empty<AvatarImportFinding>(), Array.Empty<AvatarImportFinding>());
            Assert.That(AvatarOutfitsView.CandidateText(new OutfitCandidate("c", "Dress", "Assets/Outfit/PC/Dress.prefab", 1f, report)), Is.EqualTo("Dress (Outfit/PC)"));
            Assert.That(AvatarOutfitsView.CandidateText(new OutfitCandidate("c", "Dress", "Assets/Dress.prefab", 1f, report)), Is.EqualTo("Dress"));
        }

        [Test]
        public void ReportLines_TurnEachFindingIntoItsKey_WithTheCount()
        {
            var lines = AvatarImportView.Lines(new[]
            {
                new AvatarImportFinding(AvatarImportTopic.MouthShapes, 5, "aa, ih"),
                new AvatarImportFinding(AvatarImportTopic.OtherToolComponents, 12, "scripts"),
            });

            Assert.That(lines, Is.EqualTo(new[] { (AvatarImportStrings.TopicMouthShapes, 5), (AvatarImportStrings.TopicOtherToolComponents, 12) }));
            Assert.That(AvatarCard.ProblemKeyOf(AvatarProblem.NotPackage), Is.EqualTo(AvatarImportStrings.ProblemNotPackage));
        }

        [UnityTest]
        public IEnumerator Registering_IsOnATabOfItsOwn_AboveTheRegisteredAvatars()
        {
            _avatars.Add("a", "A");
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            AvatarRegistrationCard card = ShowRegistration();
            yield return null;

            // User's request, 2026-12-26: registering and unregistering moved off the avatar in use.
            Assert.That(screen.AvatarTabAt(SetupScreen.AvatarInUseTab).Q<AvatarRegistrationCard>(), Is.Null);
            Assert.That(screen.AvatarTabAt(SetupScreen.AvatarRegistrationTab).Q<AvatarRegistrationCard>(), Is.SameAs(card));
            Assert.That(card.RegisterButton.worldBound.yMax, Is.LessThan(card.RemoveButtons["a"].worldBound.yMin), "Registering first, then the list.");
        }

        [UnityTest]
        public IEnumerator ARegisteredAvatarsTerms_AreReadInADialog_WithoutChoosingIt()
        {
            _avatars.Add("a", "A");
            _avatars.Add("b", "B");
            AvatarRegistrationCard card = ShowRegistration();
            yield return null;

            // User's request, 2026-12-27: the terms of any registered avatar, from its row.
            Assert.That(card.TermsButtons.Keys, Is.EquivalentTo(new[] { "a", "b" }));
            Submit(card.TermsButtons["b"]);
            yield return null;
            ConfirmDialog dialog = _root.Dialogs.Current;
            Assert.That(dialog, Is.Not.Null);
            Assert.That(dialog.CancelShown, Is.False, "Only something to read: one button, which closes it.");
            Assert.That(dialog.Cancel.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            List<string> lines = dialog.Query<Label>(className: AvatarCard.LicenseLineClass).ToList().Select(label => label.text).ToList();
            Assert.That(lines, Does.Contain("B"), "The model's name.");
            Assert.That(lines, Does.Contain("Author B"), "Its authors.");
            Assert.That(dialog.Query<ActionButton>().ToList().Count(button => button.resolvedStyle.display == DisplayStyle.Flex), Is.EqualTo(1), "No Open buttons, which focus could not reach.");

            Submit(dialog.Confirm);
            yield return null;
            Assert.That(_root.Dialogs.Current, Is.Null);
            Assert.That(_avatars.CurrentAvatarId.Value, Is.EqualTo("a"), "Looking chose nothing.");
        }

        [UnityTest]
        public IEnumerator Unregistering_AsksFirst_AsADangerousOperation()
        {
            _avatars.Add("a", "A");
            AvatarRegistrationCard card = ShowRegistration();
            yield return null;

            Submit(card.RemoveButtons["a"]);
            yield return null;
            Assert.That(_root.Dialogs.Current, Is.Not.Null);
            Label named = _root.Dialogs.Current.Q<Label>(className: AvatarRegistrationCard.RemovedNameClass);
            Assert.That(named?.text, Is.EqualTo("A"), "The dialog names the avatar it unregisters.");
            Label title = _root.Dialogs.Current.Q<Label>(className: "vv-dialog__title");
            Assert.That(named.resolvedStyle.color, Is.EqualTo(title.resolvedStyle.color), "Readable like the title (user's report, 2026-11-29: it was dark on dark).");
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Removed, Is.EqualTo(new[] { "a" }));
            Assert.That(card.RemoveButtons.ContainsKey("a"), Is.False, "Gone from the list.");
            Assert.That(card.Q<Label>(className: CaptureSourceCard.InfoClass).resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "None left, said so.");
        }

        [UnityTest]
        public IEnumerator EveryRegisteredAvatar_CanBeUnregistered_InUseOrNot()
        {
            _avatars.Add("a", "A");
            _avatars.Add("b", "B");
            AvatarRegistrationCard card = ShowRegistration();
            yield return null;
            Assert.That(_avatars.CurrentAvatarId.Value, Is.EqualTo("a"), "The first one added is in use.");

            List<VisualElement> rows = card.Query(className: AvatarRegistrationCard.RowClass).ToList();
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[0].Q<StatusChip>()?.TextKey, Is.EqualTo(AvatarRegistrationStrings.InUse), "The one in use says so, with a shape and text.");
            Assert.That(rows[1].Q<StatusChip>(), Is.Null);

            Submit(card.RemoveButtons["b"]);
            yield return null;
            Submit(_root.Dialogs.Current.Confirm);
            yield return null;
            yield return null;

            Assert.That(_avatars.Removed, Is.EqualTo(new[] { "b" }), "One not in use.");
            Assert.That(_avatars.CurrentAvatarId.Value, Is.EqualTo("a"), "The avatar in use stays.");
        }

        [Test]
        public void AnAvatar_IsGone_OnlyWhenNoLongerListed()
        {
            var entries = new[] { new AvatarEntry("a", null, null) };
            Assert.That(AvatarRegistrationCard.IsGone(entries, "b"), Is.True);
            Assert.That(AvatarRegistrationCard.IsGone(entries, "a"), Is.False, "Kept when it could not be deleted.");
        }

        // The lighting is on the stage page (user's request, 2026-12-29), and its stage view opens only when shown.
        private LightingCard ShowLighting()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.StagePage;
            return screen.PageAt(SetupScreen.StagePage).Q<LightingCard>();
        }

        private AvatarRegistrationCard ShowRegistration()
        {
            var screen = (SetupScreen)_root.Shell.Host.GetScreen("setup");
            screen.Tabs.value = SetupScreen.AvatarPage;
            screen.AvatarTabs.value = SetupScreen.AvatarRegistrationTab;
            return _root.Content.Q<AvatarRegistrationCard>();
        }

        [UnityTest]
        public IEnumerator ChoosingAnAvatar_SelectsIt_AndTheChipFollowsTheState()
        {
            _avatars.Add("a", "A");
            _avatars.Add("b", "B");
            yield return null;
            AvatarCard card = _root.Content.Q<AvatarCard>();

            card.Choice.value = "b";
            yield return null;

            Assert.That(_avatars.CurrentAvatarId.Value, Is.EqualTo("b"));
            Assert.That(card.Status.Status, Is.EqualTo(StatusKind.Success));
            _avatars.SetState(AvatarState.Error, AvatarProblem.MissingBones);
            Assert.That(card.Status.Status, Is.EqualTo(StatusKind.Error));
            Assert.That(card.ProblemKey, Is.EqualTo(AvatarStrings.ProblemMissingBones));
        }

        [Test]
        public void Describe_PairsShapeColorAndText()
        {
            Assert.That(AvatarCard.Describe(AvatarState.None, AvatarProblem.None), Is.EqualTo((StatusKind.Idle, AvatarStrings.StateNone, (string)null)));
            Assert.That(AvatarCard.Describe(AvatarState.Loading, AvatarProblem.None).Kind, Is.EqualTo(StatusKind.Idle));
            Assert.That(AvatarCard.Describe(AvatarState.Ready, AvatarProblem.LoadFailed), Is.EqualTo((StatusKind.Success, AvatarStrings.StateReady, AvatarStrings.ProblemLoadFailed)), "A failed swap keeps the avatar and says so.");
            Assert.That(AvatarCard.Describe(AvatarState.Error, AvatarProblem.None).ProblemKey, Is.EqualTo(AvatarStrings.ProblemLoadFailed));
        }

        [Test]
        public void Choices_StartWithNone_AndNameUnusableAvatars()
        {
            var usable = new AvatarEntry("a", new AvatarProfile { DisplayName = "A" }, null);
            var broken = new AvatarEntry("b", null, null);
            IReadOnlyList<SelectChoice> choices = AvatarCard.Choices(new[] { usable, broken });

            Assert.That(choices.Select(c => c.Id), Is.EqualTo(new[] { string.Empty, "a", "b" }));
            Assert.That(choices[1].Text, Is.EqualTo("A"));
            Assert.That(choices[2].TextKey, Is.EqualTo(AvatarStrings.Unusable));
        }

        [Test]
        public void FormatText_ShowsAPackagedAvatar_ByItsFileType()
        {
            var (key, args) = AvatarCard.FormatText(new AvatarProfile { Format = "vrchat", FormatVersion = "1" });

            Assert.That(key, Is.EqualTo(AvatarStrings.FormatValue));
            Assert.That(args, Is.EqualTo(new (string, object)[] { ("format", "unitypackage"), ("version", string.Empty) }), "The other application is not named (user's decision, 2026-11-29).");
            Assert.That(AvatarCard.FormatText(new AvatarProfile { Format = "vrm", FormatVersion = "1.0" }).Args[0].Value, Is.EqualTo("VRM"));
        }

        [Test]
        public void LicenseLines_SayNotStated_RatherThanLeavingConditionsOut()
        {
            var license = new AvatarLicense { AvatarPermission = AvatarPermission.Everyone, LegacyLicenseName = "CC_BY", LicenseUrl = "https://example.com/l", OtherLicenseUrl = "file:///C:/x.exe" };
            IReadOnlyList<LicenseLine> lines = AvatarCard.LicenseLines("Model", license);

            Assert.That(lines.First().Text, Is.EqualTo("Model"));
            Assert.That(lines.Single(l => l.NameKey == AvatarStrings.LicenseAuthors).ValueKey, Is.EqualTo(AvatarStrings.ValueNotStated));
            Assert.That(lines.Single(l => l.NameKey == AvatarStrings.LicenseRedistribution).ValueKey, Is.EqualTo(AvatarStrings.ValueNotStated));
            Assert.That(lines.Single(l => l.NameKey == AvatarStrings.LicensePermission).ValueKey, Is.EqualTo(AvatarStrings.ValueEveryone));
            Assert.That(lines.Single(l => l.NameKey == AvatarStrings.LicenseLegacy).Text, Is.EqualTo("CC_BY"));
            Assert.That(lines.Single(l => l.NameKey == AvatarStrings.LicenseUrl).Url, Is.EqualTo("https://example.com/l"));
            LicenseLine other = lines.Single(l => l.NameKey == AvatarStrings.LicenseOtherUrl);
            Assert.That(other.Text, Is.EqualTo("file:///C:/x.exe"), "Shown as written.");
            Assert.That(other.Url, Is.Null, "But never opened.");
        }

        [TestCase("https://example.com/terms", true)]
        [TestCase("http://example.com/terms", false)]
        [TestCase("file:///C:/Windows/notepad.exe", false)]
        [TestCase("javascript:alert(1)", false)]
        [TestCase("example.com", false)]
        [TestCase(null, false)]
        public void OnlyHttpsLinks_AreOpened(string url, bool expected)
        {
            Assert.That(AvatarCard.IsOpenableUrl(url), Is.EqualTo(expected));
        }

        [Test]
        public void FileFilters_AreWin32Pairs()
        {
            string text = FileDialogFilters.ToWin32(new[] { new FileFilter("VRM files", new[] { ".vrm" }), new FileFilter("Both", new[] { ".a", ".b" }) });

            Assert.That(text, Is.EqualTo("VRM files (*.vrm)\0*.vrm\0Both (*.a;*.b)\0*.a;*.b\0\0"));
        }

        private static void Submit(VisualElement element)
        {
            using (NavigationSubmitEvent evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = element;
                element.SendEvent(evt);
            }
        }

        internal sealed class FakeMotions : IMotionLibrary
        {
            public List<MotionRecord> Records { get; } = new List<MotionRecord>();

            public IReadOnlyList<string> FileExtensions { get; } = new[] { ".vmd", ".zip" };

            public event Action Changed;

            public CrudResult<IReadOnlyList<MotionRecord>> List()
            {
                return CrudResult<IReadOnlyList<MotionRecord>>.Success(Records.ToList());
            }

            public CrudResult<MotionRecord> Get(string id)
            {
                MotionRecord record = Records.FirstOrDefault(r => r.Id == id);
                return record == null ? CrudResult<MotionRecord>.Fail(CrudError.NotFound, id) : CrudResult<MotionRecord>.Success(record);
            }

            public async Task<CrudResult<MotionAdded>> AddAsync(string sourcePath, Func<MotionPreview, Task<bool>> confirm, CancellationToken cancellationToken)
            {
                var terms = new[] { "readme.txt" };
                if (confirm != null && !await confirm(new MotionPreview(1, 1, terms)))
                {
                    return CrudResult<MotionAdded>.Success(new MotionAdded(Array.Empty<MotionRecord>(), terms, 1, declined: true));
                }

                MotionRecord added = Motion("motion-new", "dance", true);
                Records.Add(added);
                Changed?.Invoke();
                return CrudResult<MotionAdded>.Success(new MotionAdded(new[] { added }, terms, 1));
            }

            public CrudResult<MotionRecord> Update(string id, MotionChange change)
            {
                int index = Records.FindIndex(r => r.Id == id);
                if (index < 0)
                {
                    return CrudResult<MotionRecord>.Fail(CrudError.NotFound, id);
                }

                MotionRecord r = Records[index];
                Records[index] = new MotionRecord(r.Id, change.Name ?? r.Name, change.Enabled ?? r.Enabled, r.OriginalName, r.SourceName, r.TermsFiles, r.AddedAt, r.Path);
                Changed?.Invoke();
                return CrudResult<MotionRecord>.Success(Records[index]);
            }

            public CrudResult Delete(string id)
            {
                Records.RemoveAll(r => r.Id == id);
                Changed?.Invoke();
                return CrudResult.Success;
            }
        }

        private sealed class FakeFiles : IFileDialog
        {
            public string Path { get; set; }

            /// <summary>The file type the dialog is expected to offer.</summary>
            public string Extension { get; set; } = ".vrm";

            /// <summary>The file types, when the dialog offers several in one filter; null for <see cref="Extension"/> alone.</summary>
            public string[] Extensions { get; set; }

            public int Opened { get; private set; }

            public Task<string> OpenAsync(FileDialogOptions options)
            {
                Opened++;
                Assert.That(options.Filters.Single().Extensions, Is.EqualTo(Extensions ?? new[] { Extension }));
                return Task.FromResult(Path);
            }

            public Task<string> PickFolderAsync(string title)
            {
                return Task.FromResult<string>(null);
            }
        }

        internal sealed class FakeStageView : Stage.IStageView
        {
            private readonly ObservableValue<Texture> _image = new ObservableValue<Texture>(null);
            private readonly ObservableValue<IReadOnlyList<Stage.StageViewMarker>> _markers = new ObservableValue<IReadOnlyList<Stage.StageViewMarker>>(Array.Empty<Stage.StageViewMarker>());

            public int Opens { get; private set; }

            public string Selected { get; private set; }

            public IReadOnlyObservable<Texture> Image => _image;

            public IReadOnlyObservable<IReadOnlyList<Stage.StageViewMarker>> Markers => _markers;

            public void SetMarkers(params Stage.StageViewMarker[] markers)
            {
                _markers.Value = markers;
            }

            public IDisposable Open(int width, int height)
            {
                Opens++;
                bool closed = false;
                return new DisposeAction(() =>
                {
                    if (!closed)
                    {
                        closed = true;
                        Opens--;
                    }
                });
            }

            public void Orbit(Vector2 degrees)
            {
            }

            public void Zoom(float steps)
            {
            }

            public void Pan(Vector2 viewFraction)
            {
            }

            public void ResetView()
            {
            }

            public void Frame(string itemId)
            {
            }

            public void Select(string itemId)
            {
                Selected = itemId;
            }

            public bool BeginDrag(string itemId, Vector2 uv)
            {
                return false;
            }

            public void DragTo(Vector2 uv)
            {
            }

            public void EndDrag()
            {
            }

            private sealed class DisposeAction : IDisposable
            {
                private readonly Action _action;

                public DisposeAction(Action action)
                {
                    _action = action;
                }

                public void Dispose() => _action();
            }
        }

        internal sealed class FakeLighting : IStageLighting
        {
            private readonly ObservableValue<StageLighting> _lighting = new ObservableValue<StageLighting>(StageLighting.Default);

            public IReadOnlyObservable<StageLighting> Lighting => _lighting;

            public void SetLighting(StageLighting lighting)
            {
                _lighting.Value = lighting.Normalized();
            }
        }

        internal sealed class FakeAvatars : IAvatarService
        {
            private readonly ObservableValue<IReadOnlyList<AvatarEntry>> _avatars = new ObservableValue<IReadOnlyList<AvatarEntry>>(Array.Empty<AvatarEntry>());
            private readonly ObservableValue<string> _current = new ObservableValue<string>(null);
            private readonly ObservableValue<AvatarState> _state = new ObservableValue<AvatarState>(AvatarState.None);
            private readonly ObservableValue<AvatarProblem> _problem = new ObservableValue<AvatarProblem>(AvatarProblem.None);

            public List<string> Imported { get; } = new List<string>();

            public AvatarShake Shake { get; set; } = AvatarShake.None;

            public List<string> Removed { get; } = new List<string>();

            public IReadOnlyObservable<IReadOnlyList<AvatarEntry>> Avatars => _avatars;

            public IReadOnlyObservable<string> CurrentAvatarId => _current;

            public IReadOnlyObservable<AvatarState> State => _state;

            public IReadOnlyObservable<AvatarProblem> Problem => _problem;

            public IReadOnlyObservable<float?> Height { get; } = new ObservableValue<float?>(null);

            public IReadOnlyList<string> Extensions { get; } = new[] { ".vrm" };

            private readonly ObservableValue<FaceTuning> _tuning = new ObservableValue<FaceTuning>(new FaceTuning());

            private readonly ObservableValue<FingerTuning> _fingerTuning = new ObservableValue<FingerTuning>(new FingerTuning());

            public IReadOnlyObservable<FaceTuning> FaceTuning => _tuning;

            public FaceTarget Face { get; set; }

            public BodyTarget Body { get; set; }

            public void SetFaceTuning(FaceTuning tuning)
            {
                _tuning.Value = tuning;
            }

            public IReadOnlyObservable<FingerTuning> FingerTuning => _fingerTuning;

            public void SetFingerTuning(FingerTuning tuning)
            {
                _fingerTuning.Value = tuning;
            }

            public ObservableValue<AvatarMotion> MotionValue { get; } = new ObservableValue<AvatarMotion>(AvatarMotion.Tracking);

            public IReadOnlyObservable<AvatarMotion> Motion => MotionValue;

            public IMotionLibrary Motions => MotionsValue;

            public IMotionLibrary MotionsValue { get; set; }

            public void SetMotion(AvatarMotion motion)
            {
                MotionValue.Value = motion;
            }

            public ObservableValue<AvatarAdjustments> AdjustmentsValue { get; } = new ObservableValue<AvatarAdjustments>(null);

            public IReadOnlyObservable<AvatarAdjustments> Adjustments => AdjustmentsValue;

            public List<SwayTuning> SwaysSet { get; } = new List<SwayTuning>();

            public List<(AvatarExpression Expression, string Clip)> ClipsSet { get; } = new List<(AvatarExpression, string)>();

            public void SetSway(SwayTuning tuning)
            {
                SwaysSet.Add(tuning);
            }

            public List<IdleTuning> IdlesSet { get; } = new List<IdleTuning>();

            public void SetIdle(IdleTuning tuning)
            {
                IdlesSet.Add(tuning);
            }

            public void SetExpressionClip(AvatarExpression expression, string clip)
            {
                ClipsSet.Add((expression, clip));
            }

            public List<(string Key, MaterialLookOverride Change)> LooksSet { get; } = new List<(string, MaterialLookOverride)>();

            public List<(string Path, bool Shown)> MeshesSet { get; } = new List<(string, bool)>();

            public void SetMaterialLook(string key, MaterialLookOverride change)
            {
                LooksSet.Add((key, change));
            }

            public void SetMeshShown(string path, bool shown)
            {
                MeshesSet.Add((path, shown));
            }

            public ObservableValue<IReadOnlyList<AvatarOutfitView>> OutfitsValue { get; } = new ObservableValue<IReadOnlyList<AvatarOutfitView>>(Array.Empty<AvatarOutfitView>());

            public ObservableValue<bool> CanWearOutfitsValue { get; } = new ObservableValue<bool>(false);

            public IReadOnlyObservable<IReadOnlyList<AvatarOutfitView>> Outfits => OutfitsValue;

            public IReadOnlyObservable<bool> CanWearOutfits => CanWearOutfitsValue;

            /// <summary>What adding an outfit offers to choose from; null skips the choice.</summary>
            public IReadOnlyList<OutfitCandidate> NextOutfits { get; set; }

            public List<string> OutfitsAdded { get; } = new List<string>();

            public List<string> OutfitCalls { get; } = new List<string>();

            public async Task<OutfitImportResult> AddOutfitAsync(
                string avatarId,
                string path,
                Func<IReadOnlyList<OutfitCandidate>, Task<OutfitCandidate>> choose,
                Func<OutfitInfo, Task<bool>> confirm,
                CancellationToken cancellationToken)
            {
                OutfitCandidate chosen = null;
                if (NextOutfits != null)
                {
                    chosen = await choose(NextOutfits);
                    if (chosen == null)
                    {
                        return OutfitImportResult.UserDeclined();
                    }
                }

                var report = new AvatarImportReport(new[] { new AvatarImportFinding(AvatarImportTopic.OutfitBones, 40, string.Empty) }, Array.Empty<AvatarImportFinding>());
                if (!await confirm(new OutfitInfo(chosen?.Name ?? "Outfit", chosen?.Report ?? report, Array.Empty<string>())))
                {
                    return OutfitImportResult.UserDeclined();
                }

                OutfitsAdded.Add(path);
                return OutfitImportResult.Succeeded("outfit");
            }

            public Task<VirtualVessel.ProjectData.Records.CrudResult> RemoveOutfitAsync(string avatarId, string outfitId, CancellationToken cancellationToken)
            {
                OutfitCalls.Add($"remove {outfitId}");
                return Task.FromResult(VirtualVessel.ProjectData.Records.CrudResult.Success);
            }

            public Task<VirtualVessel.ProjectData.Records.CrudResult> WearOutfitAsync(string avatarId, string outfitId, bool worn, CancellationToken cancellationToken)
            {
                OutfitCalls.Add($"wear {outfitId} {worn}");
                return Task.FromResult(VirtualVessel.ProjectData.Records.CrudResult.Success);
            }

            public Task<VirtualVessel.ProjectData.Records.CrudResult> SetOutfitShapeAsync(string avatarId, string outfitId, string shape, bool on, CancellationToken cancellationToken)
            {
                OutfitCalls.Add($"shape {outfitId} {shape} {on}");
                return Task.FromResult(VirtualVessel.ProjectData.Records.CrudResult.Success);
            }

            public void Add(string id, string name)
            {
                var license = new AvatarLicense { Authors = { "Author " + name }, AvatarPermission = AvatarPermission.Everyone };
                _avatars.Value = _avatars.Value.Append(new AvatarEntry(id, new AvatarProfile { AvatarId = id, DisplayName = name, Format = "vrm", FormatVersion = "1.0", License = license }, null)).ToList();
                if (_current.Value == null)
                {
                    _current.Value = id;
                    _state.Value = AvatarState.Ready;
                }
            }

            public void SetState(AvatarState state, AvatarProblem problem)
            {
                _problem.Value = problem;
                _state.Value = state;
            }

            /// <summary>A package's avatars, to be offered through the choice; null imports a VRM file.</summary>
            public IReadOnlyList<AvatarCandidate> NextCandidates { get; set; }

            /// <summary>What the confirmation is shown; null shows a VRM model's.</summary>
            public AvatarModelInfo NextInfo { get; set; }

            public AvatarCandidate Chosen { get; private set; }

            public async Task<AvatarImportResult> ImportAsync(
                string path,
                Func<AvatarModelInfo, Task<bool>> confirm,
                CancellationToken cancellationToken,
                Func<IReadOnlyList<AvatarCandidate>, Task<AvatarCandidate>> choose = null)
            {
                if (NextCandidates != null && choose != null)
                {
                    Chosen = await choose(NextCandidates);
                    if (Chosen == null)
                    {
                        return AvatarImportResult.UserDeclined();
                    }
                }

                var license = new AvatarLicense { Authors = { "Author A" }, AvatarPermission = AvatarPermission.OnlyAuthor };
                if (!await confirm(NextInfo ?? new AvatarModelInfo("A", "vrm", "1.0", false, license, null)))
                {
                    return AvatarImportResult.UserDeclined();
                }

                Imported.Add(path);
                Add("a", "A");
                return AvatarImportResult.Succeeded(_avatars.Value.Last());
            }

            public Task SelectAsync(string avatarId, CancellationToken cancellationToken)
            {
                _current.Value = avatarId;
                _state.Value = avatarId == null ? AvatarState.None : AvatarState.Ready;
                return Task.CompletedTask;
            }

            public Task RemoveAsync(string avatarId, CancellationToken cancellationToken)
            {
                Removed.Add(avatarId);
                _avatars.Value = _avatars.Value.Where(e => e.Id != avatarId).ToList();

                // As the service: only the avatar in use is let go.
                if (_current.Value == avatarId)
                {
                    _current.Value = null;
                    _state.Value = AvatarState.None;
                }

                return Task.CompletedTask;
            }
        }
    }
}
