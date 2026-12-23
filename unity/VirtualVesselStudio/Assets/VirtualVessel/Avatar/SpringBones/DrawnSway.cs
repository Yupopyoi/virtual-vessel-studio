using System;
using System.Collections.Generic;
using UniGLTF.SpringBoneJobs.Blittables;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// The joints whose swing the user's tuning widens and rings, drawn so after the springs have run
    /// (<see cref="SwayWidening"/>) and put back before they run again. Keeps each joint's ringing swing from
    /// frame to frame. Main thread only.
    /// </summary>
    internal sealed class DrawnSway
    {
        // As for the springs, a longer frame counts as this, so a hitch does not throw a ring wide.
        private const float MaxDeltaTime = 1f / 20f;

        private readonly List<(Transform Joint, Quaternion Local)> _left = new List<(Transform, Quaternion)>();
        private (Transform Joint, SwayRest Resting, float Gain, float Ring)[] _joints = Array.Empty<(Transform, SwayRest, float, float)>();
        private (Vector3 Swing, Vector3 Velocity, bool Started)[] _rings = Array.Empty<(Vector3, Vector3, bool)>();

        /// <summary>
        /// The joints <paramref name="tuning"/> widens or rings the swing of (<see cref="SwayTuning.SwingOf"/>,
        /// <see cref="SwayTuning.RingOf"/>), in the order given, each with where it rests under its tuned values
        /// and how far it widens and rings. Each comes with the values its format gave, its part, its rest pose
        /// under its parent, and the direction to its tail in its own space. Pure.
        /// </summary>
        public static (Transform Joint, SwayRest Resting, float Gain, float Ring)[] JointsOf(
            IEnumerable<(Transform Joint, BlittableJointMutable Values, string Part, Quaternion RestLocal, Vector3 Axis)> joints, SwayTuning tuning)
        {
            var result = new List<(Transform, SwayRest, float, float)>();
            foreach ((Transform joint, BlittableJointMutable values, string part, Quaternion restLocal, Vector3 axis) in joints)
            {
                float gain = tuning.SwingOf(part);
                float ring = tuning.RingOf(part);
                if (gain > 1f || ring > 0f)
                {
                    BlittableJointMutable tuned = SpringBoneChains.Tuned(values, tuning.For(part));
                    result.Add((joint, new SwayRest(restLocal, axis, tuned.stiffnessForce, tuned.gravityPower, tuned.gravityDir), gain, ring));
                }
            }

            return result.ToArray();
        }

        /// <summary>Whether any joint is drawn.</summary>
        public bool Any => _joints.Length > 0;

        /// <summary>
        /// Draws <paramref name="joints"/> (<see cref="JointsOf"/>), each after its parent, from now; each
        /// one's ring starts again.
        /// </summary>
        public void Set((Transform Joint, SwayRest Resting, float Gain, float Ring)[] joints)
        {
            _joints = joints ?? Array.Empty<(Transform, SwayRest, float, float)>();
            _rings = new (Vector3, Vector3, bool)[_joints.Length];
        }

        /// <summary>Starts every ring again from where the springs leave its joint next, as for a model placed elsewhere.</summary>
        public void Reset()
        {
            Array.Clear(_rings, 0, _rings.Length);
        }

        /// <summary>Turns the joints <see cref="Draw"/> turned back to where the springs left them.</summary>
        public void Restore()
        {
            SwayWidening.Restore(_left);
        }

        /// <summary>
        /// Turns each joint as its swing, rung <paramref name="deltaTime"/> seconds on and widened, under its
        /// parent as drawn, and keeps where the springs left it for <see cref="Restore"/>. Once after each
        /// time the springs run.
        /// </summary>
        public void Draw(float deltaTime)
        {
            float step = Mathf.Clamp(deltaTime, 0f, MaxDeltaTime);
            for (int i = 0; i < _joints.Length; i++)
            {
                (Transform joint, SwayRest rest, float gain, float ring) = _joints[i];
                if (joint == null)
                {
                    continue;
                }

                _left.Add((joint, joint.localRotation));
                Quaternion parent = joint.parent != null ? joint.parent.rotation : Quaternion.identity;
                Vector3 swing = SwayWidening.SwingOf(joint.rotation, parent, rest);
                Vector3 shown = swing;
                if (ring > 0f)
                {
                    (Vector3 rung, Vector3 velocity, bool started) = _rings[i];
                    (rung, velocity) = started ? SwayWidening.Rung(rung, velocity, swing, step) : (swing, Vector3.zero);
                    _rings[i] = (rung, velocity, true);
                    shown = Vector3.LerpUnclamped(swing, rung, ring);
                }

                joint.rotation = SwayWidening.Shown(joint.rotation, parent, rest, shown, gain);
            }
        }
    }
}
