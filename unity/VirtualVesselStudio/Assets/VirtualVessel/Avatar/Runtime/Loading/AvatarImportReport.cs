using System;
using System.Collections.Generic;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// What a finding of an import report is about (VRChat avatar import detailed design 11). The UI turns
    /// each topic into a localized line, so the values stay stable.
    /// </summary>
    public enum AvatarImportTopic
    {
        /// <summary>Humanoid bones mapped (count).</summary>
        HumanBones,

        /// <summary>Required bones missing (count; detail lists them).</summary>
        MissingRequiredBones,

        /// <summary>No Humanoid mapping: the model cannot move with tracking.</summary>
        NotHumanoid,

        /// <summary>Mouth shapes for speech (count of shapes).</summary>
        MouthShapes,

        /// <summary>The mouth moves by a jaw bone or not at all, which is not supported.</summary>
        MouthNotShapes,

        /// <summary>Blink shapes.</summary>
        Blink,

        /// <summary>Eye bones for gaze.</summary>
        EyeBones,

        /// <summary>Animation clips that set face shapes, as expression candidates (count).</summary>
        ExpressionClips,

        /// <summary>Secondary motion chains (count).</summary>
        SecondaryMotion,

        /// <summary>Colliders for secondary motion (count).</summary>
        SecondaryMotionColliders,

        /// <summary>Constraints that will be applied (count).</summary>
        Constraints,

        /// <summary>Constraints of kinds not applied yet (count).</summary>
        UnsupportedConstraints,

        /// <summary>Materials drawn almost as made (lilToon, MToon).</summary>
        MaterialsAsMade,

        /// <summary>Materials drawn close to the original (VRChat and Unity standard shaders).</summary>
        MaterialsClose,

        /// <summary>Materials drawn approximately (Poiyomi).</summary>
        MaterialsApproximate,

        /// <summary>Materials with a shader that is not known.</summary>
        MaterialsUnknown,

        /// <summary>Textures in formats that cannot be read yet, such as PSD (count).</summary>
        UnreadableTextures,

        /// <summary>Components of tools other than VRChat, such as Modular Avatar (count).</summary>
        OtherToolComponents,

        /// <summary>VRChat contacts (count); not used.</summary>
        Contacts,

        /// <summary>References to objects or assets that are not in the package (count).</summary>
        MissingReferences,

        /// <summary>An outfit's bones that fit the avatar's (count; avatar outfits detailed design 8.1).</summary>
        OutfitBones,

        /// <summary>Body shapes of the avatar an outfit changes or hides (count).</summary>
        OutfitBodyShapes,

        /// <summary>Face shapes an outfit follows (count).</summary>
        OutfitFaceShapes,

        /// <summary>An outfit's animations and parameters, which are not used (count).</summary>
        OutfitAnimations,

        /// <summary>An outfit's menus, which are not used; its parts are switched in the application instead (count).</summary>
        OutfitMenus,

        /// <summary>Other outfit features not used yet, such as replacing objects or cutting meshes (count).</summary>
        OutfitOtherFeatures,
    }

    /// <summary>One finding: a topic, a count, and developer detail (never shown as is).</summary>
    public sealed class AvatarImportFinding
    {
        public AvatarImportFinding(AvatarImportTopic topic, int count, string detail)
        {
            Topic = topic;
            Count = count;
            Detail = detail ?? string.Empty;
        }

        public AvatarImportTopic Topic { get; }

        public int Count { get; }

        /// <summary>For the developer log: names of bones, shaders, and similar.</summary>
        public string Detail { get; }

        public override string ToString()
        {
            return Topic + " x" + Count + (Detail.Length > 0 ? " (" + Detail + ")" : string.Empty);
        }
    }

    /// <summary>
    /// What an import could and could not read (VRChat avatar import detailed design 11): shown to the
    /// user before registering, and written to the developer log.
    /// </summary>
    public sealed class AvatarImportReport
    {
        public AvatarImportReport(IReadOnlyList<AvatarImportFinding> readable, IReadOnlyList<AvatarImportFinding> unreadable)
        {
            Readable = readable ?? throw new ArgumentNullException(nameof(readable));
            Unreadable = unreadable ?? throw new ArgumentNullException(nameof(unreadable));
        }

        public IReadOnlyList<AvatarImportFinding> Readable { get; }

        public IReadOnlyList<AvatarImportFinding> Unreadable { get; }

        /// <summary>False when the avatar cannot be used at all (no Humanoid mapping or required bones missing).</summary>
        public bool Usable
        {
            get
            {
                foreach (AvatarImportFinding finding in Unreadable)
                {
                    if (finding.Topic == AvatarImportTopic.NotHumanoid || finding.Topic == AvatarImportTopic.MissingRequiredBones)
                    {
                        return false;
                    }
                }

                return true;
            }
        }
    }

    /// <summary>One avatar found in a package (VRChat avatar import detailed design 5.1).</summary>
    public sealed class AvatarCandidate
    {
        public AvatarCandidate(string id, string name, string sourcePath, bool lightweightVariant, AvatarImportReport report)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? string.Empty;
            SourcePath = sourcePath ?? string.Empty;
            LightweightVariant = lightweightVariant;
            Report = report ?? throw new ArgumentNullException(nameof(report));
        }

        /// <summary>Identifies the avatar inside the package (the prefab GUID for VRChat avatars).</summary>
        public string Id { get; }

        public string Name { get; }

        /// <summary>The path inside the package, for telling candidates apart.</summary>
        public string SourcePath { get; }

        /// <summary>A Quest, mobile, or fallback version; listed after the others.</summary>
        public bool LightweightVariant { get; }

        public AvatarImportReport Report { get; }
    }
}
