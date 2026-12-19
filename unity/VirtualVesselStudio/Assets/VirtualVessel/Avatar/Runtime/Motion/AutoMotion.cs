using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The automatic motion (avatar detailed design 7.12): the motions the user added, played in random order on
    /// whichever avatar is shown. The face goes through <see cref="AvatarController"/> as a tracked face, so every
    /// face model shows it; the body is set over what the controller set.
    /// </summary>
    /// <remarks>Main thread only, apart from <see cref="IMotionLibrary.Changed"/>.</remarks>
    public sealed class AutoMotion : IDisposable
    {
        private readonly IMotionLibrary _library;
        private readonly IMotionFormat _format;
        private readonly ILog _log;
        private readonly MotionShuffle _shuffle;
        private readonly HumanPose _pose = new HumanPose();
        private readonly TrackingFrame _frame = new TrackingFrame();
        private IReadOnlyList<MotionRecord> _records = Array.Empty<MotionRecord>();
        private volatile bool _changed = true;

        public AutoMotion(IMotionLibrary library, IMotionFormat format, Func<double> random, ILog log)
        {
            _library = library ?? throw new ArgumentNullException(nameof(library));
            _format = format ?? throw new ArgumentNullException(nameof(format));
            _log = log;
            _shuffle = new MotionShuffle(() => _records, Load, random ?? throw new ArgumentNullException(nameof(random)), OnUnreadable);
            _library.Changed += OnChanged;
        }

        public IMotionLibrary Library => _library;

        /// <summary>The registration of the motion that plays; null before one is ready.</summary>
        public string PlayingId => _shuffle.CurrentId;

        /// <summary>Starts over with a motion chosen anew, as when the automatic motion is turned on.</summary>
        public void Restart()
        {
            _shuffle.Restart();
        }

        /// <summary>
        /// Shows this frame of the automatic motion through <paramref name="controller"/> and
        /// <paramref name="player"/>; with no motion ready the avatar stands as without tracking.
        /// </summary>
        public void Update(AvatarController controller, MotionPlayer player, double seconds)
        {
            if (_changed)
            {
                _changed = false;
                CrudResult<IReadOnlyList<MotionRecord>> listed = _library.List();
                _records = listed.Ok ? listed.Value : Array.Empty<MotionRecord>();
                if (!listed.Ok)
                {
                    _log?.Warning($"The motions could not be listed: {listed}.");
                }

                _shuffle.ListChanged();
            }

            if (!_shuffle.Sample(seconds, _pose))
            {
                controller.Update(null, false, seconds);
                return;
            }

            MotionFace.Write(_pose, _shuffle.Current.HasFace, seconds, _frame.Face);
            _frame.Time = seconds;
            _frame.Sequence++;
            controller.Update(_frame, false, seconds);
            player.Apply(_shuffle.Current, _pose);
        }

        public void Dispose()
        {
            _library.Changed -= OnChanged;
        }

        private void OnChanged()
        {
            _changed = true;
        }

        private void OnUnreadable(string id, Exception exception)
        {
            _log?.Warning($"Motion {id} could not be read and is left out.", exception);
        }

        // The file is read and the poses made on worker threads; parsing stays on the main thread, where this
        // continues after each await, as the format may make Unity objects (IMotionFormat.Parse).
        private async Task<HumanMotion> Load(MotionRecord record)
        {
            byte[] bytes = await Task.Run(() => File.ReadAllBytes(record.Path));
            Func<HumanMotion> bake = _format.Parse(bytes);
            return await Task.Run(bake);
        }
    }
}
