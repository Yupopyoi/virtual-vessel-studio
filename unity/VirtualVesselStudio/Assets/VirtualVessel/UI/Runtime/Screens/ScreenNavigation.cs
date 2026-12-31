using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtualVessel.UI.Screens
{
    /// <summary>Which screens show and which one opens (UI foundation detailed design 7.7). Pure.</summary>
    public static class ScreenNavigation
    {
        /// <param name="off">The ids of screens turned off in the settings, such as Voice Lab; null for none.</param>
        public static bool IsVisible(ScreenDefinition screen, bool developerMode, IReadOnlyCollection<string> off = null)
        {
            return (!screen.DeveloperOnly || developerMode) && (off == null || !off.Contains(screen.Id));
        }

        /// <summary>
        /// The screen to open: <paramref name="wanted"/> when it exists and shows, otherwise the first
        /// screen that shows (Live). Used at startup with lastScreen and when the one shown is turned off.
        /// </summary>
        public static string Choose(IReadOnlyList<ScreenDefinition> screens, string wanted, bool developerMode, IReadOnlyCollection<string> off = null)
        {
            string first = null;
            foreach (ScreenDefinition screen in screens)
            {
                if (!IsVisible(screen, developerMode, off))
                {
                    continue;
                }

                if (string.Equals(screen.Id, wanted, StringComparison.Ordinal))
                {
                    return screen.Id;
                }

                first ??= screen.Id;
            }

            return first;
        }

        /// <summary>The item index after an Up (-1) or Down (+1) key, staying within the list.</summary>
        public static int Step(int current, int step, int count)
        {
            if (count <= 0)
            {
                return -1;
            }

            return Math.Max(0, Math.Min(count - 1, current + step));
        }
    }
}
