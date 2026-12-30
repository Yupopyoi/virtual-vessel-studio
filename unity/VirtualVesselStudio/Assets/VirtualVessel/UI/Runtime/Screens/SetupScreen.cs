using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Audio.Clips;
using VirtualVessel.Avatar;
using VirtualVessel.Capture;
using VirtualVessel.Tracking;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.StageEditing;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the settings screen's pages (docs/&lt;lang&gt;/ui/screens/setup.md 2).</summary>
    [StringKeys]
    public static class SetupPageStrings
    {
        public const string Quick = "setup.page.quick";
        public const string Video = "setup.page.video";
        public const string Audio = "setup.page.audio";
        public const string Avatar = "setup.page.avatar";
        public const string Stage = "setup.page.stage";
        public const string StreamScreen = "setup.page.stream-screen";
        public const string Output = "setup.page.output";
        public const string App = "setup.page.app";

        /// <summary>The avatar page's own tabs (setup.md 2): registering, the avatar's settings, and the desktop mascot with its motions.</summary>
        public const string AvatarRegistration = "setup.page.avatar.registration";
        public const string AvatarInUse = "setup.page.avatar.settings";
        public const string Mascot = "setup.page.mascot";
    }

    /// <summary>
    /// The settings screen (id "setup"): pages of Cards under tabs (docs/&lt;lang&gt;/ui/screens/setup.md 2),
    /// so that each subject is found in one place and the screen stays short as features are added.
    /// </summary>
    public sealed class SetupScreen : VisualElement, IScreen
    {
        public const string UssClass = "vv-setup";
        public const string PageClass = UssClass + "__page";

        /// <summary>The avatar page's own tabs, under the screen's.</summary>
        public const string AvatarTabsClass = UssClass + "__avatar-tabs";

        public const int QuickPage = 0;
        public const int VideoPage = 1;
        public const int AudioPage = 2;
        public const int AvatarPage = 3;
        public const int StagePage = 4;
        public const int StreamScreenPage = 5;
        public const int OutputPage = 6;
        public const int AppPage = 7;

        /// <summary>
        /// The avatar page's own tabs: registering first, as an avatar is registered before it is set up, then the
        /// avatar's settings, then the desktop mascot with the automatic motions it plays (user's request, 2026-12-29).
        /// </summary>
        public const int AvatarRegistrationTab = 0;
        public const int AvatarInUseTab = 1;
        public const int MascotTab = 2;

        // Stored in lastSetupPage: stable, unlike the order of the tabs. On the avatar page the id is its tab's;
        // "avatar" stays the avatar's settings, the tab it named before registering moved in front of it.
        private static readonly string[] s_pageIds = { "quick", "video", "audio", "avatar", "stage", "stream-screen", "output", "app" };
        private static readonly string[] s_avatarTabIds = { "avatar-registration", "avatar", "mascot" };

        // "motions", saved while the automatic motions had a tab of their own, opens the tab they are on now.
        private const string MotionsId = "motions";

        private readonly VisualElement[] _pages = new VisualElement[s_pageIds.Length];
        private readonly VisualElement[] _avatarTabs = new VisualElement[s_avatarTabIds.Length];

        /// <param name="services">What the Cards show; a service that is null is said to be unavailable or left out.</param>
        /// <param name="appSettings">The app settings Card, which the UI root builds from the UI's own settings.</param>
        /// <param name="pageId">The page to open with: the one saved last time, or null for the first.</param>
        /// <param name="pageChanged">Called with the id of a page the user opens.</param>
        /// <param name="viewPreferences">Which way a drag turns the lighting's stage view (setup.md 15.2); null shows no choice.</param>
        /// <param name="openLive">Opens the live screen, from the end of the quick settings (setup.md 16.7); null leaves out the button.</param>
        public SetupScreen(ScreenServices services, VisualElement appSettings, string pageId = null, Action<string> pageChanged = null, IStageViewPreferences viewPreferences = null, Action openLive = null)
        {
            services ??= new ScreenServices();
            AddToClassList(UssClass);

            Tabs = Ui.Tabs(SetupPageStrings.Quick, SetupPageStrings.Video, SetupPageStrings.Audio, SetupPageStrings.Avatar, SetupPageStrings.Stage, SetupPageStrings.StreamScreen, SetupPageStrings.Output, SetupPageStrings.App);
            Add(Tabs);
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i] = Page();
                Add(_pages[i]);
            }

            // The avatar page grew past one subject, so it has tabs of its own under the screen's (user's
            // request, 2026-12-26); each of its tabs is a page as the others are.
            AvatarTabs = Ui.Tabs(SetupPageStrings.AvatarRegistration, SetupPageStrings.AvatarInUse, SetupPageStrings.Mascot);
            AvatarTabs.AddToClassList(AvatarTabsClass);
            _pages[AvatarPage].Add(AvatarTabs);
            for (int i = 0; i < _avatarTabs.Length; i++)
            {
                _avatarTabs[i] = Page();
                _pages[AvatarPage].Add(_avatarTabs[i]);
            }

            // Choosing, registering and unregistering avatars, wherever on the screen, run one at a time.
            var avatarOperations = new AvatarOperations();

            // The game screen's device is chosen on its Card and in the quick settings, each showing the other's choice.
            ICaptureDeviceSource game = services.Captures?.Sources.FirstOrDefault(source => source.Kind == CaptureSourceKind.GameCapture) as ICaptureDeviceSource;
            CaptureDeviceChoice gameChoice = game == null ? null : new CaptureDeviceChoice(game, offersWindows: true, EmptyChoiceKey(game), GameSound(services.Audio));
            FillQuick(_pages[QuickPage], services, avatarOperations, game, gameChoice, openLive);
            FillVideo(_pages[VideoPage], services, gameChoice);
            FillAudio(_pages[AudioPage], services, _pages[VideoPage].Q<GameAudioRow>() != null);
            FillRegistration(_avatarTabs[AvatarRegistrationTab], services, avatarOperations);
            FillAvatar(_avatarTabs[AvatarInUseTab], services, avatarOperations);
            FillMascot(_avatarTabs[MascotTab], services);
            FillStage(_pages[StagePage], services, viewPreferences);
            FillStreamScreen(_pages[StreamScreenPage], services);
            FillOutput(_pages[OutputPage], services);
            FillApp(_pages[AppPage], services, appSettings);

            // A link per Card at the top of each page, as pages grew long (user's request, 2026-11-22); the
            // avatar page's links are in each of its tabs.
            foreach (VisualElement page in _pages.Where(p => p != _pages[AvatarPage]).Concat(_avatarTabs))
            {
                var index = new PageIndex();
                index.SetCards(PageIndex.CardsOf(page).ToList());
                page.Insert(0, index);
            }

            Tabs.SetValueWithoutNotify(PageOf(pageId));
            AvatarTabs.SetValueWithoutNotify(AvatarTabOf(pageId));
            ShowPage(Tabs.value);
            ShowAvatarTab(AvatarTabs.value);
            Tabs.RegisterValueChangedCallback(evt =>
            {
                ShowPage(evt.newValue);
                pageChanged?.Invoke(IdOf(evt.newValue, AvatarTabs.value));
            });
            AvatarTabs.RegisterValueChangedCallback(evt =>
            {
                ShowAvatarTab(evt.newValue);
                pageChanged?.Invoke(IdOf(AvatarPage, evt.newValue));
            });
        }

        private static VisualElement Page()
        {
            var page = new VisualElement();
            page.AddToClassList(PageClass);
            return page;
        }

        // A Card for a service, or a note that the service is not there.
        private static void AddOr(VisualElement page, bool available, Func<VisualElement> card, string unavailableKey)
        {
            page.Add(available ? card() : Ui.Text(unavailableKey, PlaceholderScreen.NoteClass, "vv-text-body"));
        }

        // The steps to start streaming, each also on its own page (user's request, 2026-12-29): set from the top,
        // they are enough to stream. A service that is not there leaves its step out, and the steps after it
        // move up; its own page says why.
        private static void FillQuick(VisualElement page, ScreenServices services, AvatarOperations avatarOperations, ICaptureDeviceSource game, CaptureDeviceChoice gameChoice, Action openLive)
        {
            var steps = new List<QuickStep>();
            void AddStep(VisualElement card, QuickStep step)
            {
                step.Index = steps.Count;
                steps.Add(step);
                page.Add(card);
            }

            if (services.Avatars == null && services.Tracking == null)
            {
                page.Add(Ui.Text(QuickSettingsStrings.Unavailable, PlaceholderScreen.NoteClass, "vv-text-body"));
            }

            if (services.Avatars != null)
            {
                var avatar = new QuickAvatarCard(services.Avatars, services.FileDialog, services.SampleAvatar, avatarOperations);
                AddStep(avatar, avatar.Step);
            }

            if (services.Tracking != null)
            {
                ICaptureDeviceSource camera = services.Captures?.Find(CaptureService.TrackingCameraId) as ICaptureDeviceSource;
                var motion = new QuickMotionCard(services.Avatars, services.Tracking, camera, services.StreamPreview);
                AddStep(motion, motion.Step);
            }

            if (game != null)
            {
                var capture = new QuickCaptureCard(game, gameChoice);
                AddStep(capture, capture.Step);
            }

            if (services.Backdrop != null)
            {
                // The Stage page's own backdrop Card, after the game screen: what the stream shows comes first
                // (user's request, 2026-12-30). Streaming goes on with the default backdrop.
                var backdrop = new BackdropCard(services.Backdrop, services.FileDialog);
                AddStep(backdrop, new QuickStep(backdrop.Card, null, QuickStepNeed.Optional));
            }

            if (QuickMicrophoneCard.CanShow(services.Audio))
            {
                var microphone = new QuickMicrophoneCard(services.Audio);
                AddStep(microphone, microphone.Step);
            }

            if (services.Audio != null && services.AudioClips != null)
            {
                // The audio page's own BGM Card: adding a file and playing it are what streaming starts with (user's
                // request, 2026-12-29). How BGM is mixed stays on the audio page.
                var bgm = new AudioClipCard(AudioClipKind.Bgm, services.AudioClips, services.Bgm, services.SoundEffects, services.FileDialog);
                AddStep(bgm, new QuickStep(bgm.Card, null, QuickStepNeed.Optional));
            }

            if (services.Streaming != null)
            {
                var streaming = new QuickStreamingCard(services.Streaming);
                AddStep(streaming, streaming.Step);
            }

            if (services.VideoQuality != null)
            {
                // The same Card as on the output page, under the name the step goes by here.
                var rendering = new RenderingCard(services.VideoQuality);
                rendering.Card.TitleKey = QuickSettingsStrings.RenderingTitle;
                AddStep(rendering, new QuickStep(rendering.Card, null, QuickStepNeed.Optional));
            }

            page.Add(new QuickReadyCard(steps, openLive));
        }

        // The game audio follows the game screen's device chosen, where the audio has it.
        private static Action<CaptureDevice, CaptureDevice> GameSound(IAudioService audio)
        {
            return GameAudioRow.CanShow(audio) ? (previous, next) => GameAudioRow.FollowVideo(audio, previous, next) : null;
        }

        // The capture sources; the tracking camera is set up in the tracking Card, which uses it.
        private static void FillVideo(VisualElement page, ScreenServices services, CaptureDeviceChoice gameChoice)
        {
            ICaptureSources captures = services.Captures;
            if (captures == null)
            {
                page.Add(Ui.Text(CaptureStrings.Unavailable, PlaceholderScreen.NoteClass, "vv-text-body"));
                return;
            }

            foreach (IVideoCaptureSource source in captures.Sources)
            {
                if (source is ICaptureDeviceSource device && source.Kind != CaptureSourceKind.Camera)
                {
                    // Audio that did not start (its plugin missing or another version) has no sources: the Card goes without the row.
                    GameAudioRow gameAudio = source.Kind == CaptureSourceKind.GameCapture && GameAudioRow.CanShow(services.Audio) ? new GameAudioRow(services.Audio) : null;
                    bool isGame = source.Kind == CaptureSourceKind.GameCapture;
                    page.Add(new CaptureSourceCard(device, TitleKey(source), EmptyChoiceKey(source), gameAudio, isGame, isGame ? gameChoice : null));
                }
            }
        }

        // The sources' mixer, then BGM and SE, then the voice conversion, since it converts the microphone (setup screen
        // 11, 14, 13).
        private static void FillAudio(VisualElement page, ScreenServices services, bool gameAudioOnVideo)
        {
            AddOr(page, services.Audio != null, () => new AudioCard(services.Audio, services.SystemSettings, gameAudioOnVideo), AudioStrings.Unavailable);
            if (services.Audio != null && services.AudioClips != null)
            {
                var bgm = new AudioClipCard(AudioClipKind.Bgm, services.AudioClips, services.Bgm, services.SoundEffects, services.FileDialog);
                if (services.Audio != null)
                {
                    // How BGM is mixed, under its list (setup.md 14.1).
                    bgm.Card.Add(new BgmMixRows(services.Audio));
                }

                page.Add(bgm);
                page.Add(new AudioClipCard(AudioClipKind.SoundEffect, services.AudioClips, services.Bgm, services.SoundEffects, services.FileDialog, services.Shortcuts));
            }

            if (services.Audio != null && services.Voice != null)
            {
                page.Add(new VoiceCard(services.Voice));
            }
        }

        private static void FillAvatar(VisualElement page, ScreenServices services, AvatarOperations avatarOperations)
        {
            IAvatarService avatars = services.Avatars;
            AddOr(page, avatars != null, () => new AvatarCard(avatars, services.FileDialog, avatarOperations), AvatarStrings.Unavailable);
            ICaptureDeviceSource camera = services.Captures?.Find(CaptureService.TrackingCameraId) as ICaptureDeviceSource;
            AddOr(page, services.Tracking != null && camera != null, () => new TrackingCard(services.Tracking, camera, avatars), TrackingStrings.Unavailable);
            if (avatars != null)
            {
                page.Add(new FaceTuningCard(avatars, services.StreamPreview, services.AvatarFrame));
            }
        }

        // The stage the avatar stands on (user's request, 2026-12-29): its lighting now, and the stages to come.
        private static void FillStage(VisualElement page, ScreenServices services, IStageViewPreferences viewPreferences)
        {
            AddOr(page, services.Backdrop != null, () => new BackdropCard(services.Backdrop, services.FileDialog), BackdropStrings.Unavailable);
            AddOr(page, services.Lighting != null, () => new LightingCard(services.Lighting, services.StreamPreview, services.StageView, viewPreferences), LightingStrings.Unavailable);
        }

        // Where everything goes on the stream (system design 11.16): what the pages before this one set up, arranged together.
        private static void FillStreamScreen(VisualElement page, ScreenServices services)
        {
            AddOr(page, StreamPlacement.CanEdit(services.StreamPreview, services.FrameSources), () => new StreamScreenEditor(services.StreamPreview, services.FrameSources), StreamScreenStrings.Unavailable);
        }

        // The desktop mascot, on a tab of its own (user's request, 2026-12-27), with the automatic motions it plays,
        // which had a tab of their own until 2026-12-29 (user's request): the mascot is where they are seen most.
        // The mascot only on a PC that can show it; the motions wherever avatars move.
        private static void FillMascot(VisualElement page, ScreenServices services)
        {
            AddOr(page, services.Avatars != null && services.Mascot != null, () => new DesktopMascotCard(services.Mascot, services.Avatars), DesktopMascotStrings.Unavailable);
            IMotionLibrary motions = services.Avatars?.Motions;
            AddOr(page, motions != null, () =>
            {
                Card card = Ui.Card(AvatarMotionStrings.CardTitle);
                card.Add(new AvatarMotionsView(motions, services.FileDialog));
                return card;
            }, AvatarMotionStrings.Unavailable);
        }

        // Registering and unregistering, apart from the avatar in use (user's request, 2026-12-26).
        private static void FillRegistration(VisualElement page, ScreenServices services, AvatarOperations avatarOperations)
        {
            IAvatarService avatars = services.Avatars;
            AddOr(page, avatars != null, () => new AvatarRegistrationCard(avatars, services.FileDialog, services.SampleAvatar, avatarOperations), AvatarStrings.Unavailable);
        }

        private static void FillOutput(VisualElement page, ScreenServices services)
        {
            // First: it sets the size of what the recording and streaming Cards below send (setup.md 18).
            if (services.VideoQuality != null)
            {
                page.Add(new RenderingCard(services.VideoQuality));
            }

            AddOr(page, services.Recording != null, () => new RecordingCard(services.Recording, services.FileDialog, services.Explorer), RecordingCardStrings.Unavailable);
            AddOr(page, services.Streaming != null, () => new StreamingCard(services.Streaming), StreamingCardStrings.Unavailable);
        }

        private static void FillApp(VisualElement page, ScreenServices services, VisualElement appSettings)
        {
            if (appSettings != null)
            {
                page.Add(appSettings);
            }

            if (services.Credits != null)
            {
                foreach (CreditsCard credits in CreditsCard.Build(services.Credits))
                {
                    page.Add(credits);
                }
            }
        }

        /// <summary>The tabs; the value is the open page.</summary>
        public TabBar Tabs { get; }

        /// <summary>The avatar page's tabs; the value is the open one.</summary>
        public TabBar AvatarTabs { get; }

        /// <summary>The page under the screen's tab <paramref name="page"/>.</summary>
        public VisualElement PageAt(int page)
        {
            return _pages[page];
        }

        /// <summary>How many tabs the avatar page has.</summary>
        public static int AvatarTabCount => s_avatarTabIds.Length;

        /// <summary>The page under the avatar page's tab <paramref name="tab"/>.</summary>
        public VisualElement AvatarTabAt(int tab)
        {
            return _avatarTabs[tab];
        }

        /// <summary>The page with this id, or the first for an id not known (one saved by another version). Pure.</summary>
        public static int PageOf(string pageId)
        {
            string id = pageId == MotionsId ? s_avatarTabIds[MascotTab] : pageId;
            return Array.IndexOf(s_avatarTabIds, id) >= 0 ? AvatarPage : Math.Max(0, Array.IndexOf(s_pageIds, id));
        }

        /// <summary>The avatar page's tab with this id, or its first. Pure.</summary>
        public static int AvatarTabOf(string pageId)
        {
            return Math.Max(0, Array.IndexOf(s_avatarTabIds, pageId == MotionsId ? s_avatarTabIds[MascotTab] : pageId));
        }

        /// <summary>The id saved for a page, and on the avatar page for its tab. Pure.</summary>
        public static string IdOf(int page, int avatarTab)
        {
            return page == AvatarPage ? s_avatarTabIds[Math.Max(0, Math.Min(avatarTab, s_avatarTabIds.Length - 1))] : s_pageIds[page];
        }

        /// <summary>Opens the page, and on the avatar page the tab, with this id, as a click on its tab does.</summary>
        public void Open(string pageId)
        {
            Tabs.value = PageOf(pageId);
            AvatarTabs.value = AvatarTabOf(pageId);
        }

        // Pages stay built and only hide, as screens do (UI foundation detailed design 7.7): a Card keeps
        // its state, and what it follows, while another page is open.
        private void ShowPage(int page)
        {
            if (page != StreamScreenPage)
            {
                EndStreamScreenEditing();
            }

            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].style.display = i == page ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        void IScreen.OnShown()
        {
        }

        void IScreen.OnHidden()
        {
            EndStreamScreenEditing();
        }

        // The live screen edits the same placements, so what was edited here is not undone after leaving the page
        // (UI foundation detailed design 9.3).
        private void EndStreamScreenEditing()
        {
            _pages[StreamScreenPage].Q<StreamScreenEditor>()?.Placement.Canvas.EndEditing();
        }

        private void ShowAvatarTab(int tab)
        {
            for (int i = 0; i < _avatarTabs.Length; i++)
            {
                _avatarTabs[i].style.display = i == tab ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>The Card title of a source. Pure.</summary>
        public static string TitleKey(IVideoCaptureSource source)
        {
            return source.Kind == CaptureSourceKind.SubScreenCapture ? CaptureStrings.SubScreenTitle : CaptureStrings.GameTitle;
        }

        /// <summary>The device choice that means "none chosen": a capture board must be chosen, a monitor may be automatic. Pure.</summary>
        public static string EmptyChoiceKey(IVideoCaptureSource source)
        {
            return source.Kind == CaptureSourceKind.SubScreenCapture ? CaptureStrings.AutomaticMonitor : CaptureStrings.ChooseCamera;
        }
    }
}
