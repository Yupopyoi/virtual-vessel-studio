using System;
using System.Runtime.InteropServices;

namespace VirtualVessel.Video.Mascot
{
    /// <summary>The C API of VirtualVessel.Mascot.Native (native/mascot/include/vv_mascot.h). Main thread only.</summary>
    internal static unsafe class MascotNative
    {
        public const int ApiVersion = 1;

        public const int Ok = 0;

        public const int CommandLeave = 1;
        public const int CommandTopmost = 2;
        public const int CommandLarger = 3;
        public const int CommandSmaller = 4;
        public const int CommandMoved = 5;

        private const string Library = "VirtualVessel.Mascot.Native";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct Labels
        {
            [MarshalAs(UnmanagedType.LPWStr)]
            public string Leave;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Topmost;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Larger;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Smaller;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Tooltip;
        }

        /// <summary>Whether the plugin is there and of this version; false on other systems or without the DLL.</summary>
        public static bool IsAvailable()
        {
            try
            {
                return vv_mascot_api_version() == ApiVersion;
            }
            catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException || exception is BadImageFormatException)
            {
                return false;
            }
        }

        [DllImport(Library)]
        public static extern int vv_mascot_api_version();

        [DllImport(Library)]
        public static extern int vv_mascot_open(ref Labels labels, int x, int y, int width, int height, int topmost, out IntPtr mascot);

        [DllImport(Library)]
        public static extern int vv_mascot_submit(IntPtr mascot, byte* rgba, int width, int height, int bottomUp);

        [DllImport(Library)]
        public static extern int vv_mascot_poll(IntPtr mascot, out int command);

        [DllImport(Library)]
        public static extern int vv_mascot_set_topmost(IntPtr mascot, int topmost);

        [DllImport(Library)]
        public static extern int vv_mascot_bounds(IntPtr mascot, out int x, out int y, out int width, out int height);

        [DllImport(Library)]
        public static extern void vv_mascot_close(IntPtr mascot);

        [DllImport(Library)]
        public static extern int vv_mascot_show_host(int show);
    }
}
