using System;
using System.Collections.Generic;
using System.Globalization;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>The Humanoid bones of a model, or why there are none.</summary>
    public sealed class HumanoidReading
    {
        public HumanoidReading(IReadOnlyDictionary<AvatarBone, string> bones, string notHumanoid, IReadOnlyList<AvatarBone> missingRequired)
        {
            Bones = bones;
            NotHumanoid = notHumanoid;
            MissingRequired = missingRequired;
        }

        /// <summary>Model node names by standard bone, without the jaw.</summary>
        public IReadOnlyDictionary<AvatarBone, string> Bones { get; }

        /// <summary>Why the model is not Humanoid (developer detail), or null when it is.</summary>
        public string NotHumanoid { get; }

        public IReadOnlyList<AvatarBone> MissingRequired { get; }
    }

    /// <summary>The mouth shapes for speech, or why the mouth does not use shapes.</summary>
    public sealed class MouthReading
    {
        public MouthReading(IReadOnlyDictionary<AvatarExpression, string> shapes, string notShapes)
        {
            Shapes = shapes;
            NotShapes = notShapes;
        }

        public IReadOnlyDictionary<AvatarExpression, string> Shapes { get; }

        /// <summary>Why the mouth cannot move by shapes (developer detail), or null.</summary>
        public string NotShapes { get; }
    }

    /// <summary>
    /// Reads the VRChat avatar descriptor and the model's Humanoid mapping: bones, mouth, blinks, eyes, and
    /// expression clips ([2] of VRChat avatar import detailed design; 6.3, 6.8). Pure except for reading
    /// animation texts in <see cref="CountExpressionClips"/>.
    /// </summary>
    public static class VrchatDescriptor
    {
        // VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShape.
        private const int LipSyncVisemeShapes = 3;

        // VRCAvatarDescriptor.EyelidType.Blendshapes.
        private const int EyelidShapes = 2;

        // The descriptor's 15 visemes are in a fixed order; these are the vowels this application uses.
        private static readonly KeyValuePair<int, AvatarExpression>[] s_vowels =
        {
            new KeyValuePair<int, AvatarExpression>(10, AvatarExpression.Aa),
            new KeyValuePair<int, AvatarExpression>(12, AvatarExpression.Ih),
            new KeyValuePair<int, AvatarExpression>(14, AvatarExpression.Ou),
            new KeyValuePair<int, AvatarExpression>(11, AvatarExpression.Ee),
            new KeyValuePair<int, AvatarExpression>(13, AvatarExpression.Oh),
        };

        public static HumanoidReading ReadHumanoid(ModelImporterSettings model)
        {
            var bones = new Dictionary<AvatarBone, string>();
            if (model == null || !model.IsHumanoid)
            {
                return new HumanoidReading(bones, model == null ? "no model" : "animationType " + model.AnimationType, new AvatarBone[0]);
            }

            foreach (HumanBoneMapping mapping in model.HumanBones)
            {
                // Authors often assign hair to the jaw by mistake, so the jaw is never used (detailed design 6.3).
                if (TryParseHumanName(mapping.HumanName, out AvatarBone bone) && bone != AvatarBone.Jaw)
                {
                    bones[bone] = mapping.BoneName;
                }
            }

            return new HumanoidReading(bones, null, AvatarBones.MissingRequired(bones.ContainsKey));
        }

        public static MouthReading ReadMouth(YamlNode descriptor)
        {
            var shapes = new Dictionary<AvatarExpression, string>();
            if (!(descriptor["lipSync"] != null && descriptor["lipSync"].TryGetLong(out long style) && style == LipSyncVisemeShapes))
            {
                return new MouthReading(shapes, "lipSync " + descriptor["lipSync"]?.AsString());
            }

            IReadOnlyList<YamlNode> visemes = descriptor["VisemeBlendShapes"]?.Items ?? new YamlNode[0];
            foreach (KeyValuePair<int, AvatarExpression> vowel in s_vowels)
            {
                string name = vowel.Key < visemes.Count ? visemes[vowel.Key].AsString() : null;
                if (!string.IsNullOrEmpty(name) && name != "-none-")
                {
                    shapes[vowel.Value] = name;
                }
            }

            return new MouthReading(shapes, shapes.Count > 0 ? null : "no vowel shapes");
        }

        /// <summary>The blink shape indices when the eyelids move by shapes; empty otherwise.</summary>
        public static IReadOnlyList<int> ReadBlink(YamlNode descriptor)
        {
            YamlNode settings = descriptor["customEyeLookSettings"];
            if (settings?["eyelidType"] != null && settings["eyelidType"].TryGetLong(out long type) && type == EyelidShapes)
            {
                return DecodeIntArray(settings["eyelidsBlendshapes"]?.AsString());
            }

            return new int[0];
        }

        /// <summary>
        /// Where the eye bones come from: "descriptor" for the descriptor's own eye bones, "humanoid" for the
        /// Humanoid eyes, or null when there are none.
        /// </summary>
        public static string EyeSource(PrefabResolver resolver, string prefabGuid, YamlNode descriptor, IReadOnlyDictionary<AvatarBone, string> bones)
        {
            YamlNode settings = descriptor["customEyeLookSettings"];
            bool custom = Resolve(resolver, prefabGuid, settings, "leftEye").Kind == ResolvedKind.Model
                && Resolve(resolver, prefabGuid, settings, "rightEye").Kind == ResolvedKind.Model;
            if (custom)
            {
                return "descriptor";
            }

            return bones.ContainsKey(AvatarBone.LeftEye) && bones.ContainsKey(AvatarBone.RightEye) ? "humanoid" : null;
        }

        /// <summary>How many animation clips of the package set face shapes: the expression candidates.</summary>
        public static int CountExpressionClips(IReadOnlyDictionary<string, UnityAsset> assets, long maxTextBytes)
        {
            int clips = 0;
            foreach (UnityAsset asset in assets.Values)
            {
                if (asset.Extension == ".anim" && asset.BodyFile != null && asset.BodyLength <= maxTextBytes
                    && UnityPackageReader.ReadText(asset, maxTextBytes).Contains("attribute: blendShape."))
                {
                    clips++;
                }
            }

            return clips;
        }

        /// <summary>
        /// Converts a Unity Humanoid bone name ("Left Thumb Proximal", "LeftUpperArm") to
        /// <see cref="AvatarBone"/>, whose names match without spaces. Pure.
        /// </summary>
        public static bool TryParseHumanName(string humanName, out AvatarBone bone)
        {
            bone = default;
            if (string.IsNullOrEmpty(humanName))
            {
                return false;
            }

            string compact = humanName.Replace(" ", string.Empty);
            return Enum.TryParse(compact, false, out bone) && Enum.IsDefined(typeof(AvatarBone), bone) && bone.ToString() == compact;
        }

        /// <summary>
        /// Decodes the descriptor's hexadecimal int array (little-endian 32-bit values, such as
        /// "07000000ffffffff" for 7 and -1). Pure.
        /// </summary>
        public static IReadOnlyList<int> DecodeIntArray(string hex)
        {
            var values = new List<int>();
            if (string.IsNullOrEmpty(hex))
            {
                return values;
            }

            for (int i = 0; i + 8 <= hex.Length; i += 8)
            {
                if (!uint.TryParse(hex.Substring(i, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint bigEndian))
                {
                    break;
                }

                uint value = ((bigEndian & 0xFF) << 24) | ((bigEndian & 0xFF00) << 8) | ((bigEndian >> 8) & 0xFF00) | (bigEndian >> 24);
                values.Add(unchecked((int)value));
            }

            return values;
        }

        internal static ResolvedObject Resolve(PrefabResolver resolver, string prefabGuid, YamlNode body, string field)
        {
            YamlNode node = body?[field];
            return node != null && node.TryGetObjectRef(out UnityObjectRef reference) ? resolver.Resolve(prefabGuid, reference) : ResolvedObject.None;
        }
    }
}
