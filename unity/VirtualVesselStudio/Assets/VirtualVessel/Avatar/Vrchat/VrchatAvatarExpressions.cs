using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// <see cref="IAvatarExpressions"/> for a VRChat avatar (VRChat avatar import detailed design 6.8): the
    /// mouth and blink shapes the descriptor names, expression clips (guessed from their names, or chosen by
    /// the user), and the eyes turned by the descriptor's rotations or, without them, as Humanoid eyes.
    /// Main thread only.
    /// </summary>
    internal sealed class VrchatAvatarExpressions : IAvatarExpressions, IAvatarExpressionChoices
    {
        // Unity's blend shape weights run to 100.
        private const float UnityFull = 100f;

        // Unity's default muscle limits for Humanoid eyes, in degrees: in and out 20, up 15, down 10.
        private const float HumanoidYaw = 20f;
        private const float HumanoidUp = 15f;
        private const float HumanoidDown = 10f;

        private static readonly int s_expressionCount = Enum.GetValues(typeof(AvatarExpression)).Length;

        // The expressions tracking drives (ExpressionMapping), which the user chooses clips for.
        private static readonly AvatarExpression[] s_choosable =
        {
            AvatarExpression.Happy, AvatarExpression.Angry, AvatarExpression.Sad, AvatarExpression.Surprised,
        };

        private readonly float[] _weights = new float[s_expressionCount];
        private readonly Eyes _eyes;
        private readonly Speech _speech;
        private readonly Dictionary<string, ResolvedShape[]> _clips;
        private readonly Dictionary<AvatarExpression, string> _chosen;
        private readonly Dictionary<(SkinnedMeshRenderer, int), float> _prefabValues;

        // The shapes the expressions set, rebuilt when a clip is chosen; Apply reads them every frame.
        private SkinnedMeshRenderer[] _renderers = Array.Empty<SkinnedMeshRenderer>();
        private int[] _indices = Array.Empty<int>();
        private float[] _base = Array.Empty<float>();
        private int[][] _slots = new int[s_expressionCount][];
        private float[][] _targets = new float[s_expressionCount][];
        private float[] _values = Array.Empty<float>();

        private VrchatAvatarExpressions(
            Speech speech,
            Dictionary<string, ResolvedShape[]> clips,
            Dictionary<AvatarExpression, string> chosen,
            Dictionary<(SkinnedMeshRenderer, int), float> prefabValues,
            Eyes eyes)
        {
            _speech = speech;
            _clips = clips;
            _chosen = chosen;
            _prefabValues = prefabValues;
            _eyes = eyes;
            Clips = clips.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
            Rebuild();
        }

        public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

        public IReadOnlyList<AvatarExpression> Choosable => s_choosable;

        public IReadOnlyList<string> Clips { get; }

        /// <summary>For diagnostics: the clip each expression uses and how the eyes turn.</summary>
        internal string Summary
        {
            get
            {
                string eyeMode = _eyes.Left != null ? "descriptor eyes" : _eyes.Rig != null ? "Humanoid eyes" : "no eyes";
                string used = string.Join(", ", _chosen.Where(c => c.Value != null).Select(c => c.Key + " = " + c.Value));
                return $"mouth {_speech.MouthShapes} shapes on {_speech.MouthName}, blink {_speech.BlinkName}, {eyeMode}; " +
                    $"clips: {(used.Length > 0 ? used : "none")} of {Clips.Count}";
            }
        }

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

        public string ClipOf(AvatarExpression expression)
        {
            return _chosen.TryGetValue(expression, out string clip) ? clip : null;
        }

        public void SetClip(AvatarExpression expression, string clip)
        {
            if (Array.IndexOf(s_choosable, expression) < 0)
            {
                return;
            }

            string known = clip != null && _clips.ContainsKey(clip) ? clip : null;
            if (ClipOf(expression) == known)
            {
                return;
            }

            _chosen[expression] = known;
            Rebuild();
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
        /// The first clip of each expression's guesses (best first) that this model can show, for the
        /// expressions the user chooses for. Pure.
        /// </summary>
        internal static Dictionary<AvatarExpression, string> Guess(IEnumerable<string> clips)
        {
            var chosen = new Dictionary<AvatarExpression, string>();
            IReadOnlyDictionary<AvatarExpression, IReadOnlyList<string>> candidates = VrchatExpressionClips.Candidates(clips);
            foreach (AvatarExpression expression in s_choosable)
            {
                chosen[expression] = candidates.TryGetValue(expression, out IReadOnlyList<string> names) && names.Count > 0 ? names[0] : null;
            }

            return chosen;
        }

        /// <summary>
        /// Builds the expressions of a built avatar: <paramref name="objectsById"/> finds the model's objects
        /// by file ID, <paramref name="renderersByPath"/> by their path under the model's root (for clips).
        /// Clips that move none of this model's shapes (another avatar's in the same package) are left out;
        /// each expression starts with the clip guessed from the names.
        /// </summary>
        internal static VrchatAvatarExpressions Build(
            VrchatFaceSetup face,
            IReadOnlyList<ExpressionClip> clips,
            IReadOnlyDictionary<long, Component> objectsById,
            IReadOnlyDictionary<string, SkinnedMeshRenderer> renderersByPath,
            HumanoidRig rig)
        {
            // Every shape's value as the prefab gives it, read before anything writes them.
            var prefabValues = new Dictionary<(SkinnedMeshRenderer, int), float>();
            foreach (SkinnedMeshRenderer renderer in renderersByPath.Values)
            {
                for (int i = 0; renderer.sharedMesh != null && i < renderer.sharedMesh.blendShapeCount; i++)
                {
                    prefabValues[(renderer, i)] = renderer.GetBlendShapeWeight(i);
                }
            }

            var speech = new Speech();
            SkinnedMeshRenderer mouth = Renderer(objectsById, face.MouthMesh);
            foreach (KeyValuePair<AvatarExpression, string> vowel in face.MouthShapes)
            {
                int index = ShapeIndex(mouth, vowel.Value);
                if (index >= 0)
                {
                    speech.Shapes.Add(new ResolvedShape(vowel.Key, mouth, index, UnityFull));
                }
            }

            SkinnedMeshRenderer eyelids = Renderer(objectsById, face.EyelidMesh);
            if (eyelids != null && face.BlinkShape >= 0 && face.BlinkShape < eyelids.sharedMesh.blendShapeCount)
            {
                speech.Shapes.Add(new ResolvedShape(AvatarExpression.Blink, eyelids, face.BlinkShape, UnityFull));
            }

            foreach ((long mesh, int shape) in face.MoreBlinks)
            {
                SkinnedMeshRenderer more = Renderer(objectsById, mesh);
                if (more != null && shape >= 0 && shape < more.sharedMesh.blendShapeCount)
                {
                    speech.Shapes.Add(new ResolvedShape(AvatarExpression.Blink, more, shape, UnityFull));
                }
            }

            speech.MouthShapes = speech.Shapes.Count(s => s.Expression != AvatarExpression.Blink);
            speech.MouthName = mouth != null ? mouth.name : "none";
            speech.BlinkName = eyelids != null && face.BlinkShape >= 0 ? face.BlinkShape.ToString() : "none";

            var resolved = new Dictionary<string, ResolvedShape[]>(StringComparer.Ordinal);
            foreach (ExpressionClip clip in clips ?? Array.Empty<ExpressionClip>())
            {
                ResolvedShape[] shapes = clip.Shapes
                    .Select(s => (Renderer: RendererAt(renderersByPath, s.Path), Shape: s))
                    .Select(r => new ResolvedShape(default, r.Renderer, ShapeIndex(r.Renderer, r.Shape.Shape), r.Shape.Value))
                    .Where(r => r.Renderer != null && r.Index >= 0)
                    .ToArray();
                if (shapes.Length > 0 && !resolved.ContainsKey(clip.Name))
                {
                    resolved.Add(clip.Name, shapes);
                }
            }

            return new VrchatAvatarExpressions(speech, resolved, Guess(resolved.Keys), prefabValues, EyesOf(face, objectsById, rig));
        }

        /// <summary>
        /// Rebuilds the shapes from the mouth, the blink, and the chosen clips. Shapes no longer used go back
        /// to the prefab's value, as Apply stops writing them.
        /// </summary>
        private void Rebuild()
        {
            var table = new ShapeTable(s_expressionCount, _prefabValues);
            foreach (ResolvedShape shape in _speech.Shapes)
            {
                table.Add(shape.Expression, shape.Renderer, shape.Index, shape.Target);
            }

            foreach (KeyValuePair<AvatarExpression, string> choice in _chosen)
            {
                if (choice.Value != null && _clips.TryGetValue(choice.Value, out ResolvedShape[] shapes))
                {
                    foreach (ResolvedShape shape in shapes)
                    {
                        table.Add(choice.Key, shape.Renderer, shape.Index, shape.Target);
                    }
                }
            }

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && !table.Contains(_renderers[i], _indices[i]))
                {
                    _renderers[i].SetBlendShapeWeight(_indices[i], _base[i]);
                }
            }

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

        /// <summary>One shape an expression moves, found on the model, with its target (0 to 100).</summary>
        private readonly struct ResolvedShape
        {
            public ResolvedShape(AvatarExpression expression, SkinnedMeshRenderer renderer, int index, float target)
            {
                Expression = expression;
                Renderer = renderer;
                Index = index;
                Target = Mathf.Clamp(target, 0f, UnityFull);
            }

            public AvatarExpression Expression { get; }

            public SkinnedMeshRenderer Renderer { get; }

            public int Index { get; }

            public float Target { get; }
        }

        /// <summary>The mouth and blink shapes, which the user does not choose.</summary>
        private sealed class Speech
        {
            public List<ResolvedShape> Shapes { get; } = new List<ResolvedShape>();

            public int MouthShapes { get; set; }

            public string MouthName { get; set; }

            public string BlinkName { get; set; }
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
            private readonly IReadOnlyDictionary<(SkinnedMeshRenderer, int), float> _prefabValues;

            public ShapeTable(int expressions, IReadOnlyDictionary<(SkinnedMeshRenderer, int), float> prefabValues)
            {
                _prefabValues = prefabValues;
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

            public bool Contains(SkinnedMeshRenderer renderer, int index)
            {
                return _slotOf.ContainsKey((renderer, index));
            }

            public void Add(AvatarExpression expression, SkinnedMeshRenderer renderer, int index, float target)
            {
                if (!_slotOf.TryGetValue((renderer, index), out int slot))
                {
                    slot = Renderers.Count;
                    _slotOf.Add((renderer, index), slot);
                    Renderers.Add(renderer);
                    Indices.Add(index);
                    Base.Add(_prefabValues.TryGetValue((renderer, index), out float value) ? value : 0f);
                }

                Slots[(int)expression].Add(slot);
                Targets[(int)expression].Add(target);
            }
        }
    }
}
