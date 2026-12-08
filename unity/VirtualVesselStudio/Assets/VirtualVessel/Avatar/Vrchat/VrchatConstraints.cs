using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// An avatar's Unity rotation constraints (VRChat avatar import detailed design 6.14), applied by this
    /// application each frame after the pose and the face and before secondary motion (avatar detailed design
    /// 8.3), as the loader builds no Unity constraint components. Main thread only.
    /// </summary>
    internal sealed class VrchatConstraints
    {
        private readonly Constraint[] _constraints;

        private VrchatConstraints(Constraint[] constraints)
        {
            _constraints = constraints;
        }

        public int Count => _constraints.Length;

        /// <summary>Turns each constrained object; earlier constraints first, as their sources may be constrained too.</summary>
        public void Apply()
        {
            foreach (Constraint c in _constraints)
            {
                for (int i = 0; i < c.Sources.Length; i++)
                {
                    c.SourceRotations[i] = c.Sources[i] != null ? c.Sources[i].rotation : Quaternion.identity;
                }

                Quaternion parent = c.Target.parent != null ? c.Target.parent.rotation : Quaternion.identity;
                c.Target.localRotation = Rotate(parent, c.SourceRotations, c.Weights, c.Setup);
            }
        }

        /// <summary>
        /// The constrained object's local rotation, as Unity's RotationConstraint gives it: the sources' world
        /// rotations blended by their weights, in the parent's space, turned by the offset; each axis not
        /// affected takes its angle at rest; and the whole moves from the rotation at rest by the constraint's
        /// weight. Angles are Unity's Euler angles. Reads <paramref name="sourceRotations"/> and changes nothing. Pure.
        /// </summary>
        internal static Quaternion Rotate(Quaternion parent, Quaternion[] sourceRotations, float[] weights, RotationConstraintSetup setup)
        {
            Quaternion blended = Blend(sourceRotations, weights);
            Quaternion local = Quaternion.Inverse(parent) * blended * Quaternion.Euler(setup.RotationOffset);
            Vector3 angles = local.eulerAngles;
            Vector3 rest = setup.RotationAtRest;
            var constrained = Quaternion.Euler(
                setup.AffectX ? angles.x : rest.x,
                setup.AffectY ? angles.y : rest.y,
                setup.AffectZ ? angles.z : rest.z);
            return Quaternion.Slerp(Quaternion.Euler(rest), constrained, Mathf.Clamp01(setup.Weight));
        }

        /// <summary>The weighted blend of rotations: each slerped in by its share of the weight so far. Pure.</summary>
        internal static Quaternion Blend(Quaternion[] rotations, float[] weights)
        {
            Quaternion result = Quaternion.identity;
            float total = 0f;
            for (int i = 0; i < rotations.Length; i++)
            {
                float weight = Mathf.Max(0f, weights[i]);
                if (weight <= 0f)
                {
                    continue;
                }

                total += weight;
                result = total == weight ? rotations[i] : Quaternion.Slerp(result, rotations[i], weight / total);
            }

            return result;
        }

        /// <summary>Builds the constraints of <paramref name="setup"/>; one whose target is missing is left out.</summary>
        internal static VrchatConstraints Build(VrchatMotionSetup setup, Func<SpringObject, Transform> find)
        {
            return Build(new[] { (setup, find) });
        }

        /// <summary>
        /// Builds the constraints of several setups, each with how it finds its objects: the avatar's and its
        /// worn outfits' (avatar outfits detailed design 7).
        /// </summary>
        internal static VrchatConstraints Build(IReadOnlyList<(VrchatMotionSetup Setup, Func<SpringObject, Transform> Find)> parts)
        {
            var constraints = new List<Constraint>();
            foreach ((VrchatMotionSetup setup, Func<SpringObject, Transform> find) in parts)
            {
                Add(constraints, setup, find);
            }

            return new VrchatConstraints(constraints.ToArray());
        }

        private static void Add(List<Constraint> constraints, VrchatMotionSetup setup, Func<SpringObject, Transform> find)
        {
            foreach (RotationConstraintSetup c in setup.RotationConstraints)
            {
                Transform target = find(c.Target);
                if (target == null)
                {
                    continue;
                }

                var sources = new Transform[c.Sources.Count];
                var weights = new float[c.Sources.Count];
                for (int i = 0; i < sources.Length; i++)
                {
                    sources[i] = find(c.Sources[i].Source);
                    weights[i] = sources[i] != null ? c.Sources[i].Weight : 0f;
                }

                constraints.Add(new Constraint
                {
                    Target = target,
                    Sources = sources,
                    Weights = weights,
                    SourceRotations = new Quaternion[sources.Length],
                    Setup = c,
                });
            }
        }

        private sealed class Constraint
        {
            public Transform Target;
            public Transform[] Sources;
            public float[] Weights;

            // Filled each frame; kept so Apply does not allocate.
            public Quaternion[] SourceRotations;
            public RotationConstraintSetup Setup;
        }
    }
}
