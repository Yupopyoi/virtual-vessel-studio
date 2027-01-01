namespace VirtualVessel.Updates
{
    public enum AppUpdateState
    {
        /// <summary>Nothing was looked for yet, or an automatic look did not reach the server.</summary>
        None,
        Checking,
        UpToDate,

        /// <summary>A new version is there and waits for the user.</summary>
        Available,
        Downloading,

        /// <summary>Everything is ready, but a stream, a recording, or the making of a voice has to end first.</summary>
        Waiting,

        /// <summary>The application is closing for the update.</summary>
        Restarting,
        Failed,
    }

    public enum AppUpdateProblem
    {
        None,

        /// <summary>The server could not be reached, or the download broke off.</summary>
        Connection,

        /// <summary>The download is not the one the maintainer signed.</summary>
        NotTrusted,

        /// <summary>The application's folder cannot be written to, or is too deep.</summary>
        Folder,
        DiskSpace,
        Unexpected,
    }

    /// <summary>What the update before this start came to.</summary>
    public enum LastUpdate
    {
        None,
        Updated,

        /// <summary>The new version did not start, or its files could not be put in place; the old one runs.</summary>
        PutBack,
    }

    /// <summary>Where the update stands at one moment; never changes, so any thread may read it.</summary>
    public sealed class AppUpdateStatus
    {
        public AppUpdateStatus(AppUpdateState state, AppRelease release = null, float fraction = 0, AppUpdateProblem problem = AppUpdateProblem.None, bool told = true)
        {
            State = state;
            Release = release;
            Fraction = fraction;
            Problem = problem;
            Told = told;
        }

        public AppUpdateState State { get; }

        /// <summary>The new version; null when there is none.</summary>
        public AppRelease Release { get; }

        /// <summary>How much is downloaded, 0 to 1.</summary>
        public float Fraction { get; }

        public AppUpdateProblem Problem { get; }

        /// <summary>False when a notice should tell the user: a version found by itself that they did not skip.</summary>
        public bool Told { get; }
    }

    /// <summary>The application's own updates, as the screens see them (app update detailed design 3). Main thread only.</summary>
    public interface IAppUpdates
    {
        ReleaseVersion Current { get; }

        AppUpdateStatus Status { get; }

        LastUpdate Last { get; }

        bool CheckAutomatically { get; set; }

        /// <summary>Whether the user does not want to be told about the version found.</summary>
        bool IsSkipped { get; }

        /// <summary>Whether a stream or a recording runs, during which no update can be begun.</summary>
        bool IsLive { get; }

        /// <summary>Whether this copy can replace itself with the release; otherwise its page is offered.</summary>
        bool CanInstall(AppRelease release);

        /// <summary>Looks for a new version now. Nothing while an update is under way.</summary>
        void Check();

        /// <summary>Downloads the version found, then closes the application, replaces it, and opens the new one. Nothing while <see cref="IsLive"/>.</summary>
        void Install();

        /// <summary>Stops a download or a wait; the version stays available.</summary>
        void Cancel();

        /// <summary>Does not tell about the version found again; looking by hand still shows it.</summary>
        void Skip();

        /// <summary>Opens the page of the version found in the browser.</summary>
        void OpenPage();
    }
}
