using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// The standard expressions on an MMD model's morphs, and its gaze on the eye bones. The morphs are
    /// found by the names the PMX reader gives MMD's usual morphs (まばたき becomes "blink", あ "aa").
    /// Main thread only.
    /// </summary>
    internal sealed class MmdExpressions : IAvatarExpressions
    {
        /// <summary>How far the eye bones turn at the edge of their range, in degrees, on a model without a bone for both eyes.</summary>
        public const float LookYawDegrees = 12f;

        public const float LookPitchDegrees = 10f;

        /// <summary>
        /// How far the bone for both eyes (両目) turns at the edge of the range. MMD models pass only a share
        /// of it on to each eye (0.15 and 0.07 on the test models), chosen by the maker for where their eye
        /// bones sit; the motions that come with the test models turn it up to about 60 degrees.
        /// </summary>
        public const float BothEyesYawDegrees = 50f;

        public const float BothEyesPitchDegrees = 40f;

        // How far the bone for both eyes turns at the edge of the range on this model, degrees.
        private readonly float _bothYaw;
        private readonly float _bothPitch;

        // The names to try for each expression, the most exact first. MMD's ウィンク closes the left eye.
        private static readonly Dictionary<AvatarExpression, string[]> s_names = new Dictionary<AvatarExpression, string[]>
        {
            [AvatarExpression.Blink] = new[] { "blink" },
            // The PMX reader names each spelling apart (PMXRenameLists.json): ウィンク becomes "wink", ウインク "wink0",
            // the half-width ones "wink1" and "wink2". A model spelling ウインク had no eye of its own to close, so a
            // wink closed both (2026-12-30).
            [AvatarExpression.BlinkLeft] = new[]
            {
                "winkLeft", "winkLeft0", "winkLeft1", "winkLeft2", "leftWink", "leftWink0", "blinkLeft", "leftBlink",
                "wink", "wink0", "wink1", "wink2",
            },
            [AvatarExpression.BlinkRight] = new[]
            {
                "winkRight", "winkRight0", "winkRight1", "winkRight2", "rightWink", "rightWink0", "blinkRight", "rightBlink",
            },
            [AvatarExpression.Aa] = new[] { "aa" },
            [AvatarExpression.Ih] = new[] { "ih" },
            [AvatarExpression.Ou] = new[] { "ou" },
            [AvatarExpression.Ee] = new[] { "ee" },
            [AvatarExpression.Oh] = new[] { "oh" },
            [AvatarExpression.Happy] = new[] { "happy" },
            [AvatarExpression.Angry] = new[] { "angry" },
            [AvatarExpression.Sad] = new[] { "sad" },
            [AvatarExpression.Relaxed] = new[] { "relaxed" },
            [AvatarExpression.Surprised] = new[] { "surprised" },
        };

        private readonly List<(SkinnedMeshRenderer Renderer, int Index)>[] _shapes;
        private readonly float[] _weights;
        private readonly Eye _head;
        private readonly Eye _leftEye;
        private readonly Eye _rightEye;
        private readonly Eye _bothEyes;
        private float _yaw;
        private float _pitch;

        private MmdExpressions(List<(SkinnedMeshRenderer, int)>[] shapes, Eye head, Eye leftEye, Eye rightEye, Eye bothEyes, float bothEyesShare)
        {
            _bothYaw = BothEyesTurn(LookYawDegrees, BothEyesYawDegrees, bothEyesShare);
            _bothPitch = BothEyesTurn(LookPitchDegrees, BothEyesPitchDegrees, bothEyesShare);
            _shapes = shapes;
            _weights = new float[shapes.Length];
            _head = head;
            _leftEye = leftEye;
            _rightEye = rightEye;
            _bothEyes = bothEyes;
        }

        public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

        /// <param name="root">The model's root, which the bones' rest rotations are taken in.</param>
        /// <param name="head">The head bone, or null; the eyes turn only with it and both eyes.</param>
        /// <param name="bothEyes">The bone both eyes take a share of their turn from (両目), or null.</param>
        /// <param name="bothEyesShare">The share of that bone's turn the eyes take (the PMX bones' rotation grant), 0 for unknown.</param>
        public static MmdExpressions Build(
            IEnumerable<SkinnedMeshRenderer> renderers, Transform root, Transform head, Transform leftEye, Transform rightEye, Transform bothEyes, float bothEyesShare = 0f)
        {
            bool eyes = root != null && head != null && leftEye != null && rightEye != null;
            Quaternion inverseRoot = root != null ? Quaternion.Inverse(root.rotation) : Quaternion.identity;
            Eye At(Transform bone) => eyes ? new Eye(bone, inverseRoot * bone.rotation) : default;

            List<SkinnedMeshRenderer> list = renderers.Where(r => r != null && r.sharedMesh != null).ToList();
            int count = Enum.GetValues(typeof(AvatarExpression)).Length;
            var shapes = new List<(SkinnedMeshRenderer, int)>[count];
            for (int i = 0; i < count; i++)
            {
                shapes[i] = new List<(SkinnedMeshRenderer, int)>();
                if (!s_names.TryGetValue((AvatarExpression)i, out string[] names))
                {
                    continue;
                }

                foreach (SkinnedMeshRenderer renderer in list)
                {
                    int index = FirstShape(ShapeNames(renderer.sharedMesh), names);
                    if (index >= 0)
                    {
                        shapes[i].Add((renderer, index));
                    }
                }
            }

            return new MmdExpressions(shapes, At(head), At(leftEye), At(rightEye), bothEyes != null ? At(bothEyes) : default, bothEyesShare);
        }

        /// <summary>
        /// How far the bone for both eyes turns at the edge of the range, degrees: <paramref name="most"/>, or less
        /// on a model whose eyes take so large a share of it that the eyes would turn past
        /// <paramref name="eyeDegrees"/>. A model that gives the eyes the bone's whole turn looked far to the
        /// side at full gaze (2026-12-30). An unknown share keeps <paramref name="most"/>. Pure.
        /// </summary>
        public static float BothEyesTurn(float eyeDegrees, float most, float share)
        {
            return share > 0f ? Mathf.Min(most, eyeDegrees / share) : most;
        }

        /// <summary>
        /// An eye's world rotation for <paramref name="look"/>, which is taken in the head's space: the head's
        /// rotation away from its rest, then the look, on the eye's rest rotation (rests in the root's space).
        /// Pure.
        /// </summary>
        public static Quaternion EyeRotation(Quaternion head, Quaternion headRest, Quaternion look, Quaternion eyeRest)
        {
            return head * Quaternion.Inverse(headRest) * look * eyeRest;
        }

        /// <summary>The morph names tried for <paramref name="expression"/>, the most exact first; none for one not looked for.</summary>
        public static IReadOnlyList<string> NamesOf(AvatarExpression expression)
        {
            return s_names.TryGetValue(expression, out string[] names) ? names : Array.Empty<string>();
        }

        /// <summary>The index in <paramref name="shapeNames"/> of the first of <paramref name="wanted"/> found, any case; -1 for none. Pure.</summary>
        public static int FirstShape(IReadOnlyList<string> shapeNames, IReadOnlyList<string> wanted)
        {
            foreach (string name in wanted)
            {
                for (int i = 0; i < shapeNames.Count; i++)
                {
                    if (string.Equals(shapeNames[i], name, StringComparison.OrdinalIgnoreCase))
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        public bool Has(AvatarExpression expression)
        {
            int i = (int)expression;
            return i >= 0 && i < _shapes.Length && _shapes[i].Count > 0;
        }

        public void SetWeight(AvatarExpression expression, float weight)
        {
            int i = (int)expression;
            if (i >= 0 && i < _weights.Length)
            {
                _weights[i] = Mathf.Clamp01(weight);
            }
        }

        public void SetLook(float yaw, float pitch)
        {
            _yaw = Mathf.Clamp(yaw, -1f, 1f);
            _pitch = Mathf.Clamp(pitch, -1f, 1f);
        }

        /// <summary>
        /// Turns the eyes for the gaze, after the rig has posed the head. The gaze is taken from the head: a
        /// rig rotation is in the root's space, which would keep the eyes still while the head turns, sliding
        /// the irises across the face. With a bone for both eyes, that bone turns, as MMD motions do, and the
        /// reader's runtime gives each eye the model's share of it.
        /// </summary>
        public void ApplyLook()
        {
            if (_head.Bone == null || _leftEye.Bone == null || _rightEye.Bone == null)
            {
                return;
            }

            Quaternion head = _head.Bone.rotation;
            Quaternion eyesLook = Quaternion.identity;
            if (_bothEyes.Bone != null)
            {
                Quaternion bothLook = Quaternion.Euler(-_pitch * _bothPitch, _yaw * _bothYaw, 0f);
                _bothEyes.Bone.rotation = EyeRotation(head, _head.Rest, bothLook, _bothEyes.Rest);
            }
            else
            {
                eyesLook = Quaternion.Euler(-_pitch * LookPitchDegrees, _yaw * LookYawDegrees, 0f);
            }

            // The eyes are set every frame even when the bone for both eyes turns them: the runtime starts
            // its solve from the bones' current rotations, so a share left on them from the last frame
            // would add up.
            _leftEye.Bone.rotation = EyeRotation(head, _head.Rest, eyesLook, _leftEye.Rest);
            _rightEye.Bone.rotation = EyeRotation(head, _head.Rest, eyesLook, _rightEye.Rest);
        }

        /// <summary>Sets the morphs; expressions that share a morph add up.</summary>
        public void Apply()
        {
            for (int i = 0; i < _shapes.Length; i++)
            {
                foreach ((SkinnedMeshRenderer renderer, int index) in _shapes[i])
                {
                    if (renderer != null)
                    {
                        renderer.SetBlendShapeWeight(index, 0f);
                    }
                }
            }

            for (int i = 0; i < _shapes.Length; i++)
            {
                if (_weights[i] <= 0f)
                {
                    continue;
                }

                foreach ((SkinnedMeshRenderer renderer, int index) in _shapes[i])
                {
                    if (renderer != null)
                    {
                        float now = renderer.GetBlendShapeWeight(index);
                        renderer.SetBlendShapeWeight(index, Mathf.Min(100f, now + (_weights[i] * 100f)));
                    }
                }
            }
        }

        private static string[] ShapeNames(Mesh mesh)
        {
            var names = new string[mesh.blendShapeCount];
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = mesh.GetBlendShapeName(i);
            }

            return names;
        }

        /// <summary>A bone and its rotation in the root's space at rest.</summary>
        private readonly struct Eye
        {
            public Eye(Transform bone, Quaternion rest)
            {
                Bone = bone;
                Rest = rest;
            }

            public Transform Bone { get; }

            public Quaternion Rest { get; }
        }
    }
}
