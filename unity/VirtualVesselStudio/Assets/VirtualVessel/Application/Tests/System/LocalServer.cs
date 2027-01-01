using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>
    /// A streaming server on this PC: ffmpeg, which accepts one connection and writes what arrives to a file. Nothing
    /// goes out to the internet.
    /// </summary>
    internal sealed class LocalServer
    {
        public const int Port = 19356;
        public const string Key = "system-test-key-7b1f";

        private static readonly List<LocalServer> s_running = new List<LocalServer>();
        private readonly Process _process;

        private LocalServer(string file)
        {
            _process = Process.Start(new ProcessStartInfo("ffmpeg", $"-hide_banner -loglevel error -y -listen 1 -i rtmp://127.0.0.1:{Port}/live/{Key} -c copy -f flv \"{file}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            s_running.Add(this);
        }

        public static string Url => $"rtmp://127.0.0.1:{Port}/live";

        /// <summary>Whether the server waits for a connection. Asked of Windows, as connecting would use the one it accepts.</summary>
        public static bool Listening => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(end => end.Port == Port);

        public bool Ended => _process.HasExited;

        public static LocalServer Start(string file)
        {
            return new LocalServer(file);
        }

        public void Stop()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill();
                    _process.WaitForExit(5000);
                }
            }
            catch (InvalidOperationException)
            {
                // It ended by itself in between.
            }

            s_running.Remove(this);
        }

        public static void StopAll()
        {
            foreach (LocalServer server in s_running.ToArray())
            {
                server.Stop();
            }
        }
    }
}
