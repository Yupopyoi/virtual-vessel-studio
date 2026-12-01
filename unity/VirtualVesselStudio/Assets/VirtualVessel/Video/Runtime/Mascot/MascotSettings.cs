using UnityEngine;

namespace VirtualVessel.Video.Mascot
{
    /// <summary>
    /// Where the desktop mascot was and how it looked, as written in mascot-settings.json in the application's
    /// settings folder (desktop mascot detailed design 6): a place on this PC's screens, not part of a project.
    /// </summary>
    public sealed class MascotSettings
    {
        public const int SchemaVersion = 1;
        public const string FileName = "mascot-settings.json";

        /// <summary>The window's top-left corner in physical screen pixels; null before it was first out.</summary>
        public int? X { get; set; }

        public int? Y { get; set; }

        /// <summary>
        /// The window's height in physical pixels; the nearest of <see cref="DesktopMascotMath.Heights"/> is
        /// used, so a saved size still works when the steps change.
        /// </summary>
        public int Height { get; set; } = DesktopMascotMath.Heights[DesktopMascotMath.DefaultSizeIndex];

        /// <summary>The step <see cref="Height"/> stands for.</summary>
        public int SizeIndex()
        {
            return DesktopMascotMath.NearestIndex(Height);
        }

        public bool Topmost { get; set; } = true;

        public MascotSettings Clone()
        {
            return (MascotSettings)MemberwiseClone();
        }

        /// <summary>
        /// The settings with the size within range, and the place dropped when the window would be mostly off
        /// <paramref name="screens"/> (the virtual screen: every monitor), as after a monitor was unplugged. Pure.
        /// </summary>
        public static MascotSettings Usable(MascotSettings settings, RectInt screens)
        {
            var usable = settings?.Clone() ?? new MascotSettings();
            usable.Height = DesktopMascotMath.Heights[usable.SizeIndex()];
            if (usable.X.HasValue != usable.Y.HasValue)
            {
                usable.X = null;
                usable.Y = null;
            }

            if (usable.X is int x && usable.Y is int y)
            {
                (int width, int height) = DesktopMascotMath.WindowSize(usable.SizeIndex());
                if (!DesktopMascotMath.MostlyOn(new RectInt(x, y, width, height), screens))
                {
                    usable.X = null;
                    usable.Y = null;
                }
            }

            return usable;
        }
    }
}
