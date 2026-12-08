using System.Collections.Generic;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>One PhysBone chain: where it starts and its main values (detailed design 6.6).</summary>
    public sealed class PhysBoneInfo
    {
        public PhysBoneInfo(string rootPath, bool rootInModel, float pull, float spring, float stiffness, float gravity, float immobile, float radius)
        {
            RootPath = rootPath;
            RootInModel = rootInModel;
            Pull = pull;
            Spring = spring;
            Stiffness = stiffness;
            Gravity = gravity;
            Immobile = immobile;
            Radius = radius;
        }

        /// <summary>The node path of the chain's root, or the GameObject name for prefab objects.</summary>
        public string RootPath { get; }

        public bool RootInModel { get; }

        public float Pull { get; }

        public float Spring { get; }

        public float Stiffness { get; }

        public float Gravity { get; }

        public float Immobile { get; }

        public float Radius { get; }
    }

    /// <summary>
    /// The VRChat avatar of one prefab in this system's terms ([2] of VRChat avatar import detailed
    /// design 4): what the report needs (step 1) and what loading needs (steps 2 and 3).
    /// </summary>
    public sealed class VrchatAvatarDescription
    {
        public VrchatAvatarDescription(
            string prefabGuid,
            string modelGuid,
            IReadOnlyDictionary<AvatarBone, string> humanBones,
            IReadOnlyDictionary<AvatarExpression, string> mouthShapes,
            string mouthMeshPath,
            IReadOnlyList<int> blinkShapeIndices,
            IReadOnlyList<PhysBoneInfo> physBones,
            IReadOnlyDictionary<ShaderFamily, int> materialFamilies,
            VrchatFaceSetup face = null)
        {
            PrefabGuid = prefabGuid;
            ModelGuid = modelGuid;
            HumanBones = humanBones;
            MouthShapes = mouthShapes;
            MouthMeshPath = mouthMeshPath;
            BlinkShapeIndices = blinkShapeIndices;
            PhysBones = physBones;
            MaterialFamilies = materialFamilies;
            Face = face ?? VrchatFaceSetup.None;
        }

        public string PrefabGuid { get; }

        /// <summary>The FBX the avatar is built from, or null when it could not be found.</summary>
        public string ModelGuid { get; }

        /// <summary>Model node names by standard bone (the jaw is left out).</summary>
        public IReadOnlyDictionary<AvatarBone, string> HumanBones { get; }

        /// <summary>BlendShape names of the mouth shapes used for speech (Aa, Ih, Ou, Ee, Oh).</summary>
        public IReadOnlyDictionary<AvatarExpression, string> MouthShapes { get; }

        public string MouthMeshPath { get; }

        /// <summary>The descriptor's eyelid BlendShape indices: closed, looking up, looking down (-1 when not set).</summary>
        public IReadOnlyList<int> BlinkShapeIndices { get; }

        public IReadOnlyList<PhysBoneInfo> PhysBones { get; }

        /// <summary>How many of the avatar's materials use each shader family.</summary>
        public IReadOnlyDictionary<ShaderFamily, int> MaterialFamilies { get; }

        /// <summary>What moves the face, by the model's file IDs (step 3).</summary>
        public VrchatFaceSetup Face { get; }
    }
}
