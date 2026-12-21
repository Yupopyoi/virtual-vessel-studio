using System.IO;

namespace VirtualVessel.ProjectData.DataRoot
{
    /// <summary>
    /// Names of files and folders kept under the Data Root. An ID or name that comes from a file, a setting, or a
    /// caller becomes part of a path only when it is a plain name, so it can never reach outside its folder.
    /// </summary>
    public static class FileNames
    {
        /// <summary>A file or folder name with no path in it: not empty, no separator or other invalid character, not "." or "..". Pure.</summary>
        public static bool IsPlainName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name != "." && name != "..";
        }
    }
}
