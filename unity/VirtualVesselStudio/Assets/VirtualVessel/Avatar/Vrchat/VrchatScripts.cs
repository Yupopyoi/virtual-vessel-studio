using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>What a MonoBehaviour of an avatar prefab is, as far as importing is concerned.</summary>
    public enum VrchatComponent
    {
        /// <summary>Not a script component.</summary>
        None,
        AvatarDescriptor,
        PhysBone,
        PhysBoneCollider,
        Constraint,
        Contact,

        /// <summary>VRChat components that carry nothing for this application (pipeline IDs, head chop).</summary>
        IgnoredVrchat,

        /// <summary>A component of another tool (Modular Avatar, FaceEmo, and so on) whose script is not in the package.</summary>
        OtherTool,
    }

    /// <summary>The kind of a VRChat constraint, told apart by its fields.</summary>
    public enum VrchatConstraintKind
    {
        Unknown,
        Position,
        Rotation,
        Scale,
        Parent,
        Aim,
        LookAt,
    }

    /// <summary>
    /// Identifies VRChat SDK components (VRChat avatar import detailed design 4). The SDK ships compiled
    /// DLLs, so a component's script is "{fileID: &lt;class&gt;, guid: &lt;dll&gt;}". The GUIDs and class IDs
    /// were read from avatars made with SDK 3.x (decision record avatar-vrchat-import.md); fields are
    /// checked too, so a renamed class is still recognized. Pure.
    /// </summary>
    public static class VrchatScripts
    {
        public const string AvatarsDllGuid = "67cc4cb7839cd3741b63733d5adf0442";
        public const string BaseDllGuid = "4ecd63eff847044b68db9453ce219299";
        public const string DynamicsDllGuid = "2a2c05204084d904aa4945ccff20d8e5";
        public const string ConstraintsDllGuid = "58e2f01a24261a14cb82e6d3399e8b16";
        public const string ContactsDllGuid = "80f1b8067b0760e4bb45023bc2e9de66";

        public const long AvatarDescriptorClass = 542108242;
        public const long PhysBoneClass = 1661641543;
        public const long PhysBoneColliderClass = -1631200402;

        /// <summary>
        /// What <paramref name="document"/> is. <paramref name="scriptInPackage"/> tells whether the
        /// script asset is part of the package (an author's own script) rather than an external tool.
        /// </summary>
        public static VrchatComponent Classify(UnityYamlDocument document, bool scriptInPackage)
        {
            if (document == null || document.ClassId != 114 || document.Body["m_Script"] == null
                || !document.Body["m_Script"].TryGetObjectRef(out UnityObjectRef script) || script.Guid == null)
            {
                return VrchatComponent.None;
            }

            YamlNode body = document.Body;
            switch (script.Guid)
            {
                case AvatarsDllGuid:
                    return script.FileId == AvatarDescriptorClass || body["VisemeBlendShapes"] != null
                        ? VrchatComponent.AvatarDescriptor
                        : VrchatComponent.IgnoredVrchat;
                case DynamicsDllGuid:
                    if (script.FileId == PhysBoneClass || body["pull"] != null)
                    {
                        return VrchatComponent.PhysBone;
                    }

                    return script.FileId == PhysBoneColliderClass || body["shapeType"] != null
                        ? VrchatComponent.PhysBoneCollider
                        : VrchatComponent.IgnoredVrchat;
                case ConstraintsDllGuid:
                    return VrchatComponent.Constraint;
                case ContactsDllGuid:
                    return VrchatComponent.Contact;
                case BaseDllGuid:
                    return VrchatComponent.IgnoredVrchat;
                default:
                    return scriptInPackage ? VrchatComponent.IgnoredVrchat : VrchatComponent.OtherTool;
            }
        }

        /// <summary>The kind of a constraint component, from its fields. Pure.</summary>
        public static VrchatConstraintKind ConstraintKind(YamlNode body)
        {
            if (body == null)
            {
                return VrchatConstraintKind.Unknown;
            }

            if (body["AimAxis"] != null)
            {
                return VrchatConstraintKind.Aim;
            }

            if (body["UseUpTransform"] != null || body["Roll"] != null)
            {
                return VrchatConstraintKind.LookAt;
            }

            bool position = body["PositionAtRest"] != null;
            bool rotation = body["RotationAtRest"] != null;
            if (position && rotation)
            {
                return VrchatConstraintKind.Parent;
            }

            if (rotation)
            {
                return VrchatConstraintKind.Rotation;
            }

            if (position)
            {
                return VrchatConstraintKind.Position;
            }

            return body["ScaleAtRest"] != null ? VrchatConstraintKind.Scale : VrchatConstraintKind.Unknown;
        }

        /// <summary>
        /// Whether this application applies VRChat constraints of <paramref name="kind"/> (detailed design 6.14).
        /// None yet: no checked avatar has one, so how their sources are written is not known. Unity's own
        /// rotation constraints are applied (<see cref="VrchatMotionSetup"/>).
        /// </summary>
        public static bool IsSupported(VrchatConstraintKind kind)
        {
            return false;
        }
    }
}
