namespace VirtualVessel.Stage
{
    /// <summary>The Unity objects the stage creates.</summary>
    internal static class StageObjects
    {
        /// <summary>
        /// Destroys <paramref name="target"/> at the end of the frame while playing and at once in the Editor's
        /// edit mode (tests), where Destroy is not allowed; nothing for null.
        /// </summary>
        public static void Destroy(UnityEngine.Object target)
        {
            if (target == null)
            {
                return;
            }

            if (UnityEngine.Application.isPlaying)
            {
                UnityEngine.Object.Destroy(target);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
