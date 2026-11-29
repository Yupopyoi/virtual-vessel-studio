using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// <see cref="IAvatarExpressions"/> for a VRChat avatar (VRChat avatar import detailed design 6.8): the
    /// mouth and blink shapes the descriptor names, expression clips guessed from their names, and the eyes
    /// turned by the descriptor's rotations or, without them, as Humanoid eyes. Main thread only.
    /// </summary>
    internal sealed class VrchatAvatarExpressions : IAvatarExpressions
    {
        // Unity's blend shape weights run to 100.
        private const float UnityFull = 100f;

        // Unity's default muscle limits for Humanoid eyes, in degrees: in and out 20, up 15, down 10.
        private const float HumanoidYaw = 20f;
        private const float HumanoidUp = 15f;
        private const float HumanoidDown = 10f;

        private static readonly int s_expressionCount = Enum.GetValues(typeof(AvatarExpression)).Length;

        private readonly SkinnedMeshRenderer[] _renderers;
        private readonly int[] _indices;
        private readonly float[] _base;
        private readonly int[][] _slots;
        private readonly float[][] _targets;
        private readonly float[] _weights = new float[s_expressionCount];
        private readonly float[] _values;
        private readonly Eyes _eyes;

        private VrchatAvatarExpressions(ShapeTable table, Eyes eyes, string summary)
        {
            Summary = summary;
            _renderers = table.Renderers.ToArray();
            _indices = table.Indices.ToArray();
            _base = table.Base.ToArray();
            _slots = new int[s_expressionCount][];
            _targets = new float[s_expressionCount][];
            for (int i = 0; i < s_expressionCount; i++)
            {
                _slots[i] = table.Slots[i].ToArray();
                _targets[i] = table.Targets[i].ToArray();
            }

            _values = new float[_renderers.Length];
            _eyes = eyes;
        }

        public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

        /// <summary>For diagnostics: the clip each expression uses and how the eyes turn.</summary>
        internal string Summary { get; }

        public bool Has(AvatarExpression expression)
        {
            return _slots[(int)expression].Length > 0;
        }

        public void SetWeight(AvatarExpression expression, float weight)
        {
            _weights[(int)expression] = Mathf.Clamp01(weight);
        }

        public void SetLook(float yaw, float pitch)
        {
            _eyes.Yaw = Mathf.Clamp(yaw, -1f, 1f);
            _eyes.Pitch = Mathf.Clamp(pitch, -1f, 1f);
            if (_eyes.Rig != null)
            {
                // Humanoid eyes go through the rig, which applies them with the pose.
                Quaternion look = HumanoidLook(_eyes.Yaw, _eyes.Pitch);
                _eyes.Rig.SetRotation(AvatarBone.LeftEye, look);
                _eyes.Rig.SetRotation(AvatarBone.RightEye, look);
            }
        }

        /// <summary>Writes the face shapes and the descriptor's eyes; called after the rig is applied.</summary>
        public void Apply()
        {
            Mix(_base, _slots, _targets, _weights, _values);
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                {
                    _renderers[i].SetBlendShapeWeight(_indices[i], _values[i]);
                }
            }

            if (_eyes.Left != null)
            {
                _eyes.Left.localRotation = Look(_eyes.LeftLook, _eyes.Yaw, _eyes.Pitch);
            }

            if (_eyes.Right != null)
            {
                _eyes.Right.localRotation = Look(_eyes.RightLook, _eyes.Yaw, _eyes.Pitch);
            }
        }

        /// <summary>
        /// Each shape's value: its value in the prefab, moved toward each expression's target by that
        /// expression's weight, within 0 to 100. Moving from the prefab's value keeps a clip that also sets
        /// shapes it does not change from undoing other expressions. Writes into <paramref name="result"/>,
        /// which the caller owns: this runs every frame and must not allocate (CLAUDE.md 15.1, 23).
        /// </summary>
        internal static void Mix(float[] baseValues, int[][] slots, float[][] targets, float[] weights, float[] result)
        {
            Array.Copy(baseValues, result, baseValues.Length);
            for (int e = 0; e < slots.Length; e++)
            {
                float weight = weights[e];
                if (weight <= 0f)
                {
                    continue;
                }

                int[] expressionSlots = slots[e];
                float[] expressionTargets = targets[e];
                for (int j = 0; j < expressionSlots.Length; j++)
                {
                    int slot = expressionSlots[j];
                    result[slot] += weight * (expressionTargets[j] - baseValues[slot]);
                }
            }

            for (int i = 0; i < result.Length; i++)
            {
                result[i] = Mathf.Clamp(result[i], 0f, UnityFull);
            }
        }

        /// <summary>
        /// An eye's local rotation for a look share: from straight toward the side by |yaw|, then turned up
        /// or down by |pitch| as the descriptor's up or down differs from straight. Positive yaw is the
        /// avatar's right, positive pitch up. Pure.
        /// </summary>
        internal static Quaternion Look(EyeLook look, float yaw, float pitch)
        {
            Quaternion side = yaw >= 0f
                ? Quaternion.Slerp(look.Straight, look.Right, yaw)
                : Quaternion.Slerp(look.Straight, look.Left, -yaw);
            Quaternion vertical = Quaternion.Inverse(look.Straight) * (pitch >= 0f ? look.Up : look.Down);
            return side * Quaternion.Slerp(Quaternion.identity, vertical, Mathf.Abs(pitch));
        }

        /// <summary>
        /// A Humanoid eye's rotation from the reference pose, in the avatar's space (+Y up, +X the avatar's
        /// right, facing +Z), within Unity's default eye limits. Pure.
        /// </summary>
        internal static Quaternion HumanoidLook(float yaw, float pitch)
        {
            float up = pitch * (pitch >= 0f ? HumanoidUp : HumanoidDown);
            return Quaternion.AngleAxis(yaw * HumanoidYaw, Vector3.up) * Quaternion.AngleAxis(-up, Vector3.right);
        }

        /// <summary>
        /// Builds the expressions of a built avatar: <paramref name="objectsById"/> finds the model's objects
        /// by file ID, <paramref name="renderersByPath"/> by their path under the model's root (for clips).
        /// Shapes the model lacks are left out, so an expression may end up with none (<see cref="Has"/> false).
        /// </summary>
        internal static VrchatAvatarExpressions Build(
            VrchatFaceSetup face,
            IReadOnlyDictionary<AvatarExpression, IReadOnlyList<ExpressionClip>> clips,
            IReadOnlyDictionary<long, Component> objectsById,
            IReadOnlyDictionary<string, SkinnedMeshRenderer> renderersByPath,
            HumanoidRig rig)
        {
            var table = new ShapeTable(s_expressionCount);
            var used = new List<string>();
            SkinnedMeshRenderer mouth = Renderer(objectsById, face.MouthMesh);
            foreach (KeyValuePair<AvatarExpression, string> vowel in face.MouthShapes)
            {
                table.Add(vowel.Key, mouth, ShapeIndex(mouth, vowel.Value), UnityFull);
            }

            SkinnedMeshRenderer eyelids = Renderer(objectsById, face.EyelidMesh);
            if (eyelids != null && face.BlinkShape >= 0 && face.BlinkShape < eyelids.sharedMesh.blendShapeCount)
            {
                table.Add(AvatarExpression.Blink, eyelids, face.BlinkShape, UnityFull);
            }

            foreach (KeyValuePair<AvatarExpression, IReadOnlyList<ExpressionClip>> candidates in clips ?? new Dictionary<AvatarExpression, IReadOnlyList<ExpressionClip>>())
            {
                // The best clip that sets at least one shape of this model; clips for other avatars of the
                // package name objects this one does not have.
                foreach (ExpressionClip clip in candidates.Value)
                {
                    int added = 0;
                    foreach (ClipShape shape in clip.Shapes)
                    {
                        SkinnedMeshRenderer renderer = RendererAt(renderersByPath, shape.Path);
                        added += table.Add(candidates.Key, renderer, ShapeIndex(renderer, shape.Shape), shape.Value) ? 1 : 0;
                    }

                    if (added > 0)
                    {
                        used.Add(candidates.Key + " = " + clip.Name);
                        break;
                    }
                }
            }

            Eyes eyes = EyesOf(face, objectsById, rig);
            string eyeMode = eyes.Left != null ? "descriptor eyes" : eyes.Rig != null ? "Humanoid eyes" : "no eyes";
            string summary = $"mouth {face.MouthShapes.Count} shapes on {(mouth != null ? mouth.name : "none")}, blink {(eyelids != null && face.BlinkShape >= 0 ? face.BlinkShape.ToString() : "none")}, {eyeMode}; clips: {(used.Count > 0 ? string.Join(", ", used) : "none")}";
            return new VrchatAvatarExpressions(table, eyes, summary);
        }

        private static Eyes EyesOf(VrchatFaceSetup face, IReadOnlyDictionary<long, Component> objectsById, HumanoidRig rig)
        {
            Transform left = objectsById.TryGetValue(face.LeftEye, out Component l) && face.LeftEye != 0 ? l.transform : null;
            Transform right = objectsById.TryGetValue(face.RightEye, out Component r) && face.RightEye != 0 ? r.transform : null;
            if (left != null && right != null && !(face.LeftLook.IsStill && face.RightLook.IsStill))
            {
                return new Eyes { Left = left, Right = right, LeftLook = face.LeftLook, RightLook = face.RightLook };
            }

            // Without the descriptor's eye rotations, VRChat moves the Humanoid eyes itself.
            return rig != null && rig.Has(AvatarBone.LeftEye) && rig.Has(AvatarBone.RightEye) ? new Eyes { Rig = rig } : new Eyes();
        }

        private static SkinnedMeshRenderer Renderer(IReadOnlyDictionary<long, Component> objectsById, long fileId)
        {
            return fileId != 0 && objectsById.TryGetValue(fileId, out Component component) && component != null
                ? component.GetComponent<SkinnedMeshRenderer>()
                : null;
        }

        /// <summary>
        /// The renderer at a clip's path. Clips are relative to the avatar's root object; when the model sits
        /// under it, the path starts with the model's own name, which is dropped.
        /// </summary>
        private static SkinnedMeshRenderer RendererAt(IReadOnlyDictionary<string, SkinnedMeshRenderer> renderersByPath, string path)
        {
            if (path == null)
            {
                return null;
            }

            if (renderersByPath.TryGetValue(path, out SkinnedMeshRenderer renderer))
            {
                return renderer;
            }

            int slash = path.IndexOf('/');
            return slash > 0 && renderersByPath.TryGetValue(path.Substring(slash + 1), out renderer) ? renderer : null;
        }

        private static int ShapeIndex(SkinnedMeshRenderer renderer, string name)
        {
            return renderer != null && renderer.sharedMesh != null && name != null ? renderer.sharedMesh.GetBlendShapeIndex(name) : -1;
        }

        private sealed class Eyes
        {
            public Transform Left;
            public Transform Right;
            public EyeLook LeftLook;
            public EyeLook RightLook;
            public HumanoidRig Rig;
            public float Yaw;
            public float Pitch;
        }

        /// <summary>The shapes the expressions set, each once, and each expression's targets.</summary>
        private sealed class ShapeTable
        {
            private readonly Dictionary<(SkinnedMeshRenderer, int), int> _slotOf = new Dictionary<(SkinnedMeshRenderer, int), int>();

            public ShapeTable(int expressions)
            {
                Slots = new List<int>[expressions];
                Targets = new List<float>[expressions];
                for (int i = 0; i < expressions; i++)
                {
                    Slots[i] = new List<int>();
                    Targets[i] = new List<float>();
                }
            }

            public List<SkinnedMeshRenderer> Renderers { get; } = new List<SkinnedMeshRenderer>();

            public List<int> Indices { get; } = new List<int>();

            public List<float> Base { get; } = new List<float>();

            public List<int>[] Slots { get; }

            public List<float>[] Targets { get; }

            public bool Add(AvatarExpression expression, SkinnedMeshRenderer renderer, int index, float target)
            {
                if (renderer == null || index < 0)
                {
                    return false;
                }

                if (!_slotOf.TryGetValue((renderer, index), out int slot))
                {
                    slot = Renderers.Count;
                    _slotOf.Add((renderer, index), slot);
                    Renderers.Add(renderer);
                    Indices.Add(index);

                    // The value the prefab gives, read after its changes are applied.
                    Base.Add(renderer.GetBlendShapeWeight(index));
                }

                Slots[(int)expression].Add(slot);
                Targets[(int)expression].Add(Mathf.Clamp(target, 0f, UnityFull));
                return true;
            }
        }
    }
}
