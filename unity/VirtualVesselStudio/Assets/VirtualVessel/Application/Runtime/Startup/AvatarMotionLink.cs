using System;
using VirtualVessel.Avatar;
using VirtualVessel.Tracking;

namespace VirtualVessel.Application.Startup
{
    /// <summary>
    /// Stops the camera and tracking while the automatic motion moves the avatar, and starts them again when
    /// the user goes back to tracking (avatar detailed design 7.12): the automatic motion needs no camera,
    /// and its light and load go with it. Avatar and Tracking stay unaware of each other.
    /// </summary>
    internal static class AvatarMotionLink
    {
        /// <summary>Follows changes of the avatar's motion from now on; the returned handle stops following.</summary>
        public static IDisposable Link(IAvatarService avatar, ITrackingSource tracking)
        {
            if (avatar == null || tracking == null)
            {
                return null;
            }

            return avatar.Motion.Subscribe(motion =>
            {
                if (ShouldTrack(motion, tracking.State.Value) is bool track)
                {
                    if (track)
                    {
                        tracking.Start();
                    }
                    else
                    {
                        tracking.Stop();
                    }
                }
            });
        }

        /// <summary>Whether tracking is to start (true), stop (false), or stay as it is (null) for <paramref name="motion"/>. Pure.</summary>
        public static bool? ShouldTrack(AvatarMotion motion, TrackingState state)
        {
            bool running = state != TrackingState.Stopped;
            return motion == AvatarMotion.Auto ? (running ? false : (bool?)null) : (running ? (bool?)null : true);
        }
    }
}
