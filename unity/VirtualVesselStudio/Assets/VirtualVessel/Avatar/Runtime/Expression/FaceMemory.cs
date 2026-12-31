using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// What one observation of the face leaves for the next (<see cref="ExpressionMapping"/>): where the person
    /// usually looks, and the wink being held. Kept by <see cref="FaceMotion"/>.
    /// </summary>
    public readonly struct FaceMemory
    {
        /// <summary>Nothing learned yet.</summary>
        public static readonly FaceMemory None = default;

        /// <summary>When tracking starts: the gaze's center at the tracker's usual offset.</summary>
        public static readonly FaceMemory Start = new FaceMemory(ExpressionMapping.GazeCenterStart, 0f, 0);

        public FaceMemory(Vector2 gazeCenter, float gazeCenterSeconds, int winkSide)
        {
            GazeCenter = gazeCenter;
            GazeCenterSeconds = gazeCenterSeconds;
            WinkSide = winkSide;
        }

        /// <summary>The tracked gaze (yaw, pitch) the person looks at their screen with.</summary>
        public Vector2 GazeCenter { get; }

        /// <summary>How long the center has been learned, in seconds with the eyes open.</summary>
        public float GazeCenterSeconds { get; }

        /// <summary>The avatar's eye that winks: -1 the left, 1 the right, 0 none.</summary>
        public int WinkSide { get; }
    }
}
