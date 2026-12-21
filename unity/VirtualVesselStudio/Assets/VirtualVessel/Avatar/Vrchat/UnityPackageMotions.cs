using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;
using VirtualVessel.Avatar.Fbx;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// The humanoid animations of a unitypackage, such as Unity-chan's, converted for the automatic motion
    /// (avatar detailed design 7.12): each FBX whose .meta sets it up as a Unity Humanoid has its clips read
    /// with the model plugin, turned from the .meta's reference pose into rotations from this system's
    /// reference pose, and written by <see cref="IMotionWriter"/>. The package is untrusted: it is extracted
    /// within <see cref="UnityPackageLimits"/> into a folder of its own, deleted afterwards, and only FBX files
    /// with such a .meta are read.
    /// </summary>
    public sealed class UnityPackageMotions : IMotionPackage
    {
        public const string Extension = ".unitypackage";

        /// <summary>Clips shorter than this are poses rather than movements and are left out (user's decision, 2026-12-20).</summary>
        public const double ShortestSeconds = 1.0;

        /// <summary>The longest clip read, as VRM animations are read (20 minutes).</summary>
        public const double LongestSeconds = 20.0 * 60.0;

        /// <summary>The largest animation FBX read, bytes: far above a few minutes of a full body.</summary>
        public const long MaxFbxBytes = 64L * 1024 * 1024;

        /// <summary>The plugin's memory limit while reading one file.</summary>
        public const long MaxReadMemoryBytes = 512L * 1024 * 1024;

        // The eyes and jaw are the face's: a motion's turn of them would fight the face and gaze.
        private static readonly HashSet<AvatarBone> s_faceBones = new HashSet<AvatarBone> { AvatarBone.LeftEye, AvatarBone.RightEye, AvatarBone.Jaw };

        private readonly IMotionWriter _writer;
        private readonly string _cacheRoot;
        private readonly Func<IReadOnlyList<string>, IReadOnlyList<string>> _termsFiles;
        private readonly int _maxMotions;

        /// <param name="writer">Keeps each converted clip as a motion file.</param>
        /// <param name="cacheRoot">Where a package is extracted, in a folder of its own, for the time it is read.</param>
        /// <param name="termsFiles">The names of the files that look like terms of use among the package's paths; null finds none.</param>
        /// <param name="maxMotions">The most motions taken from one package.</param>
        public UnityPackageMotions(IMotionWriter writer, string cacheRoot, Func<IReadOnlyList<string>, IReadOnlyList<string>> termsFiles = null, int maxMotions = MotionLibrary.MaxPerSource)
        {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _cacheRoot = cacheRoot ?? throw new ArgumentNullException(nameof(cacheRoot));
            _termsFiles = termsFiles ?? (_ => Array.Empty<string>());
            _maxMotions = maxMotions;
        }

        public IReadOnlyList<string> FileExtensions { get; } = new[] { Extension };

        public MotionSource Open(string path, CancellationToken cancellationToken)
        {
            string folder = Path.Combine(_cacheRoot, "motion-package-" + Guid.NewGuid().ToString("N"));
            try
            {
                UnityPackageReader package;
                try
                {
                    package = UnityPackageReader.Extract(path, folder, UnityPackageLimits.Default);
                }
                catch (UnityPackageException exception)
                {
                    throw new MotionFormatException($"The file is not a readable unitypackage: {exception.Message}");
                }

                var motions = new List<MotionFile>();
                foreach (UnityAsset asset in package.Assets.Values.OrderBy(a => a.PathName, StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (motions.Count >= _maxMotions)
                    {
                        break;
                    }

                    ModelImporterSettings settings = HumanoidSettings(asset);
                    if (settings == null)
                    {
                        continue;
                    }

                    try
                    {
                        motions.AddRange(Convert(File.ReadAllBytes(asset.BodyFile), Path.GetFileNameWithoutExtension(asset.PathName), settings, _maxMotions - motions.Count, cancellationToken));
                    }
                    catch (FbxReadException exception)
                    {
                        // Only a missing or outdated plugin gets here; the add fails with its reason in the log.
                        throw new MotionFormatException($"The package's animations cannot be read: {exception.Message}");
                    }
                }

                List<string> paths = package.Assets.Values.Select(a => a.PathName).Where(p => !string.IsNullOrEmpty(p)).ToList();
                return new MotionSource(motions, _termsFiles(paths));
            }
            finally
            {
                TryDelete(folder);
            }
        }

        /// <summary>
        /// The clips of one humanoid FBX as motion files named after the clips, at most <paramref name="maxCount"/>.
        /// A file the plugin cannot read gives none. Clips shorter than <see cref="ShortestSeconds"/> or longer
        /// than <see cref="LongestSeconds"/> are left out.
        /// </summary>
        internal List<MotionFile> Convert(byte[] fbx, string fileName, ModelImporterSettings settings, int maxCount, CancellationToken cancellationToken)
        {
            var motions = new List<MotionFile>();
            FbxAnimation animation;
            try
            {
                animation = FbxAnimation.Read(fbx, new FbxReadOptions(settings.Meshes.GlobalScale, settings.Meshes.UseFileScale, MaxReadMemoryBytes));
            }
            catch (FbxReadException exception) when (exception.Problem != FbxReadProblem.PluginMissing)
            {
                return motions;
            }

            using (animation)
            {
                int[] parents = animation.Nodes.Select(n => n.Parent).ToArray();
                IReadOnlyList<(AvatarBone Bone, int Node)> bones = BoneNodes(settings.HumanBones, animation.Nodes.Select(n => n.Name).ToList());
                if (!bones.Any(b => b.Bone == AvatarBone.Hips))
                {
                    return motions;
                }

                (Quaternion[] referenceRotations, Vector3[] referencePositions) = ReferenceLocals(animation.Nodes, settings.Skeleton);
                double frameRate = animation.FrameRate > 0 ? animation.FrameRate : HumanMotion.FramesPerSecond;
                foreach ((ModelClip clip, int take) in ClipsOf(settings.Clips, animation.Takes, frameRate, fileName))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double start = clip.FirstFrame / frameRate;
                    double seconds = (clip.LastFrame - clip.FirstFrame) / frameRate;
                    if (motions.Count >= maxCount)
                    {
                        break;
                    }

                    if (seconds < ShortestSeconds || seconds > LongestSeconds)
                    {
                        continue;
                    }

                    MotionTracks tracks = Sample(animation, take, start, seconds, parents, bones, referenceRotations, referencePositions);
                    motions.Add(new MotionFile(clip.Name + ".vrma", _writer.Write(tracks)));
                }
            }

            return motions;
        }

        /// <summary>The asset's importer settings when it is an FBX set up as a Unity Humanoid within the size limit; otherwise null.</summary>
        internal static ModelImporterSettings HumanoidSettings(UnityAsset asset)
        {
            if (asset.Extension != ".fbx" || asset.MetaText == null || asset.BodyFile == null || asset.BodyLength <= 0 || asset.BodyLength > MaxFbxBytes)
            {
                return null;
            }

            try
            {
                ModelImporterSettings settings = ModelImporterSettings.Parse(UnityYaml.ParseSingle(asset.MetaText, UnityYamlLimits.Default));
                return settings != null && settings.IsHumanoid ? settings : null;
            }
            catch (UnityYamlException)
            {
                return null;
            }
        }

        /// <summary>
        /// The node of each standard bone from the Humanoid mapping, by the names Unity gives the nodes; the
        /// first node of a name is taken, as Unity's Avatar does. The eyes and jaw are left out. Pure.
        /// </summary>
        internal static IReadOnlyList<(AvatarBone Bone, int Node)> BoneNodes(IReadOnlyList<HumanBoneMapping> mapping, IReadOnlyList<string> nodeNames)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < nodeNames.Count; i++)
            {
                if (!index.ContainsKey(nodeNames[i]))
                {
                    index.Add(nodeNames[i], i);
                }
            }

            var result = new List<(AvatarBone, int)>();
            var taken = new HashSet<AvatarBone>();
            foreach (HumanBoneMapping bone in mapping)
            {
                if (VrchatDescriptor.TryParseHumanName(bone.HumanName, out AvatarBone avatarBone)
                    && !s_faceBones.Contains(avatarBone)
                    && bone.BoneName != null
                    && index.TryGetValue(bone.BoneName, out int node)
                    && taken.Add(avatarBone))
                {
                    result.Add((avatarBone, node));
                }
            }

            return result;
        }

        /// <summary>
        /// Each node's local rotation and position in the reference pose: the .meta skeleton's values for a node
        /// it names, otherwise the node at rest in the file. The tree is the file's: older .meta skeletons leave
        /// the parents' names empty. Pure.
        /// </summary>
        internal static (Quaternion[] Rotations, Vector3[] Positions) ReferenceLocals(IReadOnlyList<FbxNode> nodes, IReadOnlyList<SkeletonNode> skeleton)
        {
            var byName = new Dictionary<string, SkeletonNode>(StringComparer.Ordinal);
            for (int i = 1; i < (skeleton?.Count ?? 0); i++)
            {
                if (!byName.ContainsKey(skeleton[i].Name))
                {
                    byName.Add(skeleton[i].Name, skeleton[i]);
                }
            }

            var rotations = new Quaternion[nodes.Count];
            var positions = new Vector3[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                if (byName.TryGetValue(nodes[i].Name, out SkeletonNode s))
                {
                    rotations[i] = VrchatReferencePose.Normalized(new Quaternion(s.RotationX, s.RotationY, s.RotationZ, s.RotationW));
                    positions[i] = new Vector3(s.PositionX, s.PositionY, s.PositionZ);
                }
                else
                {
                    rotations[i] = nodes[i].Rotation;
                    positions[i] = nodes[i].Position;
                }
            }

            return (rotations, positions);
        }

        /// <summary>
        /// The clips to read, each with its take's index: the .meta's clips whose take the file has (a file of
        /// one take takes any), or, when the .meta keeps Unity's default, a clip per take spanning it, named after
        /// the file, as tools name a take "Take 001". Pure.
        /// </summary>
        internal static IReadOnlyList<(ModelClip Clip, int Take)> ClipsOf(IReadOnlyList<ModelClip> clips, IReadOnlyList<FbxTake> takes, double frameRate, string fileName)
        {
            var result = new List<(ModelClip, int)>();
            if (clips.Count == 0)
            {
                for (int t = 0; t < takes.Count; t++)
                {
                    string name = takes.Count == 1 ? fileName : fileName + " " + takes[t].Name;
                    result.Add((new ModelClip(name, takes[t].Name, (float)(takes[t].Begin * frameRate), (float)(takes[t].End * frameRate), false), t));
                }

                return result;
            }

            foreach (ModelClip clip in clips)
            {
                int take = -1;
                for (int t = 0; t < takes.Count && take < 0; t++)
                {
                    if (string.Equals(takes[t].Name, clip.TakeName, StringComparison.Ordinal))
                    {
                        take = t;
                    }
                }

                if (take < 0 && takes.Count == 1)
                {
                    take = 0;
                }

                if (take >= 0)
                {
                    result.Add((clip, take));
                }
            }

            return result;
        }

        /// <summary>
        /// Writes the root-space rotations and positions of every node from local ones, parents before children,
        /// into the caller's buffers (reused across frames).
        /// </summary>
        internal static void World(int[] parents, Quaternion[] localRotations, Vector3[] localPositions, Quaternion[] worldRotations, Vector3[] worldPositions)
        {
            for (int i = 0; i < parents.Length; i++)
            {
                int parent = parents[i];
                if (parent < 0)
                {
                    worldRotations[i] = localRotations[i];
                    worldPositions[i] = localPositions[i];
                }
                else
                {
                    worldRotations[i] = worldRotations[parent] * localRotations[i];
                    worldPositions[i] = worldPositions[parent] + (worldRotations[parent] * localPositions[i]);
                }
            }
        }

        private static MotionTracks Sample(
            FbxAnimation animation, int take, double start, double seconds, int[] parents, IReadOnlyList<(AvatarBone Bone, int Node)> bones,
            Quaternion[] referenceRotations, Vector3[] referencePositions)
        {
            int count = parents.Length;
            var referenceWorld = new Quaternion[count];
            var referencePlaces = new Vector3[count];
            World(parents, referenceRotations, referencePositions, referenceWorld, referencePlaces);

            int hips = bones.First(b => b.Bone == AvatarBone.Hips).Node;
            int frames = (int)Math.Floor(seconds * HumanMotion.FramesPerSecond) + 1;
            var localRotations = new Quaternion[count];
            var localPositions = new Vector3[count];
            var worldRotations = new Quaternion[count];
            var worldPositions = new Vector3[count];
            var rotations = new List<Quaternion[]>(frames);
            var hipsPlaces = new List<Vector3>(frames);
            for (int f = 0; f < frames; f++)
            {
                animation.Sample(take, start + (f / (double)HumanMotion.FramesPerSecond), localRotations, localPositions);
                World(parents, localRotations, localPositions, worldRotations, worldPositions);
                var frame = new Quaternion[bones.Count];
                for (int b = 0; b < bones.Count; b++)
                {
                    int node = bones[b].Node;
                    frame[b] = worldRotations[node] * Quaternion.Inverse(referenceWorld[node]);
                }

                rotations.Add(frame);
                hipsPlaces.Add(worldPositions[hips]);
            }

            return new MotionTracks(
                bones.Select(b => b.Bone).ToList(),
                bones.Select(b => referencePlaces[b.Node]).ToList(),
                rotations,
                hipsPlaces);
        }

        private static void TryDelete(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // A file still held open is left for the cache's own clean-up; the motions are already read.
            }
        }
    }
}
