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
        /// <summary>
        /// How far the eyes turn at the edge of their range, in degrees. MMD eyes are textures close to the
        /// face's surface, so a few degrees already moves the iris far; at 12 the iris reached the corner of
        /// the eye on a test model.
        /// </summary>
        public const float LookYawDegrees = 6f;

        public const float LookPitchDegrees = 5f;

        // The names to try for each expression, the most exact first. MMD's ウィンク closes the left eye.
        private static readonly Dictionary<AvatarExpression, string[]> s_names = new Dictionary<AvatarExpression, string[]>
        {
            [AvatarExpression.Blink] = new[] { "blink" },
            [AvatarExpression.BlinkLeft] = new[] { "winkLeft", "leftWink", "blinkLeft", "leftBlink", "wink" },
            [AvatarExpression.BlinkRight] = new[] { "winkRight", "rightWink", "blinkRight", "rightBlink" },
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
        private float _yaw;
        private float _pitch;

        private MmdExpressions(List<(SkinnedMeshRenderer, int)>[] shapes)
        {
            _shapes = shapes;
            _weights = new float[shapes.Length];
        }

        public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

        /// <summary>For diagnostics: the expressions found, by name.</summary>
        public string Summary => string.Join(", ", Enum.GetValues(typeof(AvatarExpression)).Cast<AvatarExpression>().Where(Has));

        public static MmdExpressions Build(IEnumerable<SkinnedMeshRenderer> renderers)
        {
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

            return new MmdExpressions(shapes);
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

        /// <summary>Turns the eyes for the gaze; before the rig applies the pose.</summary>
        public void ApplyLook(IAvatarRig rig)
        {
            Quaternion look = Quaternion.Euler(-_pitch * LookPitchDegrees, _yaw * LookYawDegrees, 0f);
            rig.SetRotation(AvatarBone.LeftEye, look);
            rig.SetRotation(AvatarBone.RightEye, look);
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
    }
}
