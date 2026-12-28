using UnityEngine;

namespace VirtualVessel.Avatar.Vrm
{
    /// <summary>
    /// Draws a VRM model's swing widened and ringing (<see cref="SpringBones.DrawnSway"/>) once a frame after
    /// UniVRM's spring service has moved the joints: while playing, UniVRM runs every model's springs there in
    /// LateUpdate at execution order 11010, after <see cref="VrmAvatarModel.Apply"/>, and overwrites what
    /// came before. The model owns this and is destroyed with it.
    /// </summary>
    [DefaultExecutionOrder(11011)]
    internal sealed class VrmSwayWidener : MonoBehaviour
    {
        private VrmAvatarModel _model;

        public void Drive(VrmAvatarModel model)
        {
            _model = model;
        }

        private void LateUpdate()
        {
            _model?.WidenSway();
        }
    }
}
