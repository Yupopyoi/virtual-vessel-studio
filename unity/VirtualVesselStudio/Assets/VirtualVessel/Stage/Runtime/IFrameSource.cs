using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VirtualVessel.Core.Errors;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Core.State;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// One video placed on the stream screen, as the placement editor sees it (UI foundation detailed
    /// design 9.5). Stage implements it: it owns the confirmed layout, shows previews at once, and saves
    /// commits.
    /// </summary>
    public interface IFrameSource
    {
        /// <summary>A stable identifier, such as the capture source's id.</summary>
        string Id { get; }

        /// <summary>
        /// A string table key for the name, which the UI shows in the user's language, so that Stage need
        /// not know the language (UI foundation detailed design 9.8). Null to show <see cref="DisplayName"/>.
        /// </summary>
        string NameKey { get; }

        /// <summary>The name when there is no <see cref="NameKey"/>: data text such as a device name.</summary>
        IReadOnlyObservable<string> DisplayName { get; }

        /// <summary>
        /// Whether the video is on the stream now. A hidden video cannot be selected or grabbed in the
        /// preview, and the layer list marks it as hidden.
        /// </summary>
        IReadOnlyObservable<bool> Visible { get; }

        /// <summary>Width / height of the whole video in pixels, for fitting it to the screen.</summary>
        double SourceAspect { get; }

        /// <summary>
        /// The video, if the editor may show it: in crop mode it is drawn faintly at full size so that
        /// it is clear what can be brought back. Null shows only an outline there.
        /// </summary>
        Texture Video { get; }

        /// <summary>The confirmed layout (runtime state). The editor shows it whenever no edit is pending.</summary>
        IReadOnlyObservable<FrameLayout> Layout { get; }

        /// <summary>
        /// <c>LayoutChanging</c>: called on every step of a drag so that the stream preview follows the
        /// pointer. Not saved; a later commit or a revert follows.
        /// </summary>
        void PreviewLayout(FrameLayout layout);

        /// <summary>
        /// <c>LayoutCommitted</c>: confirms an edit. If Stage rejects it, <see cref="Layout"/> keeps the
        /// old value and the editor returns to it; a rejection the user should hear about is a
        /// <c>UserFacingException</c>.
        /// </summary>
        Task CommitLayoutAsync(FrameLayout layout, CancellationToken cancellationToken);

        /// <summary>
        /// Whether there is anything to place: false for a capture that is stopped, which the layer list leaves out (the
        /// user's request, 2026-12-30). A video that is hidden, or a capture still waiting for its device, is in use. Null
        /// for one that always is.
        /// </summary>
        IReadOnlyObservable<bool> InUse => null;

        /// <summary>
        /// Whether the video's capture runs, so the placement editor can stop it (Del and the menu; the user's request,
        /// 2026-11-15). False for a video that is not captured.
        /// </summary>
        bool CanStopCapture => false;

        /// <summary>Stops the video's capture, as the setup screen's Stop does; it is started again there.</summary>
        void StopCapture()
        {
        }

        /// <summary>
        /// Whether dragging a side keeps the shape, as a video would be distorted otherwise. False for what is laid out
        /// again in any shape: there a side moves alone, and a corner still changes the size (the user's request, 2026-12-30).
        /// </summary>
        bool KeepsShape => true;

        /// <summary>Whether it can be flipped left to right.</summary>
        bool CanFlip => true;

        /// <summary>
        /// Whether part of it can be cut out (crop mode). False for the avatar's frame, which always holds the whole
        /// avatar: the avatar is not clipped to its frame, so a crop only zoomed and shifted it, which the frame's size
        /// and place already do (user's decision, 2026-11-30).
        /// </summary>
        bool CanCrop => true;
    }
}
