using UnityEngine;
using VirtualVessel.Avatar.SpringBones;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// Runs an MMD model's SpringBones once a frame after Unity MMD Tools has solved inherited rotation and
    /// IK (its runtime runs at execution order 10000 in LateUpdate), so the chains hang from the bones as
    /// they are shown. The model owns and disposes the SpringBones.
    /// </summary>
    [DefaultExecutionOrder(10001)]
    internal sealed class MmdSpringBoneDriver : MonoBehaviour
    {
        private SpringBoneChains _springs;

        public void Drive(SpringBoneChains springs)
        {
            _springs = springs;
        }

        private void LateUpdate()
        {
            _springs?.Process(Time.deltaTime);
        }
    }
}
