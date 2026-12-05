using UnityEngine;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// Puts back the application's frame rate after the PMX reader's runtime sets 60 fps in its Start. Runs
    /// after it (that runtime's order is 10000) and then removes itself.
    /// </summary>
    [DefaultExecutionOrder(10001)]
    internal sealed class MmdFrameRateGuard : MonoBehaviour
    {
        private int _frameRate;

        public void Keep(int frameRate)
        {
            _frameRate = frameRate;
        }

        private void Start()
        {
            UnityEngine.Application.targetFrameRate = _frameRate;
            Destroy(this);
        }
    }
}
