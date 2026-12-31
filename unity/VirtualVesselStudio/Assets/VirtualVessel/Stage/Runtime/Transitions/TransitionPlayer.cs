using System;
using UnityEngine;

namespace VirtualVessel.Stage
{
    /// <summary>What a transition shows, ready to be started at once.</summary>
    internal interface ITransitionMedia
    {
        Texture Texture { get; }

        /// <summary>Whether it covers the screen whatever its alpha says.</summary>
        bool Solid { get; }

        /// <summary>A video's own time in seconds; 0 for the others.</summary>
        double Time { get; }

        /// <summary>Whether a video played to its end or failed.</summary>
        bool Ended { get; }

        void Start();

        /// <summary>Stops, and gets ready to be started again.</summary>
        void Stop();
    }

    /// <summary>Where a transition is drawn: over everything else on the stream.</summary>
    internal interface ITransitionScreen
    {
        void Show(Texture texture, float opacity, bool solid);

        void Hide();
    }

    /// <summary>One transition to play.</summary>
    internal readonly struct TransitionShow
    {
        public TransitionShow(TransitionKind kind, ITransitionMedia media, double seconds, double swapAt)
        {
            Kind = kind;
            Media = media;
            Seconds = seconds;
            SwapAt = swapAt;
        }

        public TransitionKind Kind { get; }

        public ITransitionMedia Media { get; }

        public double Seconds { get; }

        public double SwapAt { get; }

        public TransitionMoment At(double time, double clock)
        {
            return Kind switch
            {
                TransitionKind.Fade => TransitionRules.FadeAt(time),
                TransitionKind.Picture => TransitionRules.PictureAt(time, Seconds),
                TransitionKind.Video => TransitionRules.VideoAt(Media.Time, clock, Media.Ended, Seconds, SwapAt),
                _ => new TransitionMoment(0f, true, true),
            };
        }
    }

    /// <summary>
    /// Plays one transition at a time and has the scenes change places behind it (Stage detailed design 7.8). The change
    /// always comes, whatever becomes of the transition. Main thread only.
    /// </summary>
    internal sealed class TransitionPlayer
    {
        /// <summary>The most a frame counts for a fade or a picture: a scene that takes long to come would use up the fade.</summary>
        public const double MaxStepSeconds = 0.1;

        private readonly ITransitionScreen _screen;
        private TransitionShow _show;
        private Action _swap;
        private double _time;
        private double _clock;

        public TransitionPlayer(ITransitionScreen screen)
        {
            _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        }

        public bool Running { get; private set; }

        /// <summary>Whether a transition is on its way to the change, which then takes the scene asked for last.</summary>
        public bool Covering => Running && _swap != null;

        public bool Plays(ITransitionMedia media)
        {
            return Running && media != null && _show.Media == media;
        }

        /// <summary>Starts a transition; one still running goes at once, its change done.</summary>
        public void Begin(TransitionShow show, Action swap)
        {
            TransitionShow before = _show;
            bool running = Running;
            Swap();

            // Before the one running stops: a fade begins with the stream as it looks now.
            show.Media.Start();
            if (running && before.Media != show.Media)
            {
                before.Media.Stop();
            }

            _show = show;
            _swap = swap;
            _time = 0;
            _clock = 0;
            Running = true;
            Apply();
        }

        /// <summary>Changes what comes at the change of the transition on its way.</summary>
        public void Replace(Action swap)
        {
            _swap = swap;
        }

        /// <param name="seconds">Since the last call.</param>
        public void Tick(double seconds)
        {
            if (!Running)
            {
                return;
            }

            _time += Math.Min(MaxStepSeconds, seconds);
            _clock += seconds;
            Apply();
        }

        /// <summary>Ends the transition at once, its change done.</summary>
        public void Finish()
        {
            if (!Running)
            {
                return;
            }

            Running = false;
            _screen.Hide();
            _show.Media.Stop();
            _show = default;
            Swap();
        }

        private void Apply()
        {
            TransitionMoment moment = _show.At(_time, _clock);
            if (moment.Done)
            {
                Finish();
                return;
            }

            _screen.Show(_show.Media.Texture, moment.Opacity, _show.Media.Solid);
            if (moment.Swapped)
            {
                Swap();
            }
        }

        private void Swap()
        {
            // Once, and gone before it runs: what it does may begin another transition.
            Action swap = _swap;
            _swap = null;
            swap?.Invoke();
        }
    }
}
