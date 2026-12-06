using UnityEngine;

namespace VirtualVessel.Video.Mascot
{
    /// <summary>The desktop mascot's sizes and how its camera frames the avatar (desktop mascot design). Pure.</summary>
    public static class DesktopMascotMath
    {
        /// <summary>
        /// The window heights the menu steps through, in physical pixels. 1800 and 2200 are for large screens
        /// such as 4K (user's request, 2026-12-06).
        /// </summary>
        public static readonly int[] Heights = { 200, 260, 320, 420, 540, 700, 900, 1100, 1400, 1800, 2200 };

        /// <summary>The height the mascot starts at, 540 px.</summary>
        public const int DefaultSizeIndex = 4;

        /// <summary>Width over height: room for the arms beside the body.</summary>
        public const float Aspect = 0.75f;

        // The view runs from just below the feet to above a hand raised straight up, which reaches about 1.26
        // times the height (the shoulder at about 0.82, the arm about 0.44); a raised hand was cut at 1.08
        // (user's report, 2026-12-01).
        private const float ViewTop = 1.3f;
        private const float ViewBottom = -0.02f;

        // Far enough in front that the whole avatar is within the near and far planes.
        private const float Distance = 3f;

        /// <summary>The window's size at <paramref name="sizeIndex"/>, held within <see cref="Heights"/>.</summary>
        public static (int Width, int Height) WindowSize(int sizeIndex)
        {
            int height = Heights[Mathf.Clamp(sizeIndex, 0, Heights.Length - 1)];
            return (Mathf.RoundToInt(height * Aspect), height);
        }

        /// <summary>The step whose height is nearest to <paramref name="height"/>, for a saved height. Pure.</summary>
        public static int NearestIndex(int height)
        {
            int best = 0;
            for (int i = 1; i < Heights.Length; i++)
            {
                if (Mathf.Abs(Heights[i] - height) < Mathf.Abs(Heights[best] - height))
                {
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Whether the window can still grow and shrink from <paramref name="sizeIndex"/>, for the menu. Pure.</summary>
        public static (bool CanGrow, bool CanShrink) CanResize(int sizeIndex)
        {
            return (sizeIndex < Heights.Length - 1, sizeIndex > 0);
        }

        /// <summary>The size index after one step larger (+1) or smaller (-1), held within range.</summary>
        public static int Step(int sizeIndex, int step)
        {
            return Mathf.Clamp(sizeIndex + step, 0, Heights.Length - 1);
        }

        /// <summary>
        /// Where the camera stands to show the whole avatar from the front: in front of the spawn point,
        /// facing back at it, with an orthographic view from the feet to above a raised hand.
        /// The avatar faces its spawn point's +Z (avatar detailed design 5.2).
        /// </summary>
        public static (Vector3 Position, Quaternion Rotation, float OrthographicSize) Framing(Pose spawn, float avatarHeight)
        {
            float height = avatarHeight > 0f ? avatarHeight : 1.6f;
            Vector3 forward = spawn.rotation * Vector3.forward;
            Vector3 up = spawn.rotation * Vector3.up;
            Vector3 position = spawn.position + forward * Distance + up * (height * (ViewTop + ViewBottom) * 0.5f);
            return (position, Quaternion.LookRotation(-forward, up), height * (ViewTop - ViewBottom) * 0.5f);
        }

        /// <summary>
        /// Whether at least half of <paramref name="window"/> lies on <paramref name="screens"/>, so the user can
        /// still see and drag it.
        /// </summary>
        public static bool MostlyOn(RectInt window, RectInt screens)
        {
            int width = Mathf.Max(0, Mathf.Min(window.xMax, screens.xMax) - Mathf.Max(window.xMin, screens.xMin));
            int height = Mathf.Max(0, Mathf.Min(window.yMax, screens.yMax) - Mathf.Max(window.yMin, screens.yMin));
            return (long)width * height * 2 >= (long)window.width * window.height;
        }

        /// <summary>Where the window first appears: near the bottom right of a screen of the given size.</summary>
        public static Vector2Int StartPosition(int screenWidth, int screenHeight, int width, int height)
        {
            const int Edge = 48;

            // Above a typical taskbar.
            const int Bottom = 96;
            return new Vector2Int(Mathf.Max(0, screenWidth - width - Edge), Mathf.Max(0, screenHeight - height - Bottom));
        }
    }
}
