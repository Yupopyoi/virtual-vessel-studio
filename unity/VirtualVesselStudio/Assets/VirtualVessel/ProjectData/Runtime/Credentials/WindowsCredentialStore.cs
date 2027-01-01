using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace VirtualVessel.ProjectData.Credentials
{
    /// <summary>
    /// Windows Credential Manager, as generic credentials of the current user that stay on this PC
    /// (streaming detailed design 11). The user can see and remove them in Windows' own screen.
    /// </summary>
    public sealed class WindowsCredentialStore : ICredentialStore
    {
        /// <summary>What the names of this app's stream keys start with.</summary>
        public const string DefaultPrefix = "VirtualVesselStudio/stream/";

        // CRED_MAX_CREDENTIAL_BLOB_SIZE.
        internal const int MaxSecretBytes = 2560;

        private const int CredTypeGeneric = 1;
        private const int CredPersistLocalMachine = 2;
        private const int ErrorNotFound = 1168;

        private readonly string _prefix;

        public WindowsCredentialStore(string prefix = DefaultPrefix)
        {
            // An empty prefix would make RemoveAll reach every credential of the user.
            if (string.IsNullOrWhiteSpace(prefix))
            {
                throw new ArgumentException("The prefix must not be empty.", nameof(prefix));
            }

            _prefix = prefix;
        }

        /// <summary>
        /// What the names start with while the app runs on separate data in <paramref name="folder"/>, so its keys mix
        /// neither with the user's nor with another folder's. Pure.
        /// </summary>
        public static string PrefixFor(string folder)
        {
            string path = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(path));
                return "VirtualVesselStudio-separate/" + BitConverter.ToString(hash, 0, 8).Replace("-", string.Empty).ToLowerInvariant() + "/";
            }
        }

        internal static string TargetName(string prefix, string credentialId)
        {
            return prefix + credentialId.ToLowerInvariant();
        }

        internal static bool CanStore(string credentialId, byte[] secret)
        {
            return CredentialId.IsValid(credentialId) && secret.Length > 0 && secret.Length <= MaxSecretBytes;
        }

        public bool Exists(string credentialId)
        {
            if (!CredentialId.IsValid(credentialId) || !CredRead(TargetName(_prefix, credentialId), CredTypeGeneric, 0, out IntPtr credential))
            {
                return false;
            }

            CredFree(credential);
            return true;
        }

        public CredentialResult Write(string credentialId, string secret)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(secret ?? string.Empty);
            IntPtr blob = IntPtr.Zero;
            try
            {
                if (!CanStore(credentialId, bytes))
                {
                    return new CredentialResult(CredentialStatus.Invalid);
                }

                blob = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var credential = new NativeCredential
                {
                    Type = CredTypeGeneric,
                    TargetName = TargetName(_prefix, credentialId),
                    CredentialBlobSize = bytes.Length,
                    CredentialBlob = blob,
                    Persist = CredPersistLocalMachine,
                };

                return CredWrite(ref credential, 0)
                    ? new CredentialResult(CredentialStatus.Ok)
                    : new CredentialResult(CredentialStatus.Failed, Marshal.GetLastWin32Error());
            }
            finally
            {
                // The copies of the secret this method made do not stay in memory. The string it was given is
                // the caller's and cannot be cleared.
                Array.Clear(bytes, 0, bytes.Length);
                if (blob != IntPtr.Zero)
                {
                    Marshal.Copy(bytes, 0, blob, bytes.Length);
                    Marshal.FreeHGlobal(blob);
                }
            }
        }

        public CredentialResult Read(string credentialId, out string secret)
        {
            secret = null;
            if (!CredentialId.IsValid(credentialId))
            {
                return new CredentialResult(CredentialStatus.Invalid);
            }

            if (!CredRead(TargetName(_prefix, credentialId), CredTypeGeneric, 0, out IntPtr pointer))
            {
                return FromLastError();
            }

            byte[] bytes = null;
            try
            {
                NativeCredential credential = Marshal.PtrToStructure<NativeCredential>(pointer);
                bytes = new byte[credential.CredentialBlobSize];
                Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
                secret = Encoding.UTF8.GetString(bytes);
                return new CredentialResult(CredentialStatus.Ok);
            }
            finally
            {
                if (bytes != null)
                {
                    Array.Clear(bytes, 0, bytes.Length);
                }

                CredFree(pointer);
            }
        }

        public CredentialResult Delete(string credentialId)
        {
            if (!CredentialId.IsValid(credentialId))
            {
                return new CredentialResult(CredentialStatus.Invalid);
            }

            return CredDelete(TargetName(_prefix, credentialId), CredTypeGeneric, 0) ? new CredentialResult(CredentialStatus.Ok) : FromLastError();
        }

        /// <summary>
        /// Deletes every stream key this app stored, as when the app is reset (project data detailed design 6.1).
        /// Only this app's: the names start with its prefix. Ok when none is left, also when there was none.
        /// </summary>
        public CredentialResult RemoveAll()
        {
            if (!CredEnumerate(_prefix + "*", 0, out int count, out IntPtr list))
            {
                CredentialResult none = FromLastError();
                return none.Status == CredentialStatus.NotFound ? new CredentialResult(CredentialStatus.Ok) : none;
            }

            var names = new string[count];
            try
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = Marshal.ReadIntPtr(list, i * IntPtr.Size);
                    names[i] = Marshal.PtrToStructure<NativeCredential>(item).TargetName;
                }
            }
            finally
            {
                CredFree(list);
            }

            CredentialResult result = new CredentialResult(CredentialStatus.Ok);
            foreach (string name in names)
            {
                // The filter also matches by case; deleting checks the prefix itself, so nothing else is ever removed.
                if (name == null || !name.StartsWith(_prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!CredDelete(name, CredTypeGeneric, 0))
                {
                    CredentialResult failed = FromLastError();
                    if (failed.Status != CredentialStatus.NotFound)
                    {
                        result = failed;
                    }
                }
            }

            return result;
        }

        private static CredentialResult FromLastError()
        {
            int error = Marshal.GetLastWin32Error();
            return error == ErrorNotFound ? new CredentialResult(CredentialStatus.NotFound) : new CredentialResult(CredentialStatus.Failed, error);
        }

        // CREDENTIALW. LastWritten is two 32-bit fields because FILETIME is aligned to 4 bytes, not 8.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NativeCredential
        {
            public int Flags;
            public int Type;
            public string TargetName;
            public string Comment;
            public uint LastWrittenLow;
            public uint LastWrittenHigh;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredWrite(ref NativeCredential credential, int flags);

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredRead(string targetName, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredDelete(string targetName, int type, int flags);

        [DllImport("advapi32.dll", EntryPoint = "CredEnumerateW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredEnumerate(string filter, int flags, out int count, out IntPtr credentials);

        [DllImport("advapi32.dll", EntryPoint = "CredFree")]
        private static extern void CredFree(IntPtr buffer);
    }
}
