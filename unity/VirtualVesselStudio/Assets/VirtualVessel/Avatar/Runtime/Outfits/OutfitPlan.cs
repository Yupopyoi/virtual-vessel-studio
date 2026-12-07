using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar.Outfits
{
    /// <summary>
    /// Bones of the outfit fitted to the avatar's (avatar outfits detailed design 6.3, 7): the children of
    /// <see cref="OutfitPath"/> are matched by name, with <see cref="Prefix"/> and <see cref="Suffix"/>
    /// removed, to the children of <see cref="AvatarPath"/>.
    /// </summary>
    public sealed class OutfitMerge
    {
        public OutfitMerge(string outfitPath, string avatarPath, string prefix, string suffix)
        {
            OutfitPath = outfitPath ?? string.Empty;
            AvatarPath = avatarPath ?? string.Empty;
            Prefix = prefix ?? string.Empty;
            Suffix = suffix ?? string.Empty;
        }

        /// <summary>The outfit's bone root, under the outfit's root ("Armature").</summary>
        public string OutfitPath { get; }

        /// <summary>The avatar object it merges into, under the avatar's root ("Armature").</summary>
        public string AvatarPath { get; }

        public string Prefix { get; }

        public string Suffix { get; }
    }

    /// <summary>How an attached object keeps its place (MA's Bone Proxy modes).</summary>
    public enum OutfitAttachMode
    {
        /// <summary>At the bone itself, losing its own offset.</summary>
        AtBone,

        /// <summary>Where it was in the outfit, as a child of the bone.</summary>
        KeepPose,

        /// <summary>At the bone's position, keeping its rotation.</summary>
        KeepRotation,

        /// <summary>At its position, turned as the bone.</summary>
        KeepPosition,
    }

    /// <summary>An outfit object put under a human bone of the avatar (6.3, Bone Proxy).</summary>
    public sealed class OutfitAttachment
    {
        public OutfitAttachment(string objectPath, AvatarBone bone, string avatarPath, string subPath, OutfitAttachMode mode)
        {
            ObjectPath = objectPath ?? string.Empty;
            Bone = bone;
            AvatarPath = avatarPath;
            SubPath = subPath ?? string.Empty;
            Mode = mode;
        }

        public string ObjectPath { get; }

        /// <summary>The human bone, when <see cref="AvatarPath"/> is null.</summary>
        public AvatarBone Bone { get; }

        /// <summary>An avatar object by path instead of a human bone; null to use <see cref="Bone"/>.</summary>
        public string AvatarPath { get; }

        /// <summary>A path below the bone.</summary>
        public string SubPath { get; }

        public OutfitAttachMode Mode { get; }
    }

    /// <summary>A body shape the outfit sets or deletes on the avatar (6.3, Shape Changer).</summary>
    public sealed class OutfitShapeChange
    {
        public OutfitShapeChange(string rendererPath, string shape, bool delete, float value, float threshold)
        {
            RendererPath = rendererPath ?? string.Empty;
            Shape = shape ?? string.Empty;
            Delete = delete;
            Value = value;
            Threshold = threshold;
        }

        /// <summary>The avatar's renderer, under the avatar's root ("Body").</summary>
        public string RendererPath { get; }

        public string Shape { get; }

        /// <summary>Removes the triangles the shape moves instead of setting its weight.</summary>
        public bool Delete { get; }

        /// <summary>The weight for a set, 0 to 100.</summary>
        public float Value { get; }

        /// <summary>How far a vertex must move, in meters, to count as moved by the shape (MA's default 0.01).</summary>
        public float Threshold { get; }
    }

    /// <summary>A face shape of the avatar copied to the outfit every frame (6.3, Blendshape Sync).</summary>
    public sealed class OutfitShapeSync
    {
        public OutfitShapeSync(string outfitRendererPath, string avatarRendererPath, string avatarShape, string outfitShape)
        {
            OutfitRendererPath = outfitRendererPath ?? string.Empty;
            AvatarRendererPath = avatarRendererPath ?? string.Empty;
            AvatarShape = avatarShape ?? string.Empty;
            OutfitShape = string.IsNullOrEmpty(outfitShape) ? AvatarShape : outfitShape;
        }

        public string OutfitRendererPath { get; }

        public string AvatarRendererPath { get; }

        public string AvatarShape { get; }

        public string OutfitShape { get; }
    }

    /// <summary>Lighting and bounds of the outfit's renderers below <see cref="ObjectPath"/> (6.3, Mesh Settings).</summary>
    public sealed class OutfitMeshSettings
    {
        public OutfitMeshSettings(string objectPath, string probeAnchorPath, string rootBonePath, Bounds? bounds)
        {
            ObjectPath = objectPath ?? string.Empty;
            ProbeAnchorPath = probeAnchorPath;
            RootBonePath = rootBonePath;
            Bounds = bounds;
        }

        public string ObjectPath { get; }

        /// <summary>The avatar object used as the light probe anchor; null to leave it.</summary>
        public string ProbeAnchorPath { get; }

        /// <summary>The avatar object used as the root bone of the bounds; null to leave it.</summary>
        public string RootBonePath { get; }

        public Bounds? Bounds { get; }
    }

    /// <summary>A visibility the outfit starts with (6.3, Object Toggle and Menu Item defaults).</summary>
    public sealed class OutfitVisibility
    {
        public OutfitVisibility(string objectPath, bool shown)
        {
            ObjectPath = objectPath ?? string.Empty;
            Shown = shown;
        }

        public string ObjectPath { get; }

        public bool Shown { get; }
    }

    /// <summary>A scale the outfit puts on one of its objects (6.3, Scale Adjuster).</summary>
    public sealed class OutfitScale
    {
        public OutfitScale(string objectPath, Vector3 scale)
        {
            ObjectPath = objectPath ?? string.Empty;
            Scale = scale;
        }

        public string ObjectPath { get; }

        public Vector3 Scale { get; }
    }

    /// <summary>
    /// How to put one outfit on an avatar, in this system's own terms (avatar outfits detailed design 6.3):
    /// paths name outfit objects under the outfit's root and avatar objects under the avatar's root. Made
    /// by a format's reader (Modular Avatar for unitypackages); <see cref="OutfitAssembler"/> applies it
    /// without knowing the format. Immutable.
    /// </summary>
    public sealed class OutfitPlan
    {
        public OutfitPlan(
            IReadOnlyList<OutfitMerge> merges,
            IReadOnlyList<OutfitAttachment> attachments,
            IReadOnlyList<OutfitShapeChange> shapeChanges,
            IReadOnlyList<OutfitShapeSync> shapeSyncs,
            IReadOnlyList<OutfitMeshSettings> meshSettings,
            IReadOnlyList<OutfitVisibility> visibility,
            IReadOnlyList<OutfitScale> scales,
            IReadOnlyDictionary<string, int> unreadable)
        {
            Merges = merges ?? Array.Empty<OutfitMerge>();
            Attachments = attachments ?? Array.Empty<OutfitAttachment>();
            ShapeChanges = shapeChanges ?? Array.Empty<OutfitShapeChange>();
            ShapeSyncs = shapeSyncs ?? Array.Empty<OutfitShapeSync>();
            MeshSettings = meshSettings ?? Array.Empty<OutfitMeshSettings>();
            Visibility = visibility ?? Array.Empty<OutfitVisibility>();
            Scales = scales ?? Array.Empty<OutfitScale>();
            Unreadable = unreadable ?? new Dictionary<string, int>();
        }

        public IReadOnlyList<OutfitMerge> Merges { get; }

        public IReadOnlyList<OutfitAttachment> Attachments { get; }

        public IReadOnlyList<OutfitShapeChange> ShapeChanges { get; }

        public IReadOnlyList<OutfitShapeSync> ShapeSyncs { get; }

        public IReadOnlyList<OutfitMeshSettings> MeshSettings { get; }

        public IReadOnlyList<OutfitVisibility> Visibility { get; }

        public IReadOnlyList<OutfitScale> Scales { get; }

        /// <summary>What the outfit uses that is not read, by kind ("MergeAnimator"), for the report and the log.</summary>
        public IReadOnlyDictionary<string, int> Unreadable { get; }

        public static OutfitPlan Empty { get; } = new OutfitPlan(null, null, null, null, null, null, null, null);

        /// <summary>This plan with <paramref name="merges"/> in place of its own. Pure.</summary>
        public OutfitPlan WithMerges(IReadOnlyList<OutfitMerge> merges)
        {
            return new OutfitPlan(merges, Attachments, ShapeChanges, ShapeSyncs, MeshSettings, Visibility, Scales, Unreadable);
        }
    }
}
