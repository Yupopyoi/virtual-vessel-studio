using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UMT;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;
using Object = UnityEngine.Object;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// Loads MMD models (PMX) from the zip they are handed out in (MMD model import detailed design). The
    /// only place that knows Unity MMD Tools; the rest of Avatar sees <see cref="IAvatarModel"/>. The zip is
    /// extracted to a temporary folder, read, and the folder removed; the zip itself is what the avatar
    /// store keeps.
    /// </summary>
    public sealed class MmdAvatarLoader : IAvatarLoader
    {
        public const string FormatName = "mmd";

        private static readonly string[] s_extensions = { ".zip" };

        // The bones the reader needs to map a model as a human body.
        private static readonly AvatarBone[] s_required =
        {
            AvatarBone.Hips, AvatarBone.Spine, AvatarBone.Head,
            AvatarBone.LeftUpperLeg, AvatarBone.LeftLowerLeg, AvatarBone.LeftFoot,
            AvatarBone.RightUpperLeg, AvatarBone.RightLowerLeg, AvatarBone.RightFoot,
            AvatarBone.LeftUpperArm, AvatarBone.LeftLowerArm, AvatarBone.LeftHand,
            AvatarBone.RightUpperArm, AvatarBone.RightLowerArm, AvatarBone.RightHand,
        };

        public string Format => FormatName;

        public IReadOnlyList<string> Extensions => s_extensions;

        public async Task<IAvatarModel> LoadAsync(string path, CancellationToken cancellationToken)
        {
            string folder = Path.Combine(Path.GetTempPath(), "VirtualVesselStudio", "mmd", Guid.NewGuid().ToString("N"));
            try
            {
                MmdPackageContents contents;
                try
                {
                    contents = await Task.Run(() => MmdPackage.Extract(path, folder, cancellationToken), cancellationToken);
                }
                catch (InvalidDataException exception)
                {
                    throw new AvatarLoadException(AvatarProblem.NotPackage, "The MMD model's zip cannot be read.", exception);
                }

                if (contents.Model == null)
                {
                    throw new AvatarLoadException(AvatarProblem.NoAvatar, "The zip holds no PMX model.");
                }

                cancellationToken.ThrowIfCancellationRequested();
                return Build(Path.Combine(folder, contents.Model), contents, cancellationToken);
            }
            finally
            {
                TryDelete(folder);
            }
        }

        // Main thread: the PMX reader builds Unity objects in one go.
        private static IAvatarModel Build(string pmxPath, MmdPackageContents contents, CancellationToken cancellationToken)
        {
            UMTResources resources = Resources.Load<UMTResources>("UMTResources");
            if (resources == null)
            {
                throw new AvatarLoadException(AvatarProblem.LoadFailed, "The PMX reader's resources are missing.");
            }

            var options = new PMXImportOptions
            {
                umtResources = resources,
                createAvatar = true,
                strictVersion = false,
            };

            PMXImportResult result;
            try
            {
                result = PMXImporter.Import(pmxPath, options, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new AvatarLoadException(AvatarProblem.LoadFailed, "The PMX model cannot be read.", exception);
            }

            List<Object> created = CreatedBy(result);
            try
            {
                return Model(result, contents, created);
            }
            catch
            {
                MmdAvatarModel.Destroy(result.root);
                foreach (Object o in created)
                {
                    MmdAvatarModel.Destroy(o);
                }

                throw;
            }
        }

        private static IAvatarModel Model(PMXImportResult result, MmdPackageContents contents, List<Object> created)
        {
            GameObject root = result.root;
            Transform rootTransform = root.transform;

            MmdMaterials.ShadeAsToons(result.model.materials, result.texturesByIndex, result.materials);

            // The swaying parts run as SpringBones in place of the reader's Bullet physics (detailed design
            // chapter 7). Without live physics its runtime no longer asks for 60 fps when it starts either.
            foreach (MMDTransformManager manager in root.GetComponentsInChildren<MMDTransformManager>(true))
            {
                manager.livePhysics = false;
            }

            var bodyTransforms = new Transform[result.model.rigidBodies.Length];
            foreach (MMDRigidBody body in root.GetComponentsInChildren<MMDRigidBody>(true))
            {
                if (body.rigidBodyIndex >= 0 && body.rigidBodyIndex < bodyTransforms.Length)
                {
                    bodyTransforms[body.rigidBodyIndex] = body.transform;
                }
            }

            // No animation plays on the model; the pose comes from tracking.
            Animator animator = root.GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = false;
            }

            // IK stays on: models move parts such as sleeves with IK bones on the arms, and leg IK keeps the
            // feet where the model stands while tracking moves the upper body.
            PMXAvatarBuilder.TryBuildBoneMapping(result.model, result.bones, Resources.Load<UMTResources>("UMTResources"), out GameObject[] mapped);

            // Many models have no 腰 (waist) bone, which the reader takes as the hips; the bone that carries both
            // the upper body and the legs (グルーブ or センター) stands in for it.
            int hips = (int)AvatarBone.Hips;
            if (mapped.Length > (int)AvatarBone.RightUpperLeg && mapped[hips] == null && mapped[(int)AvatarBone.Spine] != null && mapped[(int)AvatarBone.LeftUpperLeg] != null)
            {
                Transform common = CommonParent(mapped[(int)AvatarBone.Spine].transform, mapped[(int)AvatarBone.LeftUpperLeg].transform, rootTransform);
                mapped[hips] = common != null ? common.gameObject : null;
            }

            if (s_required.Any(b => (int)b >= mapped.Length || mapped[(int)b] == null))
            {
                string missing = string.Join(", ", s_required.Where(b => (int)b >= mapped.Length || mapped[(int)b] == null));
                throw new AvatarLoadException(AvatarProblem.NotHumanoid, $"The PMX model lacks the bones of a human body: {missing}. Reader warnings: {string.Join(" / ", result.warnings)}");
            }

            var bones = new Dictionary<AvatarBone, Transform>();
            var rotations = new Dictionary<AvatarBone, Quaternion>();
            var positions = new Dictionary<AvatarBone, Vector3>();
            Quaternion inverseRoot = Quaternion.Inverse(rootTransform.rotation);
            for (int i = 0; i < AvatarBones.Count && i < mapped.Length; i++)
            {
                if (mapped[i] == null)
                {
                    continue;
                }

                Transform bone = mapped[i].transform;
                bones[(AvatarBone)i] = bone;
                rotations[(AvatarBone)i] = inverseRoot * bone.rotation;
                positions[(AvatarBone)i] = rootTransform.InverseTransformPoint(bone.position);
            }

            var rig = new HumanoidRig(rootTransform, bones, MmdReferencePose.Arms(rotations, positions));
            List<SkinnedMeshRenderer> renderers = result.meshes.Select(m => m.renderer).Where(r => r != null).ToList();
            Transform leftEye = Bone(bones, AvatarBone.LeftEye);
            Transform rightEye = Bone(bones, AvatarBone.RightEye);
            int bothEyes = BothEyesBone(result.model.bones, Array.IndexOf(result.bones, leftEye), Array.IndexOf(result.bones, rightEye));
            MmdExpressions expressions = MmdExpressions.Build(
                renderers,
                rootTransform,
                Bone(bones, AvatarBone.Head),
                leftEye,
                rightEye,
                bothEyes >= 0 ? result.bones[bothEyes] : null,
                bothEyes >= 0 ? EyesShare(result.model.bones, Array.IndexOf(result.bones, leftEye), Array.IndexOf(result.bones, rightEye)) : 0f);
            var faceShapes = new BlendShapeFaceShapes(renderers);
            AvatarImportReport report = MmdReport.Build(
                bones.Count,
                expressions,
                leftEye != null && rightEye != null,
                result.model.rigidBodies.Count(r => r.mode != PMXRigidBody.Mode.Kinetic),
                result.materials.Count(m => m != null),
                result.texturesByIndex.Count(t => t == null));
            var info = new AvatarModelInfo(
                PMXUtilities.GetModelName(result.model, new PMXImportOptions()),
                FormatName,
                result.model.header.version.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                converted: false,
                new AvatarLicense(),
                thumbnail: null,
                report,
                contents.TermsFiles);

            SpringBoneChains springs = MmdSpringBones.Build(
                result.model,
                result.bones,
                bodyTransforms,
                rootTransform,
                created,
                Bone(bones, AvatarBone.Head),
                new[] { Bone(bones, AvatarBone.LeftLowerArm), Bone(bones, AvatarBone.RightLowerArm) });
            var model = new MmdAvatarModel(root, rig, expressions, faceShapes, springs, renderers.Cast<Renderer>().ToList(), info, created);
            root.AddComponent<MmdSpringBoneDriver>().Drive(springs);
            model.SetVisible(false);
            return model;
        }

        /// <summary>The nearest bone that is a parent of both <paramref name="a"/> and <paramref name="b"/>, below <paramref name="root"/>; null for none.</summary>
        internal static Transform CommonParent(Transform a, Transform b, Transform root)
        {
            var parentsOfA = new HashSet<Transform>();
            for (Transform t = a.parent; t != null && t != root; t = t.parent)
            {
                parentsOfA.Add(t);
            }

            for (Transform t = b.parent; t != null && t != root; t = t.parent)
            {
                if (parentsOfA.Contains(t))
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>
        /// The index of the bone both eyes take a share of their rotation from (MMD's 両目), found by the
        /// model's structure rather than by name; -1 when the eyes do not share one. Pure.
        /// </summary>
        internal static int BothEyesBone(IReadOnlyList<PMXBone> bones, int leftEye, int rightEye)
        {
            if (bones == null || leftEye < 0 || rightEye < 0 || leftEye >= bones.Count || rightEye >= bones.Count)
            {
                return -1;
            }

            PMXBone left = bones[leftEye];
            PMXBone right = bones[rightEye];
            bool inherit = (left.flags & PMXBone.Flags.RotationConstraint) != 0 && (right.flags & PMXBone.Flags.RotationConstraint) != 0;
            int source = left.constraintTargetIndex;
            return inherit && source == right.constraintTargetIndex && source >= 0 && source < bones.Count && source != leftEye && source != rightEye && left.constraintInfluence > 0f
                ? source
                : -1;
        }

        /// <summary>The share of the bone for both eyes that the eyes take, as their rotation grants say: their mean. Pure.</summary>
        internal static float EyesShare(IReadOnlyList<PMXBone> bones, int leftEye, int rightEye)
        {
            return (bones[leftEye].constraintInfluence + bones[rightEye].constraintInfluence) * 0.5f;
        }

        private static Transform Bone(Dictionary<AvatarBone, Transform> bones, AvatarBone bone)
        {
            return bones.TryGetValue(bone, out Transform t) ? t : null;
        }

        private static List<Object> CreatedBy(PMXImportResult result)
        {
            var created = new List<Object>();
            created.AddRange(result.meshes.Select(m => (Object)m.mesh));
            created.AddRange(result.materials);
            created.AddRange(result.textures);
            created.Add(result.model);
            if (result.avatarResult?.avatar != null)
            {
                created.Add(result.avatarResult.avatar);
            }

            return created.Where(o => o != null).Distinct().ToList();
        }

        private static void TryDelete(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // Left for the system's temporary-file cleanup, as for a unitypackage; nothing else reads it.
            }
        }
    }
}
