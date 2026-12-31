using System;
using VirtualVessel.Audio.Playback;
using VirtualVessel.Stage;

namespace VirtualVessel.Application.Startup
{
    /// <summary>
    /// Gives the sounds of Stage's transitions to Audio (Stage detailed design 7.8): Stage and Audio stay unaware of each
    /// other. Without a player they are silent.
    /// </summary>
    internal sealed class TransitionSounds : ITransitionSounds
    {
        private readonly SoundCuePlayer _player;

        public TransitionSounds(SoundCuePlayer player)
        {
            _player = player ?? throw new ArgumentNullException(nameof(player));
        }

        public void Load(string path) => _player.Load(path);

        public void Unload(string path) => _player.Unload(path);

        public void Play(string path, float gainDb) => _player.Play(path, gainDb);
    }
}
