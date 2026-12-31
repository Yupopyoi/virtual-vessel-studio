using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.Threading;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;

namespace VirtualVessel.UI.Shortcuts
{
    /// <summary>
    /// The scenes' shortcuts (Stage detailed design 7.7): listens to the keys the scenes have and goes to the one whose keys
    /// are pressed, with the app behind a game too. Main thread, except for the press itself.
    /// </summary>
    public sealed class SceneShortcuts : IApplicationService
    {
        public const string ServiceName = "SceneShortcuts";

        private readonly Func<IStageScenes> _scenesOf;
        private readonly IGlobalShortcuts _shortcuts;
        private readonly IMainThreadDispatcher _dispatcher;
        private readonly ILog _log;
        private IStageScenes _scenes;
        private IDisposable _following;

        // Swapped whole, read on the listening thread.
        private volatile IReadOnlyDictionary<KeyChord, string> _bindings = new Dictionary<KeyChord, string>();

        /// <param name="scenes">Asked for when this starts, as Stage has them once it has started; null does nothing.</param>
        /// <param name="shortcuts">Disposed with this.</param>
        public SceneShortcuts(Func<IStageScenes> scenes, IGlobalShortcuts shortcuts, IMainThreadDispatcher dispatcher, ILog log)
        {
            _scenesOf = scenes ?? throw new ArgumentNullException(nameof(scenes));
            _shortcuts = shortcuts ?? throw new ArgumentNullException(nameof(shortcuts));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _log = log;
        }

        public string Name => ServiceName;

        /// <summary>
        /// The scene each chord goes to: the first in order when two have the same keys, and none for text that is not a
        /// chord. None for a single scene, whose keys would only be kept from other apps. Pure.
        /// </summary>
        public static IReadOnlyDictionary<KeyChord, string> Bindings(IReadOnlyList<StageScene> scenes)
        {
            var bindings = new Dictionary<KeyChord, string>();
            foreach (StageScene scene in scenes.Count > 1 ? scenes : Array.Empty<StageScene>())
            {
                KeyChord? chord = KeyChord.Parse(scene.Shortcut);
                if (chord.HasValue && !bindings.ContainsKey(chord.Value))
                {
                    bindings[chord.Value] = scene.Id;
                }
            }

            return bindings;
        }

        /// <summary>Whether a scene other than <paramref name="id"/> has these keys. Pure.</summary>
        public static bool IsTaken(IEnumerable<StageScene> scenes, string id, string shortcut)
        {
            KeyChord? chord = KeyChord.Parse(shortcut);
            return chord.HasValue && scenes.Any(scene => scene.Id != id && KeyChord.Parse(scene.Shortcut) == chord);
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            _scenes = _scenesOf();
            if (_scenes != null)
            {
                _shortcuts.Pressed += OnPressed;
                _following = _scenes.Scenes.Subscribe(_ => Follow());
                Follow();
            }

            return Task.CompletedTask;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            Stop();
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Stop();
            _shortcuts.Dispose();
        }

        private void Stop()
        {
            if (_following == null)
            {
                return;
            }

            _following.Dispose();
            _following = null;
            _shortcuts.Pressed -= OnPressed;
            _shortcuts.Listen(Array.Empty<KeyChord>());
        }

        private void Follow()
        {
            _bindings = Bindings(_scenes.Scenes.Value);
            _shortcuts.Listen(_bindings.Keys.ToArray());
        }

        // On the listening thread; the scenes are the main thread's.
        private void OnPressed(KeyChord chord)
        {
            if (_bindings.TryGetValue(chord, out string id))
            {
                _dispatcher.Post(() => Use(id));
            }
        }

        private void Use(string id)
        {
            if (_following == null)
            {
                return;
            }

            CrudResult used = _scenes.Use(id);
            if (!used.Ok)
            {
                // Deleted between the press and now.
                _log?.Information($"A shortcut's scene is gone: {used.Detail}");
            }
        }
    }
}
