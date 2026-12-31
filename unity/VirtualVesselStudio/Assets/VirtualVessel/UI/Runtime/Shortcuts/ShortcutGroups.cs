using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VirtualVessel.Core.Lifecycle;

namespace VirtualVessel.UI.Shortcuts
{
    /// <summary>
    /// Shares the app's global keys among those who listen, such as the sound effects and the scenes (BGM and SE detailed
    /// design 8.3). Windows gives a chord to one listener only, so two listeners of this app would keep it from each other;
    /// here both hear it. Pausing one pauses all, so that keys being assigned do nothing anywhere.
    /// </summary>
    public sealed class ShortcutGroups : IApplicationService
    {
        public const string ServiceName = "GlobalShortcuts";

        private readonly IGlobalShortcuts _keys;
        private readonly object _gate = new object();

        // Under _gate, with each group's chords.
        private readonly List<Group> _groups = new List<Group>();

        /// <param name="keys">Disposed with this.</param>
        public ShortcutGroups(IGlobalShortcuts keys)
        {
            _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        }

        public string Name => ServiceName;

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _keys.Dispose();
        }

        /// <summary>One listener's own chords; disposing it lets go of them.</summary>
        public IGlobalShortcuts Add()
        {
            var group = new Group(this);
            lock (_gate)
            {
                _groups.Add(group);
            }

            return group;
        }

        // Handed over under the lock, so that an older set cannot come after a newer one.
        private void Listen(Group group, IReadOnlyCollection<KeyChord> chords)
        {
            lock (_gate)
            {
                group.Chords = chords.ToArray();
                _keys.Listen(_groups.SelectMany(each => each.Chords).Distinct().ToArray());
            }
        }

        private void Remove(Group group)
        {
            Listen(group, Array.Empty<KeyChord>());
            lock (_gate)
            {
                _groups.Remove(group);
            }
        }

        private sealed class Group : IGlobalShortcuts
        {
            private readonly ShortcutGroups _owner;

            public Group(ShortcutGroups owner)
            {
                _owner = owner;
                _owner._keys.Pressed += OnPressed;
            }

            public event Action<KeyChord> Pressed;

            public event Action RefusedChanged
            {
                add => _owner._keys.RefusedChanged += value;
                remove => _owner._keys.RefusedChanged -= value;
            }

            // Replaced whole, read on the listening thread.
            public volatile KeyChord[] Chords = Array.Empty<KeyChord>();

            public IReadOnlyCollection<KeyChord> Refused => _owner._keys.Refused;

            public bool Paused
            {
                get => _owner._keys.Paused;
                set => _owner._keys.Paused = value;
            }

            public void Listen(IReadOnlyCollection<KeyChord> chords)
            {
                _owner.Listen(this, chords ?? Array.Empty<KeyChord>());
            }

            public void Dispose()
            {
                _owner._keys.Pressed -= OnPressed;
                _owner.Remove(this);
            }

            private void OnPressed(KeyChord chord)
            {
                if (Array.IndexOf(Chords, chord) >= 0)
                {
                    Pressed?.Invoke(chord);
                }
            }
        }
    }
}
