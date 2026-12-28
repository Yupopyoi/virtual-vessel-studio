using System;
using System.Threading.Tasks;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// Runs the settings screen's avatar operations (choosing, registering, unregistering) one at a time,
    /// whichever Card starts them, as they all change the same avatars; Cards disable their controls while
    /// one runs (<see cref="Busy"/>, <see cref="BusyChanged"/>), and what fails unexpectedly is reported.
    /// </summary>
    public sealed class AvatarOperations
    {
        /// <summary>Whether an operation is running.</summary>
        public bool Busy { get; private set; }

        /// <summary>Raised when an operation starts and when it ends.</summary>
        public event Action BusyChanged;

        /// <summary>
        /// Runs <paramref name="operation"/> unless another is running, which it then ignores. A failure is
        /// logged and shown as the avatar's failure to load, as the Cards have always shown it.
        /// </summary>
        public async Task RunAsync(Func<Task> operation, UiServices services)
        {
            if (Busy)
            {
                return;
            }

            SetBusy(true);
            try
            {
                await operation();
            }
            catch (Exception exception)
            {
                services?.Log?.Error("An avatar operation failed.", exception);
                services?.ShowFailure?.Invoke(AvatarStrings.ProblemLoadFailed);
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>Calls <paramref name="show"/> when <see cref="BusyChanged"/> is raised, until disposed.</summary>
        public IDisposable Follow(Action show)
        {
            BusyChanged += show;
            return new DisposeAction(() => BusyChanged -= show);
        }

        private void SetBusy(bool busy)
        {
            Busy = busy;
            BusyChanged?.Invoke();
        }
    }
}
