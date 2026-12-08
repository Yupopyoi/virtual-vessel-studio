using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The profile of the avatar on the stream (avatar detailed design 6.2): gives the model what the profile says
    /// when the avatar comes on, keeps the user's changes to it, and saves them a moment after the last one.
    /// </summary>
    /// <remarks>
    /// Main thread only. Writes run on other threads; <see cref="FlushAsync"/> waits for every one, also for those
    /// started when an earlier avatar left the stream.
    /// </remarks>
    internal sealed class StreamedAvatarProfile
    {
        /// <summary>How long a change waits before it is written, so a slider drag is one write.</summary>
        public static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

        private readonly AvatarStore _store;
        private readonly IMonotonicClock _clock;
        private readonly ILog _log;
        private readonly Action<AvatarProfile> _saved;
        private readonly ObservableValue<AvatarAdjustments> _adjustments = new ObservableValue<AvatarAdjustments>(null);
        private ConfigSaveScheduler<AvatarProfile> _saves;
        private Task _closing = Task.CompletedTask;

        /// <param name="saved">Told about each change, after it is kept and before it is written.</param>
        public StreamedAvatarProfile(AvatarStore store, IMonotonicClock clock, ILog log, Action<AvatarProfile> saved)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log;
            _saved = saved;
        }

        /// <summary>The profile of the avatar on the stream, or null with none.</summary>
        public AvatarProfile Profile { get; private set; }

        public IReadOnlyObservable<AvatarAdjustments> Adjustments => _adjustments;

        /// <summary>
        /// The clip each expression shows by the profile: the chosen clip, an empty name for none, and
        /// expressions left out of the profile keep their guess (null in the result). Pure.
        /// </summary>
        public static IReadOnlyDictionary<AvatarExpression, string> ChosenClips(AvatarProfile profile)
        {
            var chosen = new Dictionary<AvatarExpression, string>();
            foreach (KeyValuePair<string, string> pair in profile?.Vrchat?.Expressions ?? new Dictionary<string, string>())
            {
                foreach (AvatarExpression expression in (AvatarExpression[])Enum.GetValues(typeof(AvatarExpression)))
                {
                    if (AvatarVrchatProfile.KeyOf(expression) == pair.Key)
                    {
                        chosen[expression] = pair.Value ?? string.Empty;
                    }
                }
            }

            return chosen;
        }

        /// <summary>Starts keeping the profile of the avatar now on the stream, and gives <paramref name="model"/> what it says.</summary>
        public void Open(string avatarId, AvatarProfile profile, IAvatarModel model)
        {
            // Loading the same avatar again (to put outfits on or off) keeps its saver: a second one would write the
            // same file while the first may still be writing it.
            ConfigSaveScheduler<AvatarProfile> saves = Profile?.AvatarId == avatarId ? _saves : null;
            if (saves == null)
            {
                Close();
                saves = new ConfigSaveScheduler<AvatarProfile>(
                    _store.ProfileStoreOf(avatarId),
                    _clock,
                    SaveDelay,
                    failure => _log?.Warning($"Failed to save the profile of avatar {avatarId}.", failure));
            }

            _saves = saves;
            Profile = profile?.Clone() ?? new AvatarProfile { AvatarId = avatarId };
            Apply(Profile, model);
            _adjustments.Value = AvatarAdjustments.Of(model, Profile.Sway, Profile.IdleMotion);
        }

        /// <summary>Writes what is waiting for the avatar leaving the stream, and stops keeping its profile.</summary>
        public void Close()
        {
            ConfigSaveScheduler<AvatarProfile> saves = _saves;
            _saves = null;
            Profile = null;
            _adjustments.Value = null;
            if (saves != null && saves.Pending)
            {
                Task previous = _closing;
                Task flush = saves.FlushAsync();
                _closing = Task.WhenAll(previous, flush);
            }
        }

        /// <summary>Stops keeping the profile without writing it: the avatar's folder is about to go.</summary>
        public void Forget()
        {
            _saves = null;
            Close();
        }

        /// <summary>Keeps <paramref name="profile"/> as the avatar's, and saves it a moment later.</summary>
        public void Save(AvatarProfile profile, IAvatarModel model)
        {
            Profile = profile;
            _saves?.Changed(profile.Clone());
            _adjustments.Value = AvatarAdjustments.Of(model, profile.Sway, profile.IdleMotion);
            _saved?.Invoke(profile);
        }

        /// <summary>Writes a change whose moment has come.</summary>
        public void Tick()
        {
            _saves?.Tick();
        }

        /// <summary>Writes what is waiting and waits for every write, also those of avatars that left the stream.</summary>
        public async Task FlushAsync()
        {
            if (_saves != null)
            {
                await _saves.FlushAsync().ConfigureAwait(false);
            }

            await _closing.ConfigureAwait(false);
        }

        public void SetSway(IAvatarModel model, SwayTuning tuning)
        {
            if (model == null || Profile == null)
            {
                return;
            }

            SwayTuning next = SwayTuning.Normalized(tuning);
            if (next.Equals(Profile.Sway))
            {
                return;
            }

            (model as IAvatarSway)?.SetSway(next);
            AvatarProfile profile = Profile.Clone();
            profile.Sway = next;
            Save(profile, model);
        }

        /// <summary>Keeps <paramref name="amount"/> of the movements of standing still and saves it; returns the amount kept.</summary>
        public float SetIdleMotion(IAvatarModel model, float amount)
        {
            float next = IdlePose.Clamp(amount);
            if (Profile == null || next == Profile.IdleMotion)
            {
                return Profile?.IdleMotion ?? next;
            }

            AvatarProfile profile = Profile.Clone();
            profile.IdleMotion = next;
            Save(profile, model);
            return next;
        }

        public void SetExpressionClip(IAvatarModel model, AvatarExpression expression, string clip)
        {
            if (!(model?.Expressions is IAvatarExpressionChoices choices) || Profile == null)
            {
                return;
            }

            choices.SetClip(expression, clip);
            AvatarProfile profile = Profile.Clone();
            profile.Vrchat ??= new AvatarVrchatProfile();
            profile.Vrchat.Expressions[AvatarVrchatProfile.KeyOf(expression)] = choices.ClipOf(expression) ?? string.Empty;
            Save(profile, model);
        }

        public void SetMaterialLook(IAvatarModel model, string key, MaterialLookOverride change)
        {
            if (!(model is IAvatarAppearance appearance) || Profile == null || key == null)
            {
                return;
            }

            MaterialLookOverride next = MaterialLookOverride.Normalized(change);
            appearance.SetMaterial(key, next);
            AvatarProfile profile = Profile.Clone();
            if (next == null)
            {
                profile.Appearance.Remove(key);
            }
            else
            {
                profile.Appearance[key] = next;
            }

            Save(profile, model);
        }

        public void SetMeshShown(IAvatarModel model, string path, bool shown)
        {
            if (!(model is IAvatarAppearance appearance) || Profile == null || path == null)
            {
                return;
            }

            appearance.SetMeshShown(path, shown);
            AvatarProfile profile = Profile.Clone();
            profile.Vrchat ??= new AvatarVrchatProfile();
            profile.Vrchat.Meshes[path] = shown;
            Save(profile, model);
        }

        // Gives the model the user's sway, expression clips, looks, and shown meshes.
        private static void Apply(AvatarProfile profile, IAvatarModel model)
        {
            (model as IAvatarSway)?.SetSway(profile.Sway);
            if (model?.Expressions is IAvatarExpressionChoices choices)
            {
                foreach (KeyValuePair<AvatarExpression, string> choice in ChosenClips(profile))
                {
                    choices.SetClip(choice.Key, choice.Value.Length > 0 ? choice.Value : null);
                }
            }

            if (model is IAvatarAppearance appearance)
            {
                foreach (KeyValuePair<string, MaterialLookOverride> change in profile.Appearance)
                {
                    appearance.SetMaterial(change.Key, change.Value);
                }

                foreach (KeyValuePair<string, bool> mesh in profile.Vrchat?.Meshes ?? new Dictionary<string, bool>())
                {
                    appearance.SetMeshShown(mesh.Key, mesh.Value);
                }
            }
        }
    }
}
