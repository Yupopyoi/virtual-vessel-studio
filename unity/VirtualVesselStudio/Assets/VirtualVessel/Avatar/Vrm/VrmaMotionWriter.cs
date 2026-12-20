using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace VirtualVessel.Avatar.Vrm
{
    /// <summary>
    /// Writes <see cref="MotionTracks"/> as a VRM animation (avatar detailed design 7.12), so a motion converted
    /// on import is kept and read like any VRMA: one node per bone with its place in the reference pose and no
    /// turn at rest, a rotation per bone and frame, and the hips' translation. The same layout as
    /// tools/motion/bake_vrma.py, written by hand: the file is small and fixed, and UniVRM's exporter works on
    /// Unity objects. Pure.
    /// </summary>
    public sealed class VrmaMotionWriter : IMotionWriter
    {
        private const string Generator = "Virtual Vessel Studio";

        public byte[] Write(MotionTracks tracks)
        {
            if (tracks == null)
            {
                throw new ArgumentNullException(nameof(tracks));
            }

            int count = tracks.Bones.Count;
            int frames = tracks.FrameCount;
            int[] parents = Parents(tracks);
            var binary = new MemoryStream();
            var views = new StringBuilder();
            var accessors = new StringBuilder();
            int accessorCount = 0;

            int Accessor(float[] values, string type, int items, bool minMax)
            {
                long offset = binary.Length;
                foreach (float value in values)
                {
                    binary.Write(BitConverter.GetBytes(value), 0, 4);
                }

                Separate(views);
                views.Append("{\"buffer\":0,\"byteOffset\":").Append(offset).Append(",\"byteLength\":").Append(values.Length * 4).Append('}');
                Separate(accessors);
                accessors.Append("{\"bufferView\":").Append(accessorCount).Append(",\"componentType\":5126,\"count\":").Append(items)
                    .Append(",\"type\":\"").Append(type).Append('"');
                if (minMax)
                {
                    accessors.Append(",\"min\":[").Append(Number(values[0])).Append("],\"max\":[").Append(Number(values[values.Length - 1])).Append(']');
                }

                accessors.Append('}');
                return accessorCount++;
            }

            var times = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                times[f] = f / tracks.FramesPerSecond;
            }

            int timeAccessor = Accessor(times, "SCALAR", frames, true);
            var samplers = new StringBuilder();
            var channels = new StringBuilder();
            int samplerCount = 0;

            void Channel(int node, string path, int output)
            {
                Separate(samplers);
                samplers.Append("{\"input\":").Append(timeAccessor).Append(",\"output\":").Append(output).Append(",\"interpolation\":\"LINEAR\"}");
                Separate(channels);
                channels.Append("{\"sampler\":").Append(samplerCount++).Append(",\"target\":{\"node\":").Append(node).Append(",\"path\":\"").Append(path).Append("\"}}");
            }

            var nodes = new StringBuilder();
            var humanBones = new StringBuilder();
            for (int b = 0; b < count; b++)
            {
                Vector3 rest = tracks.RestPositions[b];
                if (parents[b] >= 0)
                {
                    rest -= tracks.RestPositions[parents[b]];
                }

                Vector3 gltfRest = GltfPosition(rest);
                Separate(nodes);
                nodes.Append("{\"name\":\"").Append(VrmName(tracks.Bones[b])).Append("\",\"translation\":[")
                    .Append(Number(gltfRest.x)).Append(',').Append(Number(gltfRest.y)).Append(',').Append(Number(gltfRest.z)).Append(']');
                var children = new List<int>();
                for (int c = 0; c < count; c++)
                {
                    if (parents[c] == b)
                    {
                        children.Add(c);
                    }
                }

                if (children.Count > 0)
                {
                    nodes.Append(",\"children\":[").Append(string.Join(",", children)).Append(']');
                }

                nodes.Append('}');
                Separate(humanBones);
                humanBones.Append('"').Append(VrmName(tracks.Bones[b])).Append("\":{\"node\":").Append(b).Append('}');

                var local = new float[frames * 4];
                for (int f = 0; f < frames; f++)
                {
                    Quaternion[] frame = tracks.Rotations[f];
                    Quaternion q = parents[b] >= 0 ? Quaternion.Inverse(frame[parents[b]]) * frame[b] : frame[b];
                    q = GltfRotation(Normalized(q));
                    local[f * 4] = q.x;
                    local[(f * 4) + 1] = q.y;
                    local[(f * 4) + 2] = q.z;
                    local[(f * 4) + 3] = q.w;
                }

                Channel(b, "rotation", Accessor(local, "VEC4", frames, false));
            }

            // The hips' place, in their parent's space: the root's, as the hips are the top node.
            int hips = tracks.IndexOf(AvatarBone.Hips);
            var hipsPlaces = new float[frames * 3];
            for (int f = 0; f < frames; f++)
            {
                Vector3 p = GltfPosition(tracks.Hips[f]);
                hipsPlaces[f * 3] = p.x;
                hipsPlaces[(f * 3) + 1] = p.y;
                hipsPlaces[(f * 3) + 2] = p.z;
            }

            Channel(hips, "translation", Accessor(hipsPlaces, "VEC3", frames, false));

            var json = new StringBuilder();
            json.Append("{\"asset\":{\"version\":\"2.0\",\"generator\":\"").Append(Generator).Append("\"},")
                .Append("\"scene\":0,\"scenes\":[{\"nodes\":[").Append(hips).Append("]}],")
                .Append("\"nodes\":[").Append(nodes).Append("],")
                .Append("\"animations\":[{\"channels\":[").Append(channels).Append("],\"samplers\":[").Append(samplers).Append("]}],")
                .Append("\"buffers\":[{\"byteLength\":").Append(binary.Length).Append("}],")
                .Append("\"bufferViews\":[").Append(views).Append("],")
                .Append("\"accessors\":[").Append(accessors).Append("],")
                .Append("\"extensionsUsed\":[\"VRMC_vrm_animation\"],")
                .Append("\"extensions\":{\"VRMC_vrm_animation\":{\"specVersion\":\"1.0\",\"humanoid\":{\"humanBones\":{").Append(humanBones).Append("}}}}}");
            return Glb(Encoding.UTF8.GetBytes(json.ToString()), binary.ToArray());
        }

        /// <summary>Each bone's nearest ancestor among the tracks' bones, as an index; -1 for the hips. Pure.</summary>
        internal static int[] Parents(MotionTracks tracks)
        {
            var parents = new int[tracks.Bones.Count];
            for (int b = 0; b < parents.Length; b++)
            {
                parents[b] = -1;
                AvatarBone? above = VrmaConversion.ParentOf(tracks.Bones[b]);
                while (above.HasValue && parents[b] < 0)
                {
                    parents[b] = tracks.IndexOf(above.Value);
                    above = VrmaConversion.ParentOf(above.Value);
                }

                if (parents[b] < 0 && tracks.Bones[b] != AvatarBone.Hips)
                {
                    parents[b] = tracks.IndexOf(AvatarBone.Hips);
                }
            }

            return parents;
        }

        /// <summary>VRM 1.0's name for the bone, such as "leftUpperArm"; the thumb's joints are named one step earlier. Pure.</summary>
        internal static string VrmName(AvatarBone bone)
        {
            string name = bone.ToString();
            if (name.Contains("Thumb"))
            {
                name = name.Replace("ThumbProximal", "ThumbMetacarpal").Replace("ThumbIntermediate", "ThumbProximal");
            }

            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        // glTF is right handed: Unity's X is turned around, as VrmaConversion turns it back.
        private static Vector3 GltfPosition(Vector3 p)
        {
            return new Vector3(-p.x, p.y, p.z);
        }

        private static Quaternion GltfRotation(Quaternion q)
        {
            return new Quaternion(q.x, -q.y, -q.z, q.w);
        }

        private static Quaternion Normalized(Quaternion q)
        {
            float length = Mathf.Sqrt((q.x * q.x) + (q.y * q.y) + (q.z * q.z) + (q.w * q.w));
            return length > 0f ? new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length) : Quaternion.identity;
        }

        private static string Number(float value)
        {
            return float.IsFinite(value) ? value.ToString("R", CultureInfo.InvariantCulture) : "0";
        }

        private static void Separate(StringBuilder builder)
        {
            if (builder.Length > 0)
            {
                builder.Append(',');
            }
        }

        // A binary glTF: the header, then the JSON chunk padded with spaces and the binary chunk with zeros.
        private static byte[] Glb(byte[] json, byte[] binary)
        {
            int jsonLength = (json.Length + 3) & ~3;
            int binaryLength = (binary.Length + 3) & ~3;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46546C67u);
                writer.Write(2u);
                writer.Write((uint)(12 + 8 + jsonLength + 8 + binaryLength));
                writer.Write((uint)jsonLength);
                writer.Write(0x4E4F534Au);
                writer.Write(json);
                for (int i = json.Length; i < jsonLength; i++)
                {
                    writer.Write((byte)' ');
                }

                writer.Write((uint)binaryLength);
                writer.Write(0x004E4942u);
                writer.Write(binary);
                for (int i = binary.Length; i < binaryLength; i++)
                {
                    writer.Write((byte)0);
                }

                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
