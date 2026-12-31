using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.Audio;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Icons;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The sound going in, on the live screen next to recording (audio detailed design 18; live.md 3): per
    /// source a mute button, its name with its volume, and a compact meter under them, so the user sees the voice and the
    /// game are heard while recording. The last row is the monitor, what the user hears. The button's icon shows mute by its shape (crossed out), not by color alone.
    /// </summary>
    public sealed class AudioStrip : VisualElement
    {
        public const string UssClass = "vv-audio-strip";
        public const string SourceClass = UssClass + "__source";
        public const string MeterClass = UssClass + "__meter";
        public const string LevelsClass = UssClass + "__levels";

        private readonly List<Entry> _entries = new List<Entry>();

        public AudioStrip(IAudioService audio)
        {
            if (audio == null)
            {
                throw new ArgumentNullException(nameof(audio));
            }

            AddToClassList(UssClass);
            foreach (IAudioSource source in audio.Sources)
            {
                var entry = new Entry(source);
                _entries.Add(entry);
                Add(entry.Root);
            }

            if (audio.Monitor != null)
            {
                var monitor = new Entry(audio.Monitor);
                _entries.Add(monitor);
                Add(monitor.Root);
            }

            PanelLifetime.WhileAttached(this, _ =>
            {
                var subscriptions = new List<IDisposable>();
                foreach (Entry entry in _entries)
                {
                    subscriptions.Add(entry.Attach());
                }

                return new DisposeAll(subscriptions);
            });
        }

        /// <summary>The mute button of each source, the microphone first, then the monitor's.</summary>
        public IReadOnlyList<IconButton> MuteButtons => _entries.ConvertAll(entry => entry.Mute);

        public IReadOnlyList<LevelMeter> Meters => _entries.ConvertAll(entry => entry.Meter);

        /// <summary>The volumes in the order of <see cref="MuteButtons"/>, the same values as the mixer's rows (the user's request, 2026-12-31).</summary>
        public IReadOnlyList<ValueSlider> Volumes => _entries.ConvertAll(entry => entry.Volume);

        /// <summary>
        /// Whether a source has a row. The game's sound has one only while it goes in, or when it cannot although it is
        /// there (the user's request, 2026-12-31). While its device is being opened, which is tried every second for
        /// one that is missing, the row stays as it is. Pure.
        /// </summary>
        public static bool Shows(AudioSourceRole role, AudioSourceState state, bool shown)
        {
            if (role != AudioSourceRole.GameAudio)
            {
                return true;
            }

            return state switch
            {
                AudioSourceState.Running or AudioSourceState.Error => true,
                AudioSourceState.Starting => shown,
                _ => false,
            };
        }

        private sealed class Entry
        {
            private readonly Func<float> _peakDb;
            private readonly Func<IEnumerable<IDisposable>> _follow;

            public Entry(IAudioSource source)
                : this(
                    AudioStrings.LiveNameOf(source.Role),
                    AudioStrings.LiveVolume,
                    muted => source.SetOptions(source.Options.Value.WithMuted(muted)),
                    gainDb => source.SetOptions(source.Options.Value.WithGain(gainDb)),
                    () => source.PeakDb)
            {
                bool shown = Shows(source.Role, source.State.Value, shown: false);
                void ShowRow(AudioSourceState state)
                {
                    shown = Shows(source.Role, state, shown);
                    Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                }

                void ShowOptions(AudioSourceOptions options)
                {
                    Volume.SetValueWithoutNotify(options.GainDb);
                    Show(options.Muted, AudioStrings.IconOf(source.Role, options.Muted), options.Muted ? AudioStrings.LiveUnmute : AudioStrings.LiveMute);
                }

                ShowRow(source.State.Value);
                ShowOptions(source.Options.Value);
                _follow = () => new[] { source.State.Subscribe(ShowRow), source.Options.Subscribe(ShowOptions) };
            }

            public Entry(IAudioMonitor monitor)
                : this(
                    AudioStrings.LiveMonitor,
                    AudioStrings.LiveMonitorVolume,
                    muted => monitor.SetOptions(monitor.Options.Value.WithMuted(muted)),
                    gainDb => monitor.SetOptions(monitor.Options.Value.WithGain(gainDb)),
                    () => monitor.PeakDb)
            {
                void ShowMonitor()
                {
                    // Kept without an output too, so that the user finds out where to choose one.
                    bool off = monitor.State.Value == AudioSourceState.Off;
                    bool muted = monitor.Options.Value.Muted;
                    Mute.SetEnabled(!off);
                    Volume.SetEnabled(!off);
                    Volume.SetValueWithoutNotify(monitor.Options.Value.GainDb);
                    Show(muted, muted || off ? IconName.HeadphonesOff : IconName.Headphones, off ? AudioStrings.LiveMonitorOff : muted ? AudioStrings.LiveMonitorUnmute : AudioStrings.LiveMonitorMute);
                }

                ShowMonitor();
                _follow = () => new[] { monitor.State.Subscribe(_ => ShowMonitor()), monitor.Options.Subscribe(_ => ShowMonitor()) };
            }

            private Entry(string nameKey, string volumeTooltipKey, Action<bool> setMuted, Action<float> setGain, Func<float> peakDb)
            {
                _peakDb = peakDb;
                Root = new VisualElement();
                Root.AddToClassList(SourceClass);
                Mute = Ui.IconButton(IconName.Mic, toggle: true);
                Mute.RegisterCallback<ChangeEvent<bool>>(evt => setMuted(evt.newValue));
                Root.Add(Mute);

                // The volume over the level it changes.
                var levels = new VisualElement();
                levels.AddToClassList(LevelsClass);
                Volume = Ui.Slider(nameKey, AudioSourceOptions.MinGainDb, AudioSourceOptions.MaxGainDb, "dB");
                Volume.Step = 1f;
                Volume.Signed = true;
                Volume.TooltipKey = volumeTooltipKey;
                Volume.RegisterValueChangedCallback(evt => setGain(evt.newValue));
                levels.Add(Volume);
                Meter = new LevelMeter { Segments = 16 };
                Meter.AddToClassList(MeterClass);
                levels.Add(Meter);
                Root.Add(levels);
            }

            public VisualElement Root { get; }

            public IconButton Mute { get; }

            public ValueSlider Volume { get; }

            public LevelMeter Meter { get; }

            public IDisposable Attach()
            {
                IVisualElementScheduledItem level = Root.schedule.Execute(() => Meter.Level = AudioCard.LevelOf(_peakDb())).Every(LevelMeter.DefaultIntervalMs * 3);
                var subscriptions = new List<IDisposable> { new DisposeAction(level.Pause) };
                subscriptions.AddRange(_follow());
                return new DisposeAll(subscriptions);
            }

            private void Show(bool muted, IconName icon, string tooltipKey)
            {
                Mute.SetValueWithoutNotify(muted);
                Mute.IconName = icon;
                Mute.TooltipKey = tooltipKey;
            }
        }
    }
}
