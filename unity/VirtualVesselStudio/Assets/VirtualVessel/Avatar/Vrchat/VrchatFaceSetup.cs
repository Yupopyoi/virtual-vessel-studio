using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// One eye's local rotations for looking straight and to each side, as set in the avatar descriptor
    /// (VRChat avatar import detailed design 6.8). Right and left are the avatar's own.
    /// </summary>
    public readonly struct EyeLook
    {
        public EyeLook(Quaternion straight, Quaternion up, Quaternion down, Quaternion left, Quaternion right)
        {
            Straight = straight;
            Up = up;
            Down = down;
            Left = left;
            Right = right;
        }

        public Quaternion Straight { get; }

        public Quaternion Up { get; }

        public Quaternion Down { get; }

        public Quaternion Left { get; }

        public Quaternion Right { get; }

        /// <summary>True when every direction is the same rotation, so the eyes would not move.</summary>
        public bool IsStill => Straight == Up && Straight == Down && Straight == Left && Straight == Right;
    }

    /// <summary>
    /// What moves the face, by the file IDs of the model's objects (VRChat avatar import detailed design
    /// 6.4, 6.8): the mouth and blink shapes and their meshes, and the eye bones with their rotations.
    /// The IDs are looked up in the built model, so they hold even where the .meta's skeleton is stale.
    /// </summary>
    public sealed class VrchatFaceSetup
    {
        public VrchatFaceSetup(
            long mouthMesh,
            IReadOnlyDictionary<AvatarExpression, string> mouthShapes,
            long eyelidMesh,
            int blinkShape,
            long leftEye,
            long rightEye,
            EyeLook leftLook,
            EyeLook rightLook,
            IReadOnlyList<(long Mesh, int Shape)> moreBlinks = null)
        {
            MouthMesh = mouthMesh;
            MouthShapes = mouthShapes;
            EyelidMesh = eyelidMesh;
            BlinkShape = blinkShape;
            LeftEye = leftEye;
            RightEye = rightEye;
            LeftLook = leftLook;
            RightLook = rightLook;
            MoreBlinks = moreBlinks ?? Array.Empty<(long Mesh, int Shape)>();
        }

        /// <summary>The file ID of the mouth's SkinnedMeshRenderer in the model, or 0.</summary>
        public long MouthMesh { get; }

        /// <summary>BlendShape names of the vowels (Aa, Ih, Ou, Ee, Oh) on the mouth mesh.</summary>
        public IReadOnlyDictionary<AvatarExpression, string> MouthShapes { get; }

        /// <summary>The file ID of the eyelids' SkinnedMeshRenderer in the model, or 0.</summary>
        public long EyelidMesh { get; }

        /// <summary>The BlendShape index that closes both eyes, or -1.</summary>
        public int BlinkShape { get; }

        /// <summary>The file IDs of the descriptor's own eye bones in the model, or 0 for the Humanoid eyes.</summary>
        public long LeftEye { get; }

        public long RightEye { get; }

        public EyeLook LeftLook { get; }

        public EyeLook RightLook { get; }

        /// <summary>
        /// Other meshes that close with the blink, by file ID, with their shape: a model's eyelashes when the face
        /// is guessed from names (<see cref="FaceShapeGuess"/>); none for a descriptor, which names one mesh.
        /// </summary>
        public IReadOnlyList<(long Mesh, int Shape)> MoreBlinks { get; }

        /// <summary>No mouth, blink, or eyes: what a descriptor without face settings gives.</summary>
        public static VrchatFaceSetup None { get; } = new VrchatFaceSetup(
            0, new Dictionary<AvatarExpression, string>(), 0, -1, 0, 0, default, default);

        /// <summary>
        /// Reads the face settings of the descriptor <paramref name="descriptor"/> in the prefab
        /// <paramref name="prefabGuid"/>. Only objects of the model count; the mouth shapes are
        /// <paramref name="mouth"/>'s.
        /// </summary>
        public static VrchatFaceSetup Read(PrefabResolver resolver, string prefabGuid, YamlNode descriptor, MouthReading mouth)
        {
            YamlNode eyes = descriptor["customEyeLookSettings"];
            IReadOnlyList<int> eyelids = VrchatDescriptor.ReadBlink(descriptor);
            return new VrchatFaceSetup(
                ModelId(VrchatDescriptor.Resolve(resolver, prefabGuid, descriptor, "VisemeSkinnedMesh")),
                mouth?.Shapes ?? new Dictionary<AvatarExpression, string>(),
                ModelId(VrchatDescriptor.Resolve(resolver, prefabGuid, eyes, "eyelidsSkinnedMesh")),

                // The descriptor's eyelid shapes are closed, looking up, and looking down; only closed is used.
                eyelids.Count > 0 && eyelids[0] >= 0 ? eyelids[0] : -1,
                ModelId(VrchatDescriptor.Resolve(resolver, prefabGuid, eyes, "leftEye")),
                ModelId(VrchatDescriptor.Resolve(resolver, prefabGuid, eyes, "rightEye")),
                ReadLook(eyes, "left"),
                ReadLook(eyes, "right"));
        }

        /// <summary>One eye's rotations from the descriptor's eye settings; identity where not given. Pure.</summary>
        public static EyeLook ReadLook(YamlNode eyes, string side)
        {
            return new EyeLook(
                Rotation(eyes?["eyesLookingStraight"]?[side]),
                Rotation(eyes?["eyesLookingUp"]?[side]),
                Rotation(eyes?["eyesLookingDown"]?[side]),
                Rotation(eyes?["eyesLookingLeft"]?[side]),
                Rotation(eyes?["eyesLookingRight"]?[side]));
        }

        private static Quaternion Rotation(YamlNode node)
        {
            if (node == null)
            {
                return Quaternion.identity;
            }

            return VrchatReferencePose.Normalized(new Quaternion(Float(node, "x"), Float(node, "y"), Float(node, "z"), Float(node, "w")));
        }

        private static float Float(YamlNode node, string field)
        {
            return node[field] != null && node[field].TryGetFloat(out float value) ? value : 0f;
        }

        private static long ModelId(ResolvedObject resolved)
        {
            return resolved.Kind == ResolvedKind.Model ? resolved.FileId : 0;
        }
    }
}
