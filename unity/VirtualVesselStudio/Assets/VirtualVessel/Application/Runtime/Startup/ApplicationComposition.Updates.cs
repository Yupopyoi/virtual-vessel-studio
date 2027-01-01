using System;
using System.Collections.Generic;
using System.IO;
using VirtualVessel.Application.Hosting;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.Streaming;
using VirtualVessel.UI.Notifications;
using VirtualVessel.UI.VoiceLab;
using VirtualVessel.Updates;
using VirtualVessel.Video.Recording;
using VirtualVessel.VoiceLab;

namespace VirtualVessel.Application.Startup
{
    // The application's own updates (app update detailed design).
    internal static partial class ApplicationComposition
    {
        private const string DataFolderSuffix = "_Data";

        /// <summary>
        /// Where a built application replaces itself: the folder of its program, which has the name of
        /// &lt;name&gt;_Data. Null in the Editor, which only shows what there is. Pure.
        /// </summary>
        public static UpdateFolder GetUpdateFolder(RuntimeEnvironment environment, string dataPath)
        {
            string data = Path.GetFileName(Path.GetFullPath(dataPath));
            return environment == RuntimeEnvironment.Player && data.EndsWith(DataFolderSuffix, StringComparison.Ordinal)
                ? new UpdateFolder(GetCreditFolder(environment, dataPath), data.Substring(0, data.Length - DataFolderSuffix.Length) + ".exe")
                : null;
        }

        // Optional: without it, or without a network, everything else works.
        private static IEnumerable<ApplicationServiceDescriptor> UpdateDescriptors(ApplicationCompositionContext context, Built built)
        {
            if (context.UiRoot == null || context.ConfigDirectory == null || !ReleaseVersion.TryParse(context.BuildInfo.ApplicationVersion, out ReleaseVersion current))
            {
                yield break;
            }

            yield return new ApplicationServiceDescriptor(
                AppUpdateService.ServiceName,
                ServiceCriticality.Optional,
                () => built.Updates = new AppUpdateService(
                    new AppUpdateOptions
                    {
                        Current = current,
                        Folder = GetUpdateFolder(context.Environment, UnityEngine.Application.dataPath),

                        // The Editor starts often, and its tests must not reach the network; looking by hand works there.
                        ChecksByItself = context.Environment == RuntimeEnvironment.Player,
                        IsLive = () => IsLive(built),
                        IsBusy = () => IsBusy(built),
                        Quit = () => context.UiRoot.QuitWithoutAsking(),
                        OpenUrl = UnityEngine.Application.OpenURL,
                    },
                    new HttpUpdateSource(),
                    UpdateSettings.CreateStore(context.ConfigDirectory, context.SystemClock),
                    context.MainThreadDispatcher,
                    built.Log("Updates", "Service")),
                new[] { LoggingService.ServiceName });
        }

        private static bool IsLive(Built built)
        {
            return VoiceLabView.IsLive(built.Streaming?.State.Value ?? StreamingState.Idle, built.Recording?.State.Value ?? RecordingState.Idle);
        }

        // What closing the application would break: a stream, a recording, and work of Voice Lab that takes long.
        private static bool IsBusy(Built built)
        {
            return IsLive(built)
                || (built.VoiceLab != null && AppNoticeRules.Building(built.VoiceLab.BuildProgress.State))
                || built.VoiceLabSetup?.State == VoiceLabSetupState.Preparing;
        }
    }
}
