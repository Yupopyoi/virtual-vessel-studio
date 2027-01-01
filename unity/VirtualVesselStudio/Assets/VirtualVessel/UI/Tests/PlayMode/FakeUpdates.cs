using System.Collections.Generic;
using VirtualVessel.Updates;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The application's updates in any state, recording what was asked of them.</summary>
    internal sealed class FakeUpdates : IAppUpdates
    {
        public const string Notes = "## v1.1.0 の主な変更\n\n- アプリの中から更新できるようになりました\n- <b>指</b>の開きが実際の手に近づきました\n\n## What's new in v1.1.0\n\n- The app can update itself\n- Fingers <b>spread</b> as yours do\n";

        public static readonly AppRelease Release = new AppRelease(new ReleaseVersion(1, 1, 0), AppReleases.Repository + "releases/tag/v1.1.0", Notes, "p", "m", "s");

        public ReleaseVersion Current => new ReleaseVersion(1, 0, 0);

        public AppUpdateStatus Status { get; set; } = new AppUpdateStatus(AppUpdateState.None);

        public LastUpdate Last { get; set; }

        public bool CheckAutomatically { get; set; } = true;

        public bool IsSkipped { get; private set; }

        public bool IsLive { get; set; }

        public bool Installable { get; set; } = true;

        public List<string> Asked { get; } = new List<string>();

        public static FakeUpdates Found()
        {
            return new FakeUpdates { Status = new AppUpdateStatus(AppUpdateState.Available, Release) };
        }

        public static FakeUpdates Failing()
        {
            return new FakeUpdates { Status = new AppUpdateStatus(AppUpdateState.Failed, Release, problem: AppUpdateProblem.NotTrusted) };
        }

        public bool CanInstall(AppRelease release)
        {
            return Installable;
        }

        public void Check()
        {
            Asked.Add(nameof(Check));
        }

        public void Install()
        {
            Asked.Add(nameof(Install));
        }

        public void Cancel()
        {
            Asked.Add(nameof(Cancel));
        }

        public void Skip()
        {
            IsSkipped = true;
        }

        public void OpenPage()
        {
            Asked.Add(nameof(OpenPage));
        }
    }
}
