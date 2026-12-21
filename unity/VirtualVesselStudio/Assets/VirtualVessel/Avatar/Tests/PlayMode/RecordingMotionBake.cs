using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.Tracking;
using VirtualVessel.Tracking.Recording;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// A developer tool, not a test (avatar detailed design 7.12): plays a part of a tracking recording as the app
    /// does, on the sample model, and writes the rotations the avatar takes, 30 a second, as JSON for
    /// tools/motion/bake_vrma.py, which makes the app's own motions from the user's recorded movements. Run it with
    /// tools/unity/bake-motion.ps1; without its variables it is ignored.
    /// </summary>
    [Explicit("Bakes a developer's recording; run with tools/unity/bake-motion.ps1.")]
    [Category("Explicit")]
    public sealed class RecordingMotionBake
    {
        public const string RecordingVariable = "VV_BAKE_RECORDING";
        public const string FromVariable = "VV_BAKE_FROM";
        public const string ToVariable = "VV_BAKE_TO";
        public const string OutputVariable = "VV_BAKE_OUT";

        private const double FramesPerSecond = 30.0;

        [UnityTest]
        public IEnumerator Bake()
        {
            string recording = Environment.GetEnvironmentVariable(RecordingVariable);
            string output = Environment.GetEnvironmentVariable(OutputVariable);
            if (string.IsNullOrWhiteSpace(recording) || string.IsNullOrWhiteSpace(output) || !File.Exists(recording))
            {
                Assert.Ignore($"Nothing to bake: set {RecordingVariable} and {OutputVariable}.");
            }

            double from = double.Parse(Environment.GetEnvironmentVariable(FromVariable) ?? "0", CultureInfo.InvariantCulture);
            double to = double.Parse(Environment.GetEnvironmentVariable(ToVariable) ?? "1e9", CultureInfo.InvariantCulture);
            var load = new SampleLoad();
            yield return VrmSamples.Load(RenderProbeOptions.DefaultSample, load);
            using (IAvatarModel model = load.Model)
            {
                var recorded = new RecordedModel(model);
                var replay = new RecordingReplay(recording, SmoothingLevel.Standard, flat: false);
                var controller = new AvatarController(recorded, ExpressionMapping.Default);
                var frames = new List<Quaternion[]>();
                double next = from;
                foreach (double now in replay.Frames())
                {
                    // As the app shows a person: mirrored, the person's right hand moving the avatar's left.
                    controller.Update(replay.Output, mirror: true, now);
                    double at = now - replay.Start;
                    if (at + 1e-9 < next)
                    {
                        continue;
                    }

                    if (at > to)
                    {
                        break;
                    }

                    frames.Add((Quaternion[])recorded.Rotations.Clone());
                    next += 1.0 / FramesPerSecond;
                }

                File.WriteAllText(output, Json(frames, model.BodyShape));
                Debug.Log($"[MotionBake] {frames.Count} frames of {Path.GetFileName(recording)} from {from} s in {output}");
            }
        }

        /// <summary>
        /// The frames as JSON: per VRM humanoid bone name, a rotation per frame from the reference pose in the avatar
        /// root's space (as <see cref="HumanPose.Rotations"/>), and each bone's place at rest. Pure.
        /// </summary>
        internal static string Json(IReadOnlyList<Quaternion[]> frames, AvatarBodyShape shape)
        {
            var json = new StringBuilder();
            json.Append("{\"framesPerSecond\":").Append(Number(FramesPerSecond)).Append(",\"bones\":{");
            bool first = true;
            for (int b = 0; b < AvatarBones.Count; b++)
            {
                var bone = (AvatarBone)b;
                string name = VrmName(bone);
                if (name == null || shape == null || !shape.Has(bone))
                {
                    continue;
                }

                json.Append(first ? "" : ",").Append('"').Append(name).Append("\":{\"rest\":");
                first = false;
                Vector3 rest = shape.Rest(bone);
                json.Append('[').Append(Number(rest.x)).Append(',').Append(Number(rest.y)).Append(',').Append(Number(rest.z)).Append("],\"rotations\":[");
                for (int f = 0; f < frames.Count; f++)
                {
                    Quaternion q = frames[f][b];
                    json.Append(f == 0 ? "" : ",").Append('[').Append(Number(q.x)).Append(',').Append(Number(q.y)).Append(',').Append(Number(q.z)).Append(',').Append(Number(q.w)).Append(']');
                }

                json.Append("]}");
            }

            return json.Append("}}").ToString();
        }

        /// <summary>
        /// The VRM 1.0 humanoid name of <paramref name="bone"/>, such as leftUpperArm; VRM's thumb starts at the
        /// metacarpal where Unity's starts at the proximal. Null for the eyes and jaw, which are the face's. Pure.
        /// </summary>
        internal static string VrmName(AvatarBone bone)
        {
            if (bone == AvatarBone.LeftEye || bone == AvatarBone.RightEye || bone == AvatarBone.Jaw)
            {
                return null;
            }

            string name = bone.ToString();
            if (name.Contains("Thumb"))
            {
                name = name.Replace("ThumbProximal", "ThumbMetacarpal").Replace("ThumbIntermediate", "ThumbProximal");
            }

            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        private static string Number(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        // The sample model, keeping the last rotation the controller set for each bone.
        private sealed class RecordedModel : IAvatarModel, IAvatarRig
        {
            private readonly IAvatarModel _model;

            public RecordedModel(IAvatarModel model)
            {
                _model = model;
                ResetRotations();
            }

            public Quaternion[] Rotations { get; } = new Quaternion[AvatarBones.Count];

            public Transform Root => _model.Root;

            public IAvatarRig Rig => this;

            public IAvatarExpressions Expressions => _model.Expressions;

            public IAvatarFaceShapes FaceShapes => _model.FaceShapes;

            public AvatarBodyShape BodyShape => _model.BodyShape;

            public AvatarModelInfo Info => _model.Info;

            public bool Has(AvatarBone bone) => _model.Rig.Has(bone);

            public float BoneLength(AvatarBone bone) => _model.Rig.BoneLength(bone);

            public void SetRotation(AvatarBone bone, Quaternion rotation)
            {
                Rotations[(int)bone] = rotation;
                _model.Rig.SetRotation(bone, rotation);
            }

            public bool TryGetRotation(AvatarBone bone, out Quaternion rotation)
            {
                return _model.Rig.TryGetRotation(bone, out rotation);
            }

            public void SetRootPosition(Vector3 position)
            {
                _model.Rig.SetRootPosition(position);
            }

            public void ResetPose()
            {
                ResetRotations();
                _model.Rig.ResetPose();
            }

            public void SetVisible(bool visible) => _model.SetVisible(visible);

            public void Apply() => _model.Apply();

            public void Dispose()
            {
            }

            private void ResetRotations()
            {
                for (int i = 0; i < Rotations.Length; i++)
                {
                    Rotations[i] = Quaternion.identity;
                }
            }
        }
    }
}
