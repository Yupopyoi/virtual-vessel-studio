using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>What the transitions need from the application.</summary>
    public sealed class StageTransitionInputs
    {
        /// <param name="folder">The Data Root's folder for the registered transitions.</param>
        /// <param name="sounds">Plays the videos' sounds; null leaves them silent.</param>
        public StageTransitionInputs(ISystemClock clock, string folder, ITransitionSounds sounds)
        {
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Folder = folder ?? throw new ArgumentNullException(nameof(folder));
            Sounds = sounds;
        }

        /// <summary>For when a transition was registered.</summary>
        public ISystemClock Clock { get; }

        public string Folder { get; }

        public ITransitionSounds Sounds { get; }
    }

    /// <summary>The choices the transitions share with the stage's settings (stage-settings.json).</summary>
    internal interface ITransitionChoices
    {
        /// <summary>The project's usual one as saved; null until chosen.</summary>
        string Usual { get; set; }

        /// <summary>The scenes' own ones; null for the usual one.</summary>
        IEnumerable<string> OfScenes { get; }
    }

    /// <summary>
    /// The transitions between scenes (Stage detailed design 7.8). What the project uses is kept loaded, so that pressing a
    /// scene never waits; one that is not ready is left out and the scene comes at once. Main thread only.
    /// </summary>
    internal sealed class StageTransitions : IStageTransitions, IDisposable
    {
        private readonly StageTransitionInputs _inputs;
        private readonly ITransitionChoices _choices;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly TransitionLibrary _library;
        private readonly TransitionScreen _screen;
        private readonly TransitionPlayer _player;
        private readonly StreamSnapshot _snapshot;
        private readonly ObservableValue<string> _usual;
        private readonly Dictionary<string, Loaded> _loaded = new Dictionary<string, Loaded>();
        private readonly List<VideoSoundReader> _readers = new List<VideoSoundReader>();
        private readonly IDisposable _following;
        private string _tried;
        private bool _tryPending;
        private long _lastTick;
        private bool _disposed;

        public StageTransitions(StageTransitionInputs inputs, ITransitionChoices choices, IStreamOutput output, IMonotonicClock clock, Mesh mesh, Shader shader, ILog log)
        {
            _inputs = inputs ?? throw new ArgumentNullException(nameof(inputs));
            _choices = choices ?? throw new ArgumentNullException(nameof(choices));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _library = new TransitionLibrary(inputs.Folder, inputs.Clock, clock, log);
            _screen = new TransitionScreen(output.Screens, mesh, shader, () => output.Size.Aspect);
            _player = new TransitionPlayer(_screen);
            _snapshot = new StreamSnapshot(output.Video);
            _usual = new ObservableValue<string>(TransitionRules.UsualOf(choices.Usual, Ids));
            _lastTick = clock.GetTimestamp();
            _following = _library.Items.Subscribe(_ => Refresh());
            Refresh();
        }

        public IReadOnlyObservable<IReadOnlyList<SavedTransition>> Items => _library.Items;

        public IReadOnlyObservable<string> Usual => _usual;

        /// <summary>Whether one is over the stream now.</summary>
        public bool Shown => _screen.Shown;

        private IReadOnlyCollection<string> Ids => _library.Items.Value.Select(item => item.Id).ToArray();

        public CrudResult SetUsual(string choice)
        {
            if (!TransitionRules.IsChoice(choice, Ids))
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no transition {choice}.");
            }

            _choices.Usual = choice;
            Refresh();
            return CrudResult.Success;
        }

        /// <summary>Plays a scene's transition, with <paramref name="swap"/> run behind it, or at once when it cannot be shown.</summary>
        /// <param name="own">The scene's own choice; null for the usual one.</param>
        public void Begin(string own, Action swap)
        {
            if (_player.Covering)
            {
                _player.Replace(swap);
                return;
            }

            // One that has changed the scene and is still going gives way to the fade, which starts from how it looks now;
            // starting a video over would uncover the stream in one frame.
            string choice = TransitionRules.ChoiceOf(own, _usual.Value, Ids);
            TransitionShow? show = ShowOf(choice == TransitionRules.None || !_player.Running ? choice : TransitionRules.Fade);
            if (show.HasValue)
            {
                _player.Begin(show.Value, swap);
                return;
            }

            _player.Finish();
            if (choice != TransitionRules.None)
            {
                _log?.Warning($"The transition {choice} is not ready; the scene comes at once.");
            }

            swap();
        }

        /// <summary>Ends what plays at once, with its scene there.</summary>
        public void Finish()
        {
            _player.Finish();
        }

        public CrudResult Try(string choice)
        {
            if (!TransitionRules.IsChoice(choice, Ids))
            {
                return CrudResult.Fail(CrudError.NotFound, $"There is no transition {choice}.");
            }

            // One the project does not use is not loaded yet, so it plays once it is.
            _tried = choice;
            _tryPending = true;
            Refresh();
            PlayTried();
            return CrudResult.Success;
        }

        public CrudResult Update(SavedTransition item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            return _library.Update(TransitionRules.Normalized(item)) ? CrudResult.Success : CrudResult.Fail(CrudError.NotFound, $"There is no transition {item.Id}.");
        }

        public Task<CrudResult> DeleteAsync(string id)
        {
            return _library.DeleteAsync(id);
        }

        public async Task<TransitionRegistration> RegisterAsync(string path)
        {
            TransitionKind kind = TransitionRules.KindOf(path);
            if (kind == TransitionKind.None)
            {
                return new TransitionRegistration(TransitionProblem.Unreadable, "The file is neither a picture nor a video.");
            }

            CrudResult<long> length = PictureFiles.LengthOf(path);
            if (!length.Ok)
            {
                return new TransitionRegistration(TransitionProblem.Unreadable, length.Detail);
            }

            if (length.Value > TransitionRules.MaxBytes(kind))
            {
                return new TransitionRegistration(TransitionProblem.TooLarge, $"{length.Value} bytes.");
            }

            string id = TransitionRules.NewId(Guid.NewGuid());
            string file = "file" + Path.GetExtension(path).ToLowerInvariant();
            string copy = Path.Combine(_library.FolderOf(id), file);
            CrudResult copied = await PictureFiles.CopyAsync(path, copy);
            TransitionRegistration registration = !copied.Ok
                ? new TransitionRegistration(TransitionProblem.StorageFailed, copied.Detail)
                : kind == TransitionKind.Picture ? await ReadPictureAsync(id, file, copy) : await ReadVideoAsync(id, file, copy);
            if (registration.Item == null || _disposed)
            {
                await _library.DeleteFolderAsync(id);
                return registration;
            }

            SavedTransition item = registration.Item.With(name: StreamPartRules.Cut(Path.GetFileNameWithoutExtension(path).Trim(), TransitionRules.MaxNameLength));
            _library.Add(item);
            _log?.Information($"Registered the {kind} transition {id}, {item.Seconds:0.##} s{(registration.SoundLost ? ", without its sound" : string.Empty)}.");
            return new TransitionRegistration(item, registration.SoundLost);
        }

        /// <summary>Every frame, before the stage puts the avatar and this at their depths.</summary>
        public void Tick()
        {
            long now = _clock.GetTimestamp();
            double seconds = _clock.GetElapsed(_lastTick, now).TotalSeconds;
            _lastTick = now;
            _library.Tick();
            for (int i = _readers.Count - 1; i >= 0; i--)
            {
                _readers[i].Tick(seconds);
            }

            bool running = _player.Running;
            _player.Tick(seconds);
            if (_tryPending)
            {
                PlayTried();
            }
            else if (running && !_player.Running && _tried != null)
            {
                _tried = null;
                Refresh();
            }
        }

        /// <summary>Puts it in front of <paramref name="order"/>, the frontmost of everything else; returns its own order.</summary>
        public int PlaceBefore(int order)
        {
            _screen.Order = order + 1;
            return _screen.Order;
        }

        /// <summary>Takes the choices again, which the settings of another scene may have changed.</summary>
        public void Refresh()
        {
            if (_disposed)
            {
                return;
            }

            IReadOnlyCollection<string> ids = Ids;
            _usual.Value = TransitionRules.UsualOf(_choices.Usual, ids);
            var used = new HashSet<string>(_choices.OfScenes.Append(_usual.Value).Append(_tried).Where(choice => choice != null && ids.Contains(choice)));
            foreach (string gone in _loaded.Keys.Where(id => !used.Contains(id)).ToArray())
            {
                Unload(gone);
            }

            foreach (string id in used.Where(id => !_loaded.ContainsKey(id)))
            {
                Load(_library.Find(id));
            }
        }

        public Task FlushAsync()
        {
            return _library.FlushAsync();
        }

        public void Dispose()
        {
            _disposed = true;
            _following.Dispose();
            _player.Finish();
            foreach (VideoSoundReader reader in _readers.ToArray())
            {
                reader.Dispose();
            }

            _readers.Clear();
            foreach (string id in _loaded.Keys.ToArray())
            {
                Unload(id);
            }

            _screen.Dispose();
        }

        private void PlayTried()
        {
            if (_tried == null || !TransitionRules.IsChoice(_tried, Ids))
            {
                // Deleted meanwhile.
                _tried = null;
                _tryPending = false;
                return;
            }

            if (_player.Running || (_loaded.TryGetValue(_tried, out Loaded loaded) && loaded.Waiting))
            {
                return;
            }

            _tryPending = false;
            if (ShowOf(_tried) is TransitionShow show)
            {
                _player.Begin(show, null);
            }
            else
            {
                _tried = null;
            }
        }

        // Null when it cannot be shown now.
        private TransitionShow? ShowOf(string choice)
        {
            if (choice == TransitionRules.Fade)
            {
                return _snapshot.Ready ? new TransitionShow(TransitionKind.Fade, _snapshot, TransitionRules.FadeSeconds, 0) : (TransitionShow?)null;
            }

            SavedTransition item = _library.Find(choice);
            return item != null && _loaded.TryGetValue(choice, out Loaded loaded) && loaded.Media != null
                ? new TransitionShow(item.Kind, loaded.Media, item.Seconds, item.SwapAt)
                : (TransitionShow?)null;
        }

        private void Load(SavedTransition item)
        {
            var loaded = new Loaded();
            _loaded.Add(item.Id, loaded);
            string file = _library.FileOf(item);
            if (item.Kind == TransitionKind.Picture)
            {
                _ = LoadPictureAsync(item.Id, file, loaded);
                return;
            }

            if (item.HasSound)
            {
                loaded.Sound = _library.SoundOf(item);
                _inputs.Sounds?.Load(loaded.Sound);
            }

            loaded.Host = new GameObject("TransitionVideo");
            loaded.Video = new TransitionVideo(loaded.Host, file, () => PlaySound(item.Id, loaded), message =>
            {
                loaded.Failed = true;
                _log?.Warning($"The transition {item.Id} cannot be played: {message}");
            });
        }

        private async Task LoadPictureAsync(string id, string file, Loaded loaded)
        {
            Texture2D picture = await PictureFiles.ReadAsync(file, "Transition");
            if (picture == null)
            {
                loaded.Failed = true;
                _log?.Warning($"The picture of the transition {id} cannot be read.");
                return;
            }

            loaded.Picture = new TransitionPicture(picture);
            if (loaded.Gone)
            {
                loaded.Picture.Dispose();
            }
        }

        // The volume as it is now, not as it was when the video was loaded.
        private void PlaySound(string id, Loaded loaded)
        {
            if (loaded.Sound != null && _library.Find(id) is SavedTransition item)
            {
                _inputs.Sounds?.Play(loaded.Sound, item.GainDb);
            }
        }

        private void Unload(string id)
        {
            Loaded loaded = _loaded[id];
            _loaded.Remove(id);
            loaded.Gone = true;
            if (_player.Plays(loaded.Picture) || _player.Plays(loaded.Video))
            {
                _player.Finish();
            }

            if (loaded.Sound != null)
            {
                _inputs.Sounds?.Unload(loaded.Sound);
            }

            loaded.Picture?.Dispose();
            loaded.Video?.Dispose();
            StageObjects.Destroy(loaded.Host);
        }

        private async Task<TransitionRegistration> ReadPictureAsync(string id, string file, string copy)
        {
            Texture2D picture = await PictureFiles.ReadAsync(copy, "Transition");
            if (picture == null)
            {
                return new TransitionRegistration(TransitionProblem.Unreadable, "The file is not a picture.");
            }

            StageObjects.Destroy(picture);
            return new TransitionRegistration(new SavedTransition(id, TransitionKind.Picture, null, file, TransitionRules.DefaultPictureSeconds, TransitionRules.DefaultPictureSeconds / 2, 0f, false, _library.Now), false);
        }

        private async Task<TransitionRegistration> ReadVideoAsync(string id, string file, string copy)
        {
            var reader = new VideoSoundReader(copy);
            _readers.Add(reader);
            VideoFacts facts;
            try
            {
                facts = await reader.Task;
            }
            catch (TaskCanceledException)
            {
                return new TransitionRegistration(TransitionProblem.StorageFailed, "The application is closing.");
            }

            _readers.Remove(reader);
            reader.Dispose();
            if (facts.Problem != TransitionProblem.None)
            {
                return new TransitionRegistration(facts.Problem, facts.Detail);
            }

            bool hasSound = facts.Samples != null;
            if (hasSound)
            {
                string sound = Path.Combine(_library.FolderOf(id), TransitionSound.FileName);
                CrudResult written = await Task.Run(() => CrudResult.Run(
                    () => File.WriteAllBytes(sound, TransitionSound.ToWave(TransitionSound.Faded(facts.Samples, facts.Count, facts.Channels, facts.Rate, facts.Seconds), facts.Channels, facts.Rate)),
                    "Writing a transition's sound"));
                if (!written.Ok)
                {
                    return new TransitionRegistration(TransitionProblem.StorageFailed, written.Detail);
                }
            }

            return new TransitionRegistration(new SavedTransition(id, TransitionKind.Video, null, file, facts.Seconds, facts.Seconds / 2, 0f, hasSound, _library.Now), facts.SoundLost);
        }

        /// <summary>A registration held ready.</summary>
        private sealed class Loaded
        {
            public GameObject Host { get; set; }

            public TransitionVideo Video { get; set; }

            public TransitionPicture Picture { get; set; }

            public string Sound { get; set; }

            public bool Failed { get; set; }

            /// <summary>No longer used; a picture still being read is let go when it comes.</summary>
            public bool Gone { get; set; }

            /// <summary>What to show; null while it is not ready.</summary>
            public ITransitionMedia Media => Failed ? null : Picture ?? (Video != null && Video.Ready ? Video : (ITransitionMedia)null);

            public bool Waiting => !Failed && Media == null;
        }
    }
}
