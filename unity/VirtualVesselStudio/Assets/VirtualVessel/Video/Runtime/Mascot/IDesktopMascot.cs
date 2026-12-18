using VirtualVessel.Core.State;

namespace VirtualVessel.Video.Mascot
{
    /// <summary>
    /// The desktop mascot (desktop mascot design): the avatar alone, on a transparent window on the desktop,
    /// moved by tracking, while the application's own window is hidden. The Video module implements it.
    /// </summary>
    public interface IDesktopMascot
    {
        /// <summary>False when this PC cannot show it (the plugin is missing); the UI then offers nothing.</summary>
        bool Available { get; }

        /// <summary>Whether the mascot is out; it goes back on its own when the user leaves from its menu or icon.</summary>
        IReadOnlyObservable<bool> Active { get; }

        /// <summary>
        /// Puts the avatar on the desktop and hides the application's window. <paramref name="labels"/> are its
        /// menu and icon text in the user's language. False when it could not open.
        /// </summary>
        bool Enter(MascotLabels labels);

        /// <summary>Takes the mascot away and shows the application's window again. Nothing when it is not out.</summary>
        void Leave();
    }

    /// <summary>The mascot's menu and icon text, in the user's language.</summary>
    public readonly struct MascotLabels
    {
        public MascotLabels(string leave, string topmost, string larger, string smaller, string tooltip)
        {
            Leave = leave;
            Topmost = topmost;
            Larger = larger;
            Smaller = smaller;
            Tooltip = tooltip;
        }

        public string Leave { get; }

        public string Topmost { get; }

        public string Larger { get; }

        public string Smaller { get; }

        public string Tooltip { get; }
    }
}
