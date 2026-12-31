using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Screens;
using VirtualVessel.UI.Binding;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.UI.VoiceLab
{
    /// <summary>What the steps decide, carried from one to the next.</summary>
    public sealed class VoiceLabDraft
    {
        public VoiceLabCandidate Candidate { get; set; }

        /// <summary>The candidate's number as its tile showed it.</summary>
        public int CandidateNumber { get; set; }

        public VoiceLabTimbre Timbre { get; set; }

        /// <summary>How long STEP 3 trains; short unless chosen in its details.</summary>
        public VoiceLabTrainingLength TrainingLength { get; set; }

        /// <summary>The completed build to register; null until STEP 3 completes.</summary>
        public string RunId { get; set; }

        /// <summary>A registered voice's folder that STEP 4 tries in place of the build's; null for the build's own.</summary>
        public string TryFolder { get; set; }

        /// <summary>The voice made to try and register: a run, and a registered voice's folder when one is tried.</summary>
        public void UseRun(string runId, string tryFolder)
        {
            RunId = runId;
            TryFolder = tryFolder;
        }

        /// <summary>No voice made yet for these choices.</summary>
        public void ForgetRun()
        {
            UseRun(null, null);
        }
    }

    /// <summary>How a step moves the flow on, or back.</summary>
    public interface IVoiceLabFlow
    {
        void GoTo(int step);

        /// <summary>A choice changed: steps after <paramref name="lastValid"/> no longer hold and close again.</summary>
        void Rewind(int lastValid);

        /// <summary>While a voice is being made, the other steps cannot be opened.</summary>
        void Lock(bool locked);

        /// <summary>Back to STEP 1 with the later steps closed, to make another voice.</summary>
        void StartOver();

        /// <summary>STEP 1 or STEP 2 changed, so the unfinished work is kept again (Voice Lab detailed design 6.6).</summary>
        void WorkChanged();

        /// <summary>Opens Made voices, as after registering a voice.</summary>
        void OpenMadeVoices();
    }

    /// <summary>
    /// The Voice Lab screen (id "lab"; system design 14.13 to 14.18): making a voice in numbered steps. Pick
    /// a base, shape its timbre, make it, try it, and register it. Finished steps can be revisited. A second
    /// tab lists what was made (screen spec 8).
    /// </summary>
    public sealed partial class VoiceLabScreen : VisualElement, IScreen, IVoiceLabFlow
    {
        /// <summary>Its id in the navigation.</summary>
        public const string Id = "lab";

        public const string UssClass = "vv-lab";
        public const string DevelopmentClass = UssClass + "__development";
        public const string PanelClass = UssClass + "__panel";
        public const string LeadClass = UssClass + "__lead";
        public const string ActionsClass = UssClass + "__actions";
        public const string NoteClass = UssClass + "__note";

        /// <summary>A heading inside a Card, such as STEP 4's pitch.</summary>
        public const string SubheadClass = UssClass + "__subhead";

        /// <summary>Room above a part that follows a control, such as a result under a toggle.</summary>
        public const string SpacedClass = UssClass + "__spaced";

        /// <summary>Room below a part of a Card that stacks with others, as the panel gives its own parts.</summary>
        public const string GapClass = UssClass + "__gap";

        /// <summary>Everything but the lock card, hidden as one while live; its parts keep the screen's gaps.</summary>
        public const string ContentClass = UssClass + "__content";

        public const int BaseStep = 0;
        public const int TimbreStep = 1;
        public const int BuildStep = 2;
        public const int TryStep = 3;
        public const int RegisterStep = 4;

        public const int MakeTab = 0;
        public const int MadeTab = 1;

        /// <summary>Voice Lab's terms to read again (the user's decision, 2026-11-15); only with the setup, which has them.</summary>
        public const int TermsTab = 2;

        private readonly VisualElement[] _panels = new VisualElement[5];
        private readonly IVoiceLab _lab;
        private readonly VisualElement _make;
        private readonly VisualElement _steps = new VisualElement();
        private bool _libraryCanMake;
        private readonly ScreenServices _services;
        private readonly VoiceLabPlayer _player;
        private VoiceLabBaseStep _base;
        private VoiceLabDraft _draft;
        private VoiceLabTimbreStep _timbre;
        private VoiceLabRegisterStep _register;
        private VoiceLabTryStep _try;
        private readonly IStreamingService _streaming;
        private readonly IRecordingService _recording;
        private readonly VisualElement _content;

        /// <param name="services">
        /// VoiceLab, and its setup that prepares it on this PC (without it, Voice Lab not set up shows that voices cannot
        /// be made), the Made voices library, the audio
        /// preview for play buttons, streaming and recording (Voice Lab is not used while either runs), and for STEP 4
        /// the voice conversion, its trial, the file dialog, and the audio sources. Any may be null.
        /// </param>
        public VoiceLabScreen(ScreenServices services)
        {
            _services = services ?? new ScreenServices();
            _lab = _services.VoiceLab;
            _streaming = _services.Streaming;
            _recording = _services.Recording;
            _player = new VoiceLabPlayer(_services.AudioPreview, this);
            bool hasLibrary = _services.VoiceLabLibrary != null;
            AddToClassList(UssClass);

            // Always there, so that nobody takes it for finished (the user's request, 2026-12-31).
            Development = new VisualElement();
            Development.AddToClassList(DevelopmentClass);
            Development.Add(Ui.Chip(StatusKind.Warning, VoiceLabStrings.InDevelopment));
            Development.Add(Ui.Text(VoiceLabStrings.InDevelopmentBody, NoteClass, "vv-text-body"));
            Add(Development);

            // In place of everything while a stream or a recording runs; a build in progress was stopped or kept when
            // it started (BuildGuardedStart).
            LiveLock = Ui.Card(VoiceLabStrings.LiveLockTitle);
            LiveLock.Add(Ui.Text(VoiceLabStrings.LiveLockBody, NoteClass, "vv-text-body"));
            Add(LiveLock);
            _content = new VisualElement();
            _content.AddToClassList(ContentClass);
            Add(_content);
            ShowLock();
            PanelLifetime.WhileAttached(this, _ => WatchLive());

            if (hasLibrary)
            {
                Tabs = _services.VoiceLabSetup != null
                    ? Ui.Tabs(VoiceLabStrings.TabMake, VoiceLabStrings.TabMade, VoiceLabStrings.TabTerms)
                    : Ui.Tabs(VoiceLabStrings.TabMake, VoiceLabStrings.TabMade);
                Tabs.RegisterValueChangedCallback(e => ShowTab(e.newValue));
                _content.Add(Tabs);
            }

            _make = new VisualElement();
            _content.Add(_make);
            if (hasLibrary)
            {
                _content.Add(BuildLibrary(CanMake));
            }

            if (hasLibrary && _services.VoiceLabSetup != null)
            {
                Terms = new VoiceLabTermsView(_services.VoiceLabSetup);
                Terms.style.display = DisplayStyle.None;
                _content.Add(Terms);
            }

            // The setup stays above the steps once ready, for an update and the build's progress.
            if (_services.VoiceLabSetup != null)
            {
                Setup = new VoiceLabSetupView(_services.VoiceLabSetup, _services.FileDialog, OnSetUp);
                _make.Add(Setup);
            }

            if (IsReady)
            {
                BuildMake();
            }
            else
            {
                // Without the setup parts, or when they have nothing to show (set up, but the environment cannot be
                // used), this says so: the tab stayed empty (2026-11-15).
                NotSetUp = Ui.Card(VoiceLabStrings.NotSetUpTitle);
                NotSetUp.Add(Ui.Text(VoiceLabStrings.NotSetUpBody, NoteClass, "vv-text-body"));
                _make.Add(NotSetUp);
                ShowNotSetUp();
            }

            FollowCanMake();
        }

        /// <summary>Says that Voice Lab is still being developed.</summary>
        public VisualElement Development { get; }

        /// <summary>Preparing Voice Lab on this PC; null without setup.</summary>
        public VoiceLabSetupView Setup { get; }

        /// <summary>Says voices cannot be made here; null once Voice Lab is ready.</summary>
        public Card NotSetUp { get; }

        private void ShowNotSetUp()
        {
            if (NotSetUp != null)
            {
                bool nothingElse = !IsMakeBuilt && (Setup == null || Setup.Page == VoiceLabSetupPage.None);
                NotSetUp.style.display = nothingElse ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private bool IsMakeBuilt => Steps != null;

        private bool IsReady => _lab?.Availability == VoiceLabAvailability.Ready;

        /// <summary>
        /// Whether voices can be made now: an environment, and the terms of its version agreed to (Voice Lab detailed
        /// design 8.2). The steps and the library's Make again and Try follow it.
        /// </summary>
        public bool CanMake => CanMakeWith(IsReady, _services.VoiceLabSetup?.TermsAgreed ?? true);

        /// <summary>Whether voices can be made, from an environment being ready and the terms agreed to. Pure.</summary>
        public static bool CanMakeWith(bool ready, bool termsAgreed)
        {
            return ready && termsAgreed;
        }

        // What was made can be listed without a training environment; making it again cannot.
        private VoiceLabLibraryView BuildLibrary(bool canMake)
        {
            IVoiceLab lab = _lab;
            _libraryCanMake = canMake;
            Library = new VoiceLabLibraryView(_services.VoiceLabLibrary, _player, canMake ? Remake : (Action<string>)null, canMake ? TryVoice : (Action<string, string>)null, () => canMake && lab.BuildProgress.State != VoiceLabBuildState.None, _services.Voice);
            Library.style.display = DisplayStyle.None;
            if (lab != null)
            {
                EnvironmentRow = new VoiceLabEnvironmentRow(lab);
                Library.StorageCard.Add(EnvironmentRow);
            }

            return Library;
        }

        // A first build completed, or the terms were agreed to again: the steps are built if they were not, and the
        // steps and the library follow whether voices can be made now.
        private void OnSetUp()
        {
            if (!IsMakeBuilt && IsReady)
            {
                BuildMake();
            }

            ShowTab(MakeTab);
        }

        // The steps hide while voices cannot be made, such as after the environment is deleted in the Made voices tab
        // or before changed terms are agreed to; the library is made again when that changes, as its buttons are made
        // with its rows.
        private void FollowCanMake()
        {
            bool canMake = CanMake;
            _steps.style.display = canMake ? DisplayStyle.Flex : DisplayStyle.None;
            if (Library != null && canMake != _libraryCanMake)
            {
                int at = _content.IndexOf(Library);
                VoiceLabLibraryView old = Library;
                bool shown = old.style.display == DisplayStyle.Flex;
                _content.Insert(at, BuildLibrary(canMake));
                Library.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                old.RemoveFromHierarchy();
            }
        }

        private void BuildMake()
        {
            IVoiceLab lab = _lab;
            _draft = new VoiceLabDraft();
            VoiceLabDraft draft = _draft;

            Steps = new StepIndicator();
            Steps.SetSteps(VoiceLabStrings.StepBase, VoiceLabStrings.StepTimbre, VoiceLabStrings.StepBuild, VoiceLabStrings.StepTry, VoiceLabStrings.StepRegister);
            Steps.StepChosen += GoTo;
            _make.Add(_steps);
            _steps.Add(Steps);

            _timbre = new VoiceLabTimbreStep(lab, _player, draft, this);
            _register = new VoiceLabRegisterStep(lab, draft, this, _services.Voice);
            _base = new VoiceLabBaseStep(lab, _player, draft, this);
            _panels[BaseStep] = _base;
            _panels[TimbreStep] = _timbre;
            _panels[BuildStep] = new VoiceLabBuildStep(lab, draft, this);
            _try = new VoiceLabTryStep(_services, lab, draft, _player, this);
            _panels[TryStep] = _try;
            _panels[RegisterStep] = _register;
            foreach (VisualElement panel in _panels)
            {
                panel.AddToClassList(PanelClass);
                _steps.Add(panel);
            }

            GoTo(BaseStep);
            BuildResume();
        }

        /// <summary>The steps of making a voice; null until Voice Lab is ready.</summary>
        public StepIndicator Steps { get; private set; }

        /// <summary>Shown instead of Voice Lab while a stream or a recording runs.</summary>
        public Card LiveLock { get; }

        private bool IsLive => VoiceLabView.IsLive(_streaming?.State.Value ?? StreamingState.Idle, _recording?.State.Value ?? RecordingState.Idle);

        private IDisposable WatchLive()
        {
            var subscriptions = new List<IDisposable>();
            if (_streaming != null)
            {
                subscriptions.Add(_streaming.State.Subscribe(_ => ShowLock()));
            }

            if (_recording != null)
            {
                subscriptions.Add(_recording.State.Subscribe(_ => ShowLock()));
            }

            ShowLock();
            return new DisposeAction(() => subscriptions.ForEach(s => s.Dispose()));
        }

        private void ShowLock()
        {
            bool live = IsLive;
            if (live)
            {
                _player.Stop();
                _try?.Leave();
                _try?.StopConverting();
            }

            LiveLock.style.display = live ? DisplayStyle.Flex : DisplayStyle.None;
            _content.style.display = live ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Make a voice, Made voices, and the terms with the setup; null without a library.</summary>
        public TabBar Tabs { get; }

        /// <summary>The Terms tab; null without the setup or the library.</summary>
        public VoiceLabTermsView Terms { get; }

        public VoiceLabLibraryView Library { get; private set; }

        /// <summary>The training environment's row in the stored data; null without Voice Lab.</summary>
        public VoiceLabEnvironmentRow EnvironmentRow { get; private set; }

        public void ShowTab(int tab)
        {
            _player.Stop();
            Tabs?.SetValueWithoutNotify(tab);
            _make.style.display = tab == MakeTab ? DisplayStyle.Flex : DisplayStyle.None;
            if (tab == MakeTab)
            {
                // The samples may have been deleted in the Made voices tab, and the environment too.
                _base?.RequestView.RefreshSamples();
                Setup?.Refresh();
                ShowNotSetUp();
                ShowResume(reload: true);
            }

            FollowCanMake();

            if (Terms != null)
            {
                Terms.style.display = tab == TermsTab ? DisplayStyle.Flex : DisplayStyle.None;
                if (tab == TermsTab)
                {
                    Terms.Refresh();
                }
            }

            if (Library != null)
            {
                Library.style.display = tab == MadeTab ? DisplayStyle.Flex : DisplayStyle.None;
                if (tab == MadeTab)
                {
                    Library.Refresh();
                    EnvironmentRow?.Show();
                }
            }
        }

        /// <summary>
        /// Puts a run's words, base, and timbre back and opens STEP 2; without the base's audio, STEP 1 with the
        /// words (Voice Lab detailed design 8.6).
        /// </summary>
        public void Remake(string runId)
        {
            CrudResult<VoiceLabRemake> read = _lab.Remake(runId);
            if (!read.Ok)
            {
                Library?.ShowFailure("Making run " + runId + " again", read.Error, read.Detail);
                return;
            }

            VoiceLabRemake remake = read.Value;
            PutBackRun(remake);
            _draft.ForgetRun();
            ShowTab(MakeTab);
            if (remake.Candidate == null)
            {
                GoTo(BaseStep, reset: true);
                return;
            }

            GoTo(TimbreStep, reset: true);
            _timbre.Restore(remake.Timbre);
        }

        // A run's words, line, seed, and base come back to STEP 1. Its timbre is put back by the caller, which knows when.
        private void PutBackRun(VoiceLabRemake remake)
        {
            _base.PutBack(remake.Asked, remake.Seed, baseGone: remake.Candidate == null);
            _draft.Candidate = remake.Candidate;
            _draft.CandidateNumber = 0;
        }

        /// <summary>
        /// Opens STEP 4 with a voice already made (the user's review, 2026-11-08): a completed run's, or a registered
        /// voice's by its folder. The run's words, base, and timbre come back as for making it again, so STEP 2 and
        /// STEP 5 work from there; a registered voice whose run is gone is still tried by its folder.
        /// </summary>
        /// <param name="runId">The run it was made from; may be gone for a registered voice.</param>
        /// <param name="voiceFolder">A registered voice's folder, or null to try the run's own voice.</param>
        public void TryVoice(string runId, string voiceFolder)
        {
            CrudResult<VoiceLabRemake> read = runId == null ? CrudResult<VoiceLabRemake>.Fail(CrudError.NotFound, "No run.") : _lab.Remake(runId);
            if (!read.Ok && voiceFolder == null)
            {
                Library?.ShowFailure("Trying run " + runId, read.Error, read.Detail);
                return;
            }

            if (read.Ok)
            {
                PutBackRun(read.Value);
                if (read.Value.Candidate != null)
                {
                    // Before the run is set: putting the timbre back counts as moving it, which lets go of the run as
                    // no longer made from it, and STEP 5 then asked for the voice to be made again (2026-11-15).
                    _timbre.Restore(read.Value.Timbre);
                }
            }

            _draft.UseRun(read.Ok ? runId : null, voiceFolder);
            ShowTab(MakeTab);
            GoTo(TryStep, reset: true);
        }

        public int Current => Steps?.Current ?? -1;

        /// <summary>The step's panel, for tests.</summary>
        public VisualElement Panel(int step)
        {
            return _panels[step];
        }

        public void GoTo(int step)
        {
            GoTo(step, reset: false);
        }

        public void Rewind(int lastValid)
        {
            if (lastValid < BuildStep)
            {
                _draft.ForgetRun();
            }

            Steps.Show(Steps.Current, Math.Min(Steps.Reached, Math.Max(lastValid, Steps.Current)));
        }

        public void OpenMadeVoices()
        {
            ShowTab(MadeTab);
        }

        public void Lock(bool locked)
        {
            Steps.SetEnabled(!locked);
        }

        /// <summary>Keeps the mood and the candidates, so a similar voice is quick to make.</summary>
        public void StartOver()
        {
            _draft.ForgetRun();
            GoTo(BaseStep, reset: true);
        }

        void IScreen.OnShown()
        {
            if (Library != null && Library.style.display == DisplayStyle.Flex)
            {
                Library.Refresh();
            }

            ShowResume(reload: true);
            if (Current == TryStep)
            {
                _try?.Enter();
            }
        }

        void IScreen.OnHidden()
        {
            KeepWorkNow();

            // STEP 4 is not seen now: a conversion goes on, but what it makes is not played over another screen.
            if (Current == TryStep)
            {
                _try?.Leave();
            }

            // Samples are for this screen; one must not go on playing over another screen.
            _player?.Stop();
        }

        /// <summary>A lead paragraph at the top of a step.</summary>
        internal static Label Lead(string key)
        {
            return Ui.Text(key, LeadClass, "vv-text-body");
        }

        /// <summary>
        /// A note whose text the caller sets itself, such as a file's name; a keyed label would put its key's text back
        /// on a language change.
        /// </summary>
        internal static Label PlainNote()
        {
            Label label = QuietText.Of(new Label());
            label.AddToClassList(NoteClass);
            label.AddToClassList("vv-text-body");
            return label;
        }

        /// <summary>
        /// Handles a CRUD failure as its caller (system design 6.31): the chip tells the user by the kind of
        /// failure, and the log keeps the detail for developers.
        /// </summary>
        internal static void ShowFailure(VisualElement owner, StatusChip chip, string what, CrudError error, string detail)
        {
            chip.Status = StatusKind.Error;
            chip.TextKey = VoiceLabView.CrudFailureKey(error);
            chip.style.display = DisplayStyle.Flex;
            LogFailure(owner, what, error, detail);
        }

        /// <summary>Keeps a CRUD failure that the user is not told about in the developer log (system design 6.31).</summary>
        internal static void LogFailure(VisualElement owner, string what, CrudError error, string detail)
        {
            UiServices.Find(owner)?.Log?.Warning($"{what} failed ({error}): {detail}");
        }

        internal static VisualElement Actions(params VisualElement[] buttons)
        {
            var row = new VisualElement();
            row.AddToClassList(ActionsClass);
            foreach (VisualElement button in buttons)
            {
                row.Add(button);
            }

            return row;
        }

        private void GoTo(int step, bool reset)
        {
            _player.Stop();
            int reached = reset ? step : Math.Max(Steps.Reached, step);
            if (step == TimbreStep)
            {
                _timbre.Refresh();
            }
            else if (step == RegisterStep)
            {
                _register.Refresh();
            }

            Steps.Show(step, reached);
            for (int i = 0; i < _panels.Length; i++)
            {
                _panels[i].style.display = i == step ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (step == TryStep)
            {
                _try.Enter();
            }
            else
            {
                _try.Leave();
            }

            // The step that is open is part of the work kept.
            WorkChanged();
        }

        /// <summary>STEP 4's panel; null when Voice Lab is not set up.</summary>
        public VoiceLabTryStep Try => _try;
    }
}
