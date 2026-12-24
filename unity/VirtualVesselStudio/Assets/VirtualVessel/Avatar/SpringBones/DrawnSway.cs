using System;
using System.Collections.Generic;
using System.Linq;
using UniGLTF.SpringBoneJobs.Blittables;
using UnityEngine;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// The chains whose swing the user's tuning widens and rings, each drawn turned at its first joint as a
    /// spring of its own swings it, thrown by the body's movement, after the springs have run
    /// (<see cref="SwayWidening"/>), and put back before they run again. The joints below keep their turn
    /// under it as the springs left it: each with a spring of its own, the second of the VRoid model tried
    /// would ring with the first at the same pace, and swing further each time. Keeps each chain's ringing
    /// swing from frame to frame. Main thread only.
    /// </summary>
    internal sealed class DrawnSway
    {
        // As for the springs, a longer frame counts as this, so a hitch does not throw a ring wide.
        private const float MaxDeltaTime = 1f / 20f;

        // Faster than a body moves (a dance moves a chest 3 m/s at most): a point that went further in a frame
        // was placed there, as a model moved to another spot or turned round at once, and throws nothing.
        private const float PlacedMetersPerSecond = 10f;

        private readonly List<(Transform Joint, Quaternion Local)> _left = new List<(Transform, Quaternion)>();
        private DrawnJoint[] _joints = Array.Empty<DrawnJoint>();
        private Ring[] _rings = Array.Empty<Ring>();

        /// <summary>
        /// The first joints of the chains <paramref name="tuning"/> widens or rings the swing of
        /// (<see cref="SwayTuning.SwingOf"/>, <see cref="SwayTuning.RingOf"/>), in the order given, each with
        /// where it rests under its tuned values, the lever to the end of its chain, and how far it widens and
        /// rings. Each joint comes with the values its format gave, its part, its rest pose under its parent,
        /// and the direction to its tail in its own space, as long as to the tail. A chain begins at a joint
        /// whose parent is no joint of its part. Pure.
        /// </summary>
        public static DrawnJoint[] JointsOf(
            IEnumerable<(Transform Joint, BlittableJointMutable Values, string Part, Quaternion RestLocal, Vector3 Axis)> joints, SwayTuning tuning)
        {
            var all = joints.Where(j => j.Joint != null).ToArray();
            var result = new List<DrawnJoint>();
            foreach ((Transform joint, BlittableJointMutable values, string part, Quaternion restLocal, Vector3 axis) in all)
            {
                float gain = tuning.SwingOf(part);
                float ring = tuning.RingOf(part);
                if ((gain <= 1f && ring <= 0f) || all.Any(j => j.Part == part && j.Joint == joint.parent))
                {
                    continue;
                }

                // Down the chain, each next joint hangs from the last.
                float lever = 0f;
                Transform at = joint;
                Vector3 toTail = axis;
                while (at != null)
                {
                    lever += toTail.magnitude;
                    Transform from = at;
                    (at, toTail) = all.Where(j => j.Part == part && j.Joint.parent == from).Select(j => (j.Joint, j.Axis)).FirstOrDefault();
                }

                BlittableJointMutable tuned = SpringBoneChains.Tuned(values, tuning.For(part));
                result.Add(new DrawnJoint(joint, new SwayRest(restLocal, axis, tuned.stiffnessForce, tuned.gravityPower, tuned.gravityDir), lever, gain, ring));
            }

            return result.ToArray();
        }

        /// <summary>Whether any joint is drawn.</summary>
        public bool Any => _joints.Length > 0;

        /// <summary>Draws <paramref name="joints"/> (<see cref="JointsOf"/>) from now; each one's ring starts again.</summary>
        public void Set(DrawnJoint[] joints)
        {
            _joints = joints ?? Array.Empty<DrawnJoint>();
            _rings = new Ring[_joints.Length];
        }

        /// <summary>Starts every ring again at rest, as for a model placed elsewhere.</summary>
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
        /// Rings each chain's swing on by <paramref name="deltaTime"/> seconds, thrown by how the end of its
        /// lever at rest moved since the last frames, and turns its first joint so, widened, under its parent as
        /// drawn; keeps where the springs left it for <see cref="Restore"/>. Once after each time the springs run.
        /// </summary>
        public void Draw(float deltaTime)
        {
            float step = Mathf.Min(deltaTime, MaxDeltaTime);
            for (int i = 0; i < _joints.Length; i++)
            {
                DrawnJoint drawn = _joints[i];
                Transform joint = drawn.Joint;
                if (joint == null)
                {
                    continue;
                }

                Quaternion parent = joint.parent != null ? joint.parent.rotation : Quaternion.identity;
                Vector3 resting = drawn.Resting.Direction(parent);
                if (resting == Vector3.zero)
                {
                    continue;
                }

                _left.Add((joint, joint.localRotation));
                _rings[i] = deltaTime > 0f ? _rings[i].Next(joint.position + (resting * drawn.Lever), resting, drawn.Lever, deltaTime, step) : _rings[i];
                float widening = SwayWidening.Widening(_rings[i].Envelope, drawn.Gain);
                joint.rotation = SwayWidening.Shown(joint.rotation, drawn.Resting.Axis, resting, _rings[i].Swing, widening, drawn.Share);
            }
        }

        // A chain's ringing swing (an axis in the world times degrees), how fast it moves, and how far it has
        // reached of late (SwayWidening.Envelope), with where the end of its lever rested last, how fast that
        // moved, and how many such points were read, up to two.
        private readonly struct Ring
        {
            private readonly Vector3 _point;
            private readonly Vector3 _pointVelocity;
            private readonly int _frames;

            private Ring(Vector3 swing, Vector3 velocity, float envelope, Vector3 point, Vector3 pointVelocity, int frames)
            {
                Swing = swing;
                Velocity = velocity;
                Envelope = envelope;
                _point = point;
                _pointVelocity = pointVelocity;
                _frames = frames;
            }

            public Vector3 Swing { get; }

            public Vector3 Velocity { get; }

            public float Envelope { get; }

            // The ring rung on, from the end of the lever now at point: thrown by its acceleration once two
            // frames have moved it since it was placed, kept across the direction it rests in, its reach
            // followed. A point placed elsewhere counts again from there; the ring goes on. Pure.
            public Ring Next(Vector3 point, Vector3 resting, float lever, float deltaTime, float step)
            {
                float placed = PlacedMetersPerSecond * deltaTime;
                int frames = _frames >= 1 && (point - _point).sqrMagnitude > placed * placed ? 0 : _frames;
                (Vector3 pointVelocity, Vector3 acceleration) = SwayWidening.Moved(_point, point, _pointVelocity, deltaTime);
                Vector3 thrown = frames >= 2 ? SwayWidening.Thrown(resting, acceleration, lever) : Vector3.zero;
                (Vector3 swing, Vector3 velocity) = SwayWidening.Rung(Swing, Velocity, thrown, step);
                swing = Vector3.ProjectOnPlane(swing, resting);
                velocity = Vector3.ProjectOnPlane(velocity, resting);
                return new Ring(
                    swing,
                    velocity,
                    SwayWidening.Envelope(Envelope, SwayWidening.Reach(swing, velocity), step),
                    point,
                    frames >= 1 ? pointVelocity : Vector3.zero,
                    Math.Min(frames + 1, 2));
            }
        }
    }

    /// <summary>
    /// The first joint of a chain drawn (<see cref="DrawnSway"/>): where it rests, how long its chain is to the
    /// end, how many times as wide it swings while small (<see cref="SwayWidening.Widening"/>), and how far it
    /// has gone from the springs' swing over to its own (<see cref="SwayTuning.RingOf"/>).
    /// </summary>
    internal readonly struct DrawnJoint
    {
        public DrawnJoint(Transform joint, SwayRest resting, float lever, float gain, float share)
        {
            Joint = joint;
            Resting = resting;
            Lever = lever;
            Gain = gain;
            Share = share;
        }

        public Transform Joint { get; }

        public SwayRest Resting { get; }

        /// <summary>From the joint to the end of its chain along each tail, in meters.</summary>
        public float Lever { get; }

        public float Gain { get; }

        public float Share { get; }
    }
}
